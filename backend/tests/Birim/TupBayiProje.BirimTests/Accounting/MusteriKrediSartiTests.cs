using TupBayiProje.Moduller.Accounting.Domain;
using Xunit;

namespace TupBayiProje.BirimTests.Accounting;

// TBP-101 / SOT-ACC-001: musteri kredi limiti + vade sarti — tek kayitlik
// ayar; null limit = limitsiz, null vade = pesin; asim degerlendirmesi ve
// vade tarihi turetimi domain kuralidir.
public sealed class MusteriKrediSartiTests
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 14, 14, 0, 0, TimeSpan.Zero);
    private static readonly Guid IsletmeId = Guid.CreateVersion7();
    private static readonly Guid MusteriId = Guid.CreateVersion7();

    [Fact]
    public void Olustur_AlanlariVeZamanDamgalariniAtar()
    {
        var sart = MusteriKrediSarti.Olustur(IsletmeId, MusteriId, 5000m, 30, Simdi);

        Assert.Equal(IsletmeId, sart.IsletmeId);
        Assert.Equal(MusteriId, sart.MusteriId);
        Assert.Equal(5000m, sart.KrediLimiti);
        Assert.Equal(30, sart.VadeGunu);
        Assert.Equal(Simdi, sart.OlusturmaZamani);
        Assert.Equal(Simdi, sart.GuncellemeZamani);
    }

    [Fact]
    public void Olustur_NullDegerler_LimitsizVeVadesizAnlaminaGelir()
    {
        var sart = MusteriKrediSarti.Olustur(IsletmeId, MusteriId, null, null, Simdi);

        Assert.Equal(KrediDurumu.LimitTanimliDegil, sart.KrediDurumunuDegerlendir(9_999_999m));
        Assert.Null(sart.VadeTarihiHesapla(Simdi));
    }

    [Fact]
    public void Olustur_NegatifLimitVeyaGecersizVade_Reddeder()
    {
        Assert.Throws<ArgumentException>(
            () => MusteriKrediSarti.Olustur(IsletmeId, MusteriId, -1m, null, Simdi));
        Assert.Throws<ArgumentException>(
            () => MusteriKrediSarti.Olustur(IsletmeId, MusteriId, 1.00001m, null, Simdi));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => MusteriKrediSarti.Olustur(IsletmeId, MusteriId, null, -1, Simdi));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => MusteriKrediSarti.Olustur(IsletmeId, MusteriId, null, 3651, Simdi));
    }

    [Fact]
    public void Guncelle_YeniDegerleriVeZamanDamgasiniYeniler()
    {
        var sart = MusteriKrediSarti.Olustur(IsletmeId, MusteriId, 1000m, 15, Simdi);

        sart.Guncelle(2000m, 45, Simdi.AddDays(1));

        Assert.Equal(2000m, sart.KrediLimiti);
        Assert.Equal(45, sart.VadeGunu);
        Assert.Equal(Simdi, sart.OlusturmaZamani);
        Assert.Equal(Simdi.AddDays(1), sart.GuncellemeZamani);
    }

    [Theory]
    [InlineData(4000, KrediDurumu.LimitDahilinde)]
    [InlineData(5000, KrediDurumu.LimitDahilinde)]
    [InlineData(5000.0001, KrediDurumu.LimitAsiminda)]
    [InlineData(9000, KrediDurumu.LimitAsiminda)]
    public void KrediDurumunuDegerlendir_AcikBakiyeyiLimitleKarsilastirir(
        double bakiye, KrediDurumu beklenen)
    {
        var sart = MusteriKrediSarti.Olustur(IsletmeId, MusteriId, 5000m, null, Simdi);

        Assert.Equal(beklenen, sart.KrediDurumunuDegerlendir((decimal)bakiye));
    }

    [Fact]
    public void VadeTarihiHesapla_KayitZamaninaVadeGununuEkler()
    {
        var sart = MusteriKrediSarti.Olustur(IsletmeId, MusteriId, null, 30, Simdi);

        Assert.Equal(new DateOnly(2027, 1, 13), sart.VadeTarihiHesapla(Simdi));
    }

    [Fact]
    public void Olustur_SifirVadeGunu_ArgumentExceptionVerir()
    {
        // Contract: vadeGunu minimum 1; pesin durumu null ile ifade edilir.
        Assert.Throws<ArgumentOutOfRangeException>(
            () => MusteriKrediSarti.Olustur(IsletmeId, MusteriId, null, 0, Simdi));
    }

    [Theory]
    [InlineData(-5, VadeAsimDilimi.VadesiGelmemis)]
    [InlineData(0, VadeAsimDilimi.VadesiGelmemis)]
    [InlineData(1, VadeAsimDilimi.Gecikme1Ve30)]
    [InlineData(30, VadeAsimDilimi.Gecikme1Ve30)]
    [InlineData(31, VadeAsimDilimi.Gecikme31Ve60)]
    [InlineData(60, VadeAsimDilimi.Gecikme31Ve60)]
    [InlineData(61, VadeAsimDilimi.Gecikme61Ve90)]
    [InlineData(90, VadeAsimDilimi.Gecikme61Ve90)]
    [InlineData(91, VadeAsimDilimi.Gecikme90Uzeri)]
    [InlineData(400, VadeAsimDilimi.Gecikme90Uzeri)]
    public void VadeAsimiDilim_GecikmeGununuKapaliKumeyeEsler(int gecikmeGunu, VadeAsimDilimi beklenen)
    {
        var bugun = new DateOnly(2027, 1, 15);
        var vade = bugun.AddDays(-gecikmeGunu);

        Assert.Equal(beklenen, VadeAsimi.Dilim(vade, bugun));
    }

    [Fact]
    public void CariHareket_VadeTarihi_PostingAnindaTasinir()
    {
        var vade = new DateOnly(2027, 1, 13);
        var kayit = CariHareket.Olustur(
            IsletmeId, MusteriId, CariHareketTuru.Borc, 100m, null, null, "k-1", Simdi, vade);

        Assert.Equal(vade, kayit.VadeTarihi);
    }

    [Fact]
    public void CariHareket_AlacaktaVadeTarihi_Reddeder()
    {
        // Tahsilat aging'e vade ile girmez; vade yalniz borc kaydininidir.
        Assert.Throws<ArgumentException>(
            () => CariHareket.Olustur(
                IsletmeId, MusteriId, CariHareketTuru.Alacak, 100m, null, null, "k-2", Simdi,
                new DateOnly(2027, 1, 13)));
    }

    [Fact]
    public void CariHareket_TersKayit_VadeTasimaz()
    {
        var orijinal = CariHareket.Olustur(
            IsletmeId, MusteriId, CariHareketTuru.Borc, 100m, null, null, "k-1", Simdi,
            new DateOnly(2027, 1, 13));

        var ters = CariHareket.TersKayitOlustur(orijinal, "ters-1", Simdi.AddMinutes(5));

        // Ters kayit duzeltmedir, vadeli borc degildir.
        Assert.Null(ters.VadeTarihi);
    }
}
