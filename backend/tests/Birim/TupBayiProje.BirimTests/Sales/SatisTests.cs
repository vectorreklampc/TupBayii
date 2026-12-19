using TupBayiProje.Moduller.Sales.Domain;
using Xunit;

namespace TupBayiProje.BirimTests.Sales;

// TBP-119 / SOT-SAL-001 / sozlesme 2.2-2.4: aggregate kural kanitlari —
// kapali durum kumesi, kalem/odeme dogrulamalari, Kalan=0 kosulu,
// cari-musteri bagi, fiyat snapshot'i.
public sealed class SatisTests
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 19, 12, 0, 0, TimeSpan.Zero);

    private static readonly Guid IsletmeId = Guid.CreateVersion7();

    private static readonly Guid MusteriId = Guid.CreateVersion7();

    private static readonly Guid TupTuruId = Guid.CreateVersion7();

    [Fact]
    public void TaslakOlustur_GecerliGirdi_TaslakDurumuylaKurulur()
    {
        var satis = Taslak();

        Assert.Equal(SatisDurumu.Taslak, satis.Durum);
        Assert.Null(satis.BelgeNo);
        Assert.Equal("anahtar-1", satis.IdempotencyAnahtari);
        Assert.Equal(64, satis.IstekOzeti.Length);
        Assert.Equal(0m, satis.GenelToplam);
    }

    [Fact]
    public void KalemEkle_TutarVeGenelToplamiHesaplar()
    {
        var satis = Taslak();
        satis.KalemEkle(TupTuruId, miktar: 2, bosIadeMiktari: 0, birimFiyat: 980.50m);
        satis.KalemEkle(TupTuruId, miktar: 1, bosIadeMiktari: 1, birimFiyat: 100m);

        Assert.Equal(2, satis.Kalemler.Count);
        Assert.Equal(1961m + 100m, satis.GenelToplam);
        Assert.Equal(1, satis.Kalemler.Min(kalem => kalem.Sira));
        Assert.Equal(2, satis.Kalemler.Max(kalem => kalem.Sira));
    }

    [Fact]
    public void KalemEkle_SifirVeyaNegatifMiktar_Reddeder()
    {
        var satis = Taslak();

        Assert.Throws<ArgumentOutOfRangeException>(
            () => satis.KalemEkle(TupTuruId, miktar: 0, bosIadeMiktari: 0, birimFiyat: 10m));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => satis.KalemEkle(TupTuruId, miktar: 1, bosIadeMiktari: -1, birimFiyat: 10m));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => satis.KalemEkle(TupTuruId, miktar: 1, bosIadeMiktari: 0, birimFiyat: -0.01m));
    }

    [Fact]
    public void Tamamla_OdemeToplamiEsitDegilse_Reddeder()
    {
        var satis = Tamamlanabilir();
        // Ikinci odeme toplami bozar.
        satis.OdemeEkle(OdemeTuru.Kart, 1m);

        var hata = Assert.Throws<InvalidOperationException>(
            () => satis.Tamamla("SAT-2026-000001", Simdi));
        Assert.Contains("SATIS_ODEME", hata.Message);
        Assert.Equal(SatisDurumu.Taslak, satis.Durum);
    }

    [Fact]
    public void Tamamla_OdemeYokken_Reddeder()
    {
        var satis = Taslak();
        satis.KalemEkle(TupTuruId, 1, 0, 100m);

        var hata = Assert.Throws<InvalidOperationException>(
            () => satis.Tamamla("SAT-2026-000001", Simdi));
        Assert.Contains("SATIS_ODEME", hata.Message);
    }

    [Fact]
    public void Tamamla_KalemYokken_Reddeder()
    {
        var satis = Taslak();
        satis.OdemeEkle(OdemeTuru.Nakit, 0.01m);

        var hata = Assert.Throws<InvalidOperationException>(
            () => satis.Tamamla("SAT-2026-000001", Simdi));
        Assert.Contains("SATIS_KALEM", hata.Message);
    }

    [Fact]
    public void Tamamla_CariOdemeMusterisiz_Reddeder()
    {
        var satis = Satis.TaslakOlustur(
            IsletmeId, null, "anahtar-c", new string('a', 64), Simdi);
        satis.KalemEkle(TupTuruId, 1, 0, 100m);
        satis.OdemeEkle(OdemeTuru.Cari, 100m);

        var hata = Assert.Throws<InvalidOperationException>(
            () => satis.Tamamla("SAT-2026-000001", Simdi));
        Assert.Contains("SATIS_CARI", hata.Message);
    }

    [Fact]
    public void Tamamla_BosIadeliKalem_ParasalEtkiOlmadanGecer()
    {
        // Bos iade parasal etki uretmez (Figma 7:609) — tutar yalniz
        // dolu adet x fiyat'tir; stok etkisi servis katmaninda yazilir.
        var satis = Taslak();
        satis.KalemEkle(TupTuruId, 2, bosIadeMiktari: 1, birimFiyat: 100m);
        satis.OdemeEkle(OdemeTuru.Nakit, 200m);

        satis.Tamamla("SAT-2026-000001", Simdi);

        Assert.Equal(SatisDurumu.Tamamlandi, satis.Durum);
        Assert.Equal(200m, satis.GenelToplam);
    }

    [Fact]
    public void Tamamla_Gecerli_TamamlandiVeBelgeNoYazar()
    {
        var satis = Tamamlanabilir();

        satis.Tamamla("SAT-2026-000001", Simdi);

        Assert.Equal(SatisDurumu.Tamamlandi, satis.Durum);
        Assert.Equal("SAT-2026-000001", satis.BelgeNo);
        Assert.Equal(Simdi, satis.TamamlanmaZamani);
    }

    [Fact]
    public void Tamamla_TamamlanmisSatista_DurumHatasiVerir()
    {
        var satis = Tamamlanabilir();
        satis.Tamamla("SAT-2026-000001", Simdi);

        var hata = Assert.Throws<InvalidOperationException>(
            () => satis.Tamamla("SAT-2026-000002", Simdi));
        Assert.Contains("SATIS_DURUM", hata.Message);
    }

    [Fact]
    public void TersBagla_TamamlanmisSatista_TersDurumunaGecer()
    {
        var satis = Tamamlanabilir();
        satis.Tamamla("SAT-2026-000001", Simdi);
        var tersId = Guid.CreateVersion7();

        satis.TersBagla(tersId, Simdi.AddMinutes(5));

        Assert.Equal(SatisDurumu.Ters, satis.Durum);
        Assert.Equal(tersId, satis.TersSatisId);
        Assert.Equal(Simdi.AddMinutes(5), satis.TersZamani);
    }

    [Fact]
    public void TersBagla_Taslakta_VeKendine_Reddeder()
    {
        var satis = Tamamlanabilir();

        var hata = Assert.Throws<InvalidOperationException>(
            () => satis.TersBagla(Guid.CreateVersion7(), Simdi));
        Assert.Contains("SATIS_DURUM", hata.Message);

        satis.Tamamla("SAT-2026-000001", Simdi);
        Assert.Throws<ArgumentException>(() => satis.TersBagla(satis.Id, Simdi));
    }

    private static Satis Taslak() =>
        Satis.TaslakOlustur(IsletmeId, MusteriId, "anahtar-1", new string('a', 64), Simdi);

    private static Satis Tamamlanabilir()
    {
        var satis = Taslak();
        satis.KalemEkle(TupTuruId, 2, 0, 500m);
        satis.OdemeEkle(OdemeTuru.Nakit, 600m);
        satis.OdemeEkle(OdemeTuru.Cari, 400m);
        return satis;
    }
}
