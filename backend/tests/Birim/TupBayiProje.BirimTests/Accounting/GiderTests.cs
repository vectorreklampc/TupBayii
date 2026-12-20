using TupBayiProje.Moduller.Accounting.Domain;
using Xunit;

namespace TupBayiProje.BirimTests.Accounting;

// TBP-145 / SOT-ACC-002 §2.4: operasyonel gider kaydi — kapali tur
// kumesi, pozitif tutar, 'Diger' icin zorunlu aciklama, zorunlu
// kasa/vardiya/kullanici/anahtar ve tek yonlu Kaydedildi -> IptalEdildi
// gecisi. Belge numarasi tasinmaz (§5 defer).
public sealed class GiderTests
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 26, 8, 0, 0, TimeSpan.Zero);
    private static readonly Guid IsletmeId = Guid.CreateVersion7();
    private static readonly Guid KasaId = Guid.CreateVersion7();
    private static readonly Guid VardiyaId = Guid.CreateVersion7();
    private static readonly Guid KullaniciId = Guid.CreateVersion7();

    private static Gider OrnekGider(
        GiderTuru turu = GiderTuru.Yakit, string? aciklama = "Arac yakiti") =>
        Gider.Olustur(
            IsletmeId, KasaId, VardiyaId, turu, 450m, aciklama,
            KullaniciId, "gdr-1", new DateOnly(2026, 12, 26), Simdi);

    [Fact]
    public void Olustur_V7KimlikAlanlariVeIsGunuAtar()
    {
        var gider = OrnekGider();

        Assert.NotEqual(Guid.Empty, gider.Id);
        Assert.Equal(7, gider.Id.Version);
        Assert.Equal(GiderDurumu.Kaydedildi, gider.Durum);
        Assert.Equal(GiderTuru.Yakit, gider.Turu);
        Assert.Equal(450m, gider.Tutar);
        Assert.Equal("Arac yakiti", gider.Aciklama);
        Assert.Equal("gdr-1", gider.IdempotencyAnahtari);
        Assert.Equal(new DateOnly(2026, 12, 26), gider.IsGunu);
        Assert.Equal(Simdi, gider.KayitZamani);
        Assert.Null(gider.IptalZamani);
        Assert.Null(gider.IptalEdenKullaniciId);
    }

    [Fact]
    public void Olustur_BosKimlikleriReddeder()
    {
        var hata = Assert.Throws<ArgumentException>(
            () => Gider.Olustur(
                Guid.Empty, KasaId, VardiyaId, GiderTuru.Kira, 100m, null,
                KullaniciId, "gdr-1", new DateOnly(2026, 12, 26), Simdi));
        Assert.Contains("GIDER_KIMLIK", hata.Message);
    }

    [Fact]
    public void Olustur_SifirVeNegatifTutariReddeder()
    {
        var hata = Assert.Throws<ArgumentOutOfRangeException>(
            () => Gider.Olustur(
                IsletmeId, KasaId, VardiyaId, GiderTuru.Kira, 0m, null,
                KullaniciId, "gdr-1", new DateOnly(2026, 12, 26), Simdi));
        Assert.Contains("GIDER_TUTAR", hata.Message);
    }

    [Fact]
    public void Olustur_DigerTuruAciklamasizVeBosluklReddeder()
    {
        var hata = Assert.Throws<ArgumentException>(
            () => OrnekGider(GiderTuru.Diger, aciklama: null));
        Assert.Contains("GIDER_ACIKLAMA", hata.Message);

        var bosluk = Assert.Throws<ArgumentException>(
            () => OrnekGider(GiderTuru.Diger, aciklama: "   "));
        Assert.Contains("GIDER_ACIKLAMA", bosluk.Message);
    }

    [Fact]
    public void Olustur_DigerDisiTurlerdeAciklamaOpsiyonel()
    {
        var gider = OrnekGider(GiderTuru.Nakliye, aciklama: null);

        Assert.Equal(GiderTuru.Nakliye, gider.Turu);
        Assert.Null(gider.Aciklama);
    }

    [Fact]
    public void Olustur_AciklamayiTrimEderVeUzunAciklamayiReddeder()
    {
        var gider = OrnekGider(GiderTuru.Diger, aciklama: "  Farkli gider  ");
        Assert.Equal("Farkli gider", gider.Aciklama);

        var hata = Assert.Throws<ArgumentException>(
            () => OrnekGider(aciklama: new string('a', 201)));
        Assert.Contains("GIDER_ACIKLAMA", hata.Message);
    }

    [Fact]
    public void Olustur_BosVeUzunAnahtariReddeder()
    {
        var bos = Assert.Throws<ArgumentException>(
            () => Gider.Olustur(
                IsletmeId, KasaId, VardiyaId, GiderTuru.Kira, 100m, null,
                KullaniciId, " ", new DateOnly(2026, 12, 26), Simdi));
        Assert.Contains("GIDER_ANAHTAR", bos.Message);

        var uzun = Assert.Throws<ArgumentException>(
            () => Gider.Olustur(
                IsletmeId, KasaId, VardiyaId, GiderTuru.Kira, 100m, null,
                KullaniciId, new string('k', 65), new DateOnly(2026, 12, 26), Simdi));
        Assert.Contains("GIDER_ANAHTAR", uzun.Message);
    }

    [Fact]
    public void IptalEt_TekYonluGecisVeAlanlariYazar()
    {
        var gider = OrnekGider();
        var iptalEden = Guid.CreateVersion7();

        gider.IptalEt(iptalEden, Simdi.AddHours(1));

        Assert.Equal(GiderDurumu.IptalEdildi, gider.Durum);
        Assert.Equal(iptalEden, gider.IptalEdenKullaniciId);
        Assert.Equal(Simdi.AddHours(1), gider.IptalZamani);
    }

    [Fact]
    public void IptalEt_IkinciCagriKararliDurumReddi()
    {
        var gider = OrnekGider();
        gider.IptalEt(Guid.CreateVersion7(), Simdi);

        var hata = Assert.Throws<InvalidOperationException>(
            () => gider.IptalEt(Guid.CreateVersion7(), Simdi));
        Assert.Contains("GIDER_DURUM", hata.Message);
        Assert.Contains("currentState=IptalEdildi", hata.Message);
    }

    [Fact]
    public void IptalEt_BosKullaniciKimliginiReddeder()
    {
        var gider = OrnekGider();

        var hata = Assert.Throws<ArgumentException>(
            () => gider.IptalEt(Guid.Empty, Simdi));
        Assert.Contains("GIDER_KIMLIK", hata.Message);
    }
}
