using TupBayiProje.Moduller.Inventory.Domain;
using Xunit;

namespace TupBayiProje.BirimTests.Inventory;

// TBP-109 / SOT-INV-002: hareket defteri kaydinin domain kurallari.
public sealed class StokHareketTests
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);

    private static StokHareket GecerliHareket() =>
        StokHareket.Olustur(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            "DepodanAraca",
            Guid.CreateVersion7(),
            StokDurumu.Dolu,
            Guid.CreateVersion7(),
            StokDurumu.Dolu,
            5,
            "anahtar-1",
            null,
            Simdi);

    [Fact]
    public void Olustur_GecerliDegerlerle_KayitKurar()
    {
        var hareket = GecerliHareket();

        Assert.NotEqual(Guid.Empty, hareket.Id);
        Assert.Equal("DepodanAraca", hareket.HareketTuru);
        Assert.Equal(StokDurumu.Dolu, hareket.KaynakDurumu);
        Assert.Equal(StokDurumu.Dolu, hareket.HedefDurumu);
        Assert.Equal(5, hareket.Miktar);
        Assert.Null(hareket.TersKayitId);
        Assert.Equal(Simdi.ToUniversalTime(), hareket.OlusturmaZamani);
    }

    [Fact]
    public void Olustur_IkiLokasyonsuzda_HataVerir()
    {
        Assert.Throws<ArgumentException>(
            () => StokHareket.Olustur(
                Guid.CreateVersion7(), Guid.CreateVersion7(), "SayimFarkDuzeltme",
                null, null, null, null, 1, "k1", null, Simdi));
    }

    [Fact]
    public void Olustur_AyniKaynakHedefle_HataVerir()
    {
        var lokasyon = Guid.CreateVersion7();
        Assert.Throws<ArgumentException>(
            () => StokHareket.Olustur(
                Guid.CreateVersion7(), Guid.CreateVersion7(), "DepodanAraca",
                lokasyon, StokDurumu.Dolu, lokasyon, StokDurumu.Dolu, 1, "k1", null, Simdi));
    }

    [Fact]
    public void Olustur_DurumLokasyonEsligiBozulursa_HataVerir()
    {
        // Lokasyon var, durumu yok.
        Assert.Throws<ArgumentException>(
            () => StokHareket.Olustur(
                Guid.CreateVersion7(), Guid.CreateVersion7(), "DepodanAraca",
                Guid.CreateVersion7(), null, null, null, 1, "k1", null, Simdi));
        // Durum var, lokasyonu yok.
        Assert.Throws<ArgumentException>(
            () => StokHareket.Olustur(
                Guid.CreateVersion7(), Guid.CreateVersion7(), "DepodanAraca",
                null, StokDurumu.Bos, Guid.CreateVersion7(), StokDurumu.Dolu, 1, "k1", null, Simdi));
    }

    [Fact]
    public void Olustur_SifirVeyaNegatifMiktarla_HataVerir()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => StokHareket.Olustur(
                Guid.CreateVersion7(), Guid.CreateVersion7(), "DepodanAraca",
                Guid.CreateVersion7(), StokDurumu.Dolu, Guid.CreateVersion7(), StokDurumu.Dolu,
                0, "k1", null, Simdi));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => StokHareket.Olustur(
                Guid.CreateVersion7(), Guid.CreateVersion7(), "DepodanAraca",
                Guid.CreateVersion7(), StokDurumu.Dolu, Guid.CreateVersion7(), StokDurumu.Dolu,
                -3, "k1", null, Simdi));
    }

    [Fact]
    public void Olustur_BosKimliklerle_HataVerir()
    {
        Assert.Throws<ArgumentException>(
            () => StokHareket.Olustur(
                Guid.Empty, Guid.CreateVersion7(), "DepodanAraca",
                Guid.CreateVersion7(), StokDurumu.Dolu, null, null, 1, "k1", null, Simdi));
        Assert.Throws<ArgumentException>(
            () => StokHareket.Olustur(
                Guid.CreateVersion7(), Guid.Empty, "DepodanAraca",
                Guid.CreateVersion7(), StokDurumu.Dolu, null, null, 1, "k1", null, Simdi));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Olustur_BoslukluAnahtarVeyaTurle_HataVerir(string deger)
    {
        Assert.Throws<ArgumentException>(
            () => StokHareket.Olustur(
                Guid.CreateVersion7(), Guid.CreateVersion7(), deger,
                Guid.CreateVersion7(), StokDurumu.Dolu, null, null, 1, "k1", null, Simdi));
        Assert.Throws<ArgumentException>(
            () => StokHareket.Olustur(
                Guid.CreateVersion7(), Guid.CreateVersion7(), "DepodanAraca",
                Guid.CreateVersion7(), StokDurumu.Dolu, null, null, 1, deger, null, Simdi));
    }

    [Fact]
    public void Olustur_BilinmeyenStokDurumuyla_HataVerir()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => StokHareket.Olustur(
                Guid.CreateVersion7(), Guid.CreateVersion7(), "DepodanAraca",
                Guid.CreateVersion7(), (StokDurumu)99, null, null, 1, "k1", null, Simdi));
    }

    [Fact]
    public void Olustur_TersKayitBaglantisiyla_Kaydeder()
    {
        var orijinal = GecerliHareket();

        // Ters kayit orijinalin yonunu ve durumlarini aynalalar.
        var ters = StokHareket.Olustur(
            orijinal.IsletmeId, orijinal.TupTuruId, "TersKayit",
            orijinal.HedefLokasyonId, orijinal.HedefDurumu,
            orijinal.KaynakLokasyonId, orijinal.KaynakDurumu,
            orijinal.Miktar, "ters-1", orijinal.Id, Simdi);

        Assert.Equal(orijinal.Id, ters.TersKayitId);
        Assert.Equal("TersKayit", ters.HareketTuru);
    }
}
