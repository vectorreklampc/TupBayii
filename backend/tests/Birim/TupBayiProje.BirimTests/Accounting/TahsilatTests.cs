using TupBayiProje.Moduller.Accounting.Domain;
using Xunit;

namespace TupBayiProje.BirimTests.Accounting;

// TBP-144 / SOT-ACC-002 §2.3: musteri tahsilat makbuzu — kapali odeme
// turu (Cari mahsup reddi), pozitif tutar, zorunlu belge/vardiya/anahtar
// ve tek yonlu Tamamlandi -> IptalEdildi gecisi.
public sealed class TahsilatTests
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 25, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid IsletmeId = Guid.CreateVersion7();
    private static readonly Guid MusteriId = Guid.CreateVersion7();
    private static readonly Guid KasaId = Guid.CreateVersion7();
    private static readonly Guid VardiyaId = Guid.CreateVersion7();
    private static readonly Guid KullaniciId = Guid.CreateVersion7();

    private static Tahsilat OrnekMakbuz(
        decimal tutar = 750m,
        TahsilatOdemeTuru odemeTuru = TahsilatOdemeTuru.Nakit) =>
        Tahsilat.Olustur(
            IsletmeId, MusteriId, KasaId, VardiyaId, tutar, odemeTuru,
            "TAH-2026-000001", KullaniciId, "tah-1", new DateOnly(2026, 12, 25), Simdi);

    [Fact]
    public void Olustur_V7KimlikAlanlariVeIsGunuAtar()
    {
        var makbuz = OrnekMakbuz();

        Assert.NotEqual(Guid.Empty, makbuz.Id);
        Assert.Equal(7, makbuz.Id.Version);
        Assert.Equal(IsletmeId, makbuz.IsletmeId);
        Assert.Equal(MusteriId, makbuz.MusteriId);
        Assert.Equal(KasaId, makbuz.KasaId);
        Assert.Equal(VardiyaId, makbuz.VardiyaId);
        Assert.Equal(750m, makbuz.Tutar);
        Assert.Equal(TahsilatOdemeTuru.Nakit, makbuz.OdemeTuru);
        Assert.Equal("TAH-2026-000001", makbuz.BelgeNo);
        Assert.Equal("tah-1", makbuz.IdempotencyAnahtari);
        Assert.Equal(KullaniciId, makbuz.KaydedenKullaniciId);
        Assert.Equal(TahsilatDurumu.Tamamlandi, makbuz.Durum);
        Assert.Equal(new DateOnly(2026, 12, 25), makbuz.IsGunu);
        Assert.Equal(Simdi.ToUniversalTime(), makbuz.KayitZamani);
        Assert.Null(makbuz.IptalZamani);
    }

    [Fact]
    public void Olustur_CariOdemeTuru_MahsupTanimliOlmadigindanRet()
    {
        // Sozlesme §2.3: borc-alacak mahsup akisi bu fazda tanimli degil.
        var hata = Assert.Throws<InvalidOperationException>(
            () => OrnekMakbuz(odemeTuru: TahsilatOdemeTuru.Cari));
        Assert.Contains("TAHSILAT_TUR", hata.Message);
    }

    [Fact]
    public void Olustur_PozitifOlmayanTutar_Reddeder()
    {
        foreach (var tutar in new[] { 0m, -0.01m, -100m })
        {
            var hata = Assert.Throws<ArgumentOutOfRangeException>(
                () => OrnekMakbuz(tutar: tutar));
            Assert.Contains("TAHSILAT_TUTAR", hata.Message);
        }
    }

    [Fact]
    public void Olustur_BosZorunluKimlikleri_Reddeder()
    {
        Assert.Throws<ArgumentException>(() => Tahsilat.Olustur(
            Guid.Empty, MusteriId, KasaId, VardiyaId, 1m, TahsilatOdemeTuru.Nakit,
            "TAH-1", KullaniciId, "a", new DateOnly(2026, 12, 25), Simdi));
        Assert.Throws<ArgumentException>(() => Tahsilat.Olustur(
            IsletmeId, Guid.Empty, KasaId, VardiyaId, 1m, TahsilatOdemeTuru.Nakit,
            "TAH-1", KullaniciId, "a", new DateOnly(2026, 12, 25), Simdi));
        Assert.Throws<ArgumentException>(() => Tahsilat.Olustur(
            IsletmeId, MusteriId, Guid.Empty, VardiyaId, 1m, TahsilatOdemeTuru.Nakit,
            "TAH-1", KullaniciId, "a", new DateOnly(2026, 12, 25), Simdi));
        Assert.Throws<ArgumentException>(() => Tahsilat.Olustur(
            IsletmeId, MusteriId, KasaId, Guid.Empty, 1m, TahsilatOdemeTuru.Nakit,
            "TAH-1", KullaniciId, "a", new DateOnly(2026, 12, 25), Simdi));
        Assert.Throws<ArgumentException>(() => Tahsilat.Olustur(
            IsletmeId, MusteriId, KasaId, VardiyaId, 1m, TahsilatOdemeTuru.Nakit,
            "TAH-1", Guid.Empty, "a", new DateOnly(2026, 12, 25), Simdi));
    }

    [Fact]
    public void Olustur_BelgeVeAnahtarUzunlukSinirini_Zorlar()
    {
        Assert.Throws<ArgumentException>(() => Tahsilat.Olustur(
            IsletmeId, MusteriId, KasaId, VardiyaId, 1m, TahsilatOdemeTuru.Nakit,
            new string('B', 33), KullaniciId, "a", new DateOnly(2026, 12, 25), Simdi));
        Assert.Throws<ArgumentException>(() => Tahsilat.Olustur(
            IsletmeId, MusteriId, KasaId, VardiyaId, 1m, TahsilatOdemeTuru.Nakit,
            "  ", KullaniciId, "a", new DateOnly(2026, 12, 25), Simdi));
        Assert.Throws<ArgumentException>(() => Tahsilat.Olustur(
            IsletmeId, MusteriId, KasaId, VardiyaId, 1m, TahsilatOdemeTuru.Nakit,
            "TAH-1", KullaniciId, new string('A', 65), new DateOnly(2026, 12, 25), Simdi));
    }

    [Fact]
    public void IptalEt_TamamlandiMakbuzuIptalEder_TekrarReddeder()
    {
        var makbuz = OrnekMakbuz();
        var iptalci = Guid.CreateVersion7();
        var iptalZamani = Simdi.AddHours(2);

        makbuz.IptalEt(iptalci, iptalZamani);

        Assert.Equal(TahsilatDurumu.IptalEdildi, makbuz.Durum);
        Assert.Equal(iptalZamani.ToUniversalTime(), makbuz.IptalZamani);
        Assert.Equal(iptalci, makbuz.IptalEdenKullaniciId);

        // §4: ikinci iptal istegi replay olarak ust katmanda no-op
        // doner; domain uzerinden tekrar iptal kararli hata.
        var hata = Assert.Throws<InvalidOperationException>(
            () => makbuz.IptalEt(iptalci, Simdi.AddHours(3)));
        Assert.Contains("TAHSILAT_DURUM", hata.Message);
        Assert.Contains("currentState=IptalEdildi", hata.Message);
    }

    [Fact]
    public void IptalEt_BosIptalEdenKimligi_Reddeder()
    {
        var makbuz = OrnekMakbuz();

        Assert.Throws<ArgumentException>(
            () => makbuz.IptalEt(Guid.Empty, Simdi.AddHours(1)));
    }
}
