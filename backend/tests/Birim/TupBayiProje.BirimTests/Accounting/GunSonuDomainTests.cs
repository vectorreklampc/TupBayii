using TupBayiProje.Moduller.Accounting.Domain;
using Xunit;

namespace TupBayiProje.BirimTests.Accounting;

// TBP-147 / sozlesme §2.6: GunSonu durum makinesi ve write-once
// alanlarin domain-kanit testleri.
public sealed class GunSonuDomainTests
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 20, 18, 0, 0, TimeSpan.Zero);

    private static GunSonu Sayim(decimal sayilan, decimal beklenen, bool zorunlu = true) =>
        GunSonu.SayimKaydiOlustur(
            Guid.CreateVersion7(), Guid.CreateVersion7(), new DateOnly(2026, 12, 20),
            sayilan, beklenen, Guid.CreateVersion7(), zorunlu, Simdi);

    [Fact]
    public void SayimKaydiOlustur_FarkSifirVeyaOnaysiz_AcikAcar()
    {
        Assert.Equal(GunSonuDurumu.Acik, Sayim(110m, 110m).Durum);
        Assert.Equal(GunSonuDurumu.Acik, Sayim(115m, 110m, zorunlu: false).Durum);
    }

    [Fact]
    public void SayimKaydiOlustur_FarkliVeZorunlu_FarkOnayiBekliyor()
    {
        var kayit = Sayim(115m, 110m);
        Assert.Equal(GunSonuDurumu.FarkOnayiBekliyor, kayit.Durum);
        Assert.Equal(5m, kayit.Fark);
        Assert.Equal(110m, kayit.BeklenenTutar);
        Assert.Null(kayit.FarkOnayKullaniciId);
        Assert.Null(kayit.FarkOnayZamani);
    }

    [Fact]
    public void SayimKaydiOlustur_NegatifSayimVeyaBosKullanici_Reddeder()
    {
        Assert.Contains("SAYIM_GECERSIZ", Assert.Throws<ArgumentException>(
            () => Sayim(-1m, 0m)).Message);
        Assert.Contains("SAYIM_KULLANICI", Assert.Throws<ArgumentException>(
            () => GunSonu.SayimKaydiOlustur(
                Guid.CreateVersion7(), Guid.CreateVersion7(), new DateOnly(2026, 12, 20),
                100m, 100m, Guid.Empty, true, Simdi)).Message);
    }

    [Fact]
    public void FarkiOnayla_FarkOnayiBekliyor_KapaliyaCekerVeOnayiYazar()
    {
        var sayimYapan = Guid.CreateVersion7();
        var kayit = GunSonu.SayimKaydiOlustur(
            Guid.CreateVersion7(), Guid.CreateVersion7(), new DateOnly(2026, 12, 20),
            115m, 110m, sayimYapan, true, Simdi);
        var onaylayan = Guid.CreateVersion7();

        kayit.FarkiOnayla(onaylayan, Simdi);

        Assert.Equal(GunSonuDurumu.Kapali, kayit.Durum);
        Assert.Equal(onaylayan, kayit.FarkOnayKullaniciId);
        Assert.Equal(Simdi, kayit.FarkOnayZamani);
    }

    [Fact]
    public void FarkiOnayla_SayimciKendisiVeyaYanlisDurum_Reddeder()
    {
        var sayimYapan = Guid.CreateVersion7();
        var kayit = GunSonu.SayimKaydiOlustur(
            Guid.CreateVersion7(), Guid.CreateVersion7(), new DateOnly(2026, 12, 20),
            115m, 110m, sayimYapan, true, Simdi);

        Assert.Contains("FARK_ONAY_YETKI", Assert.Throws<InvalidOperationException>(
            () => kayit.FarkiOnayla(sayimYapan, Simdi)).Message);

        var acik = Sayim(110m, 110m);
        Assert.Contains("GUN_SONU_DURUM", Assert.Throws<InvalidOperationException>(
            () => acik.FarkiOnayla(Guid.CreateVersion7(), Simdi)).Message);
    }

    [Fact]
    public void Kapat_YalnizAcikKayittanKapaliyaGecer()
    {
        var acik = Sayim(110m, 110m);
        acik.Kapat();
        Assert.Equal(GunSonuDurumu.Kapali, acik.Durum);

        Assert.Contains("GUN_SONU_DURUM", Assert.Throws<InvalidOperationException>(
            () => acik.Kapat()).Message);
        Assert.Contains("GUN_SONU_DURUM", Assert.Throws<InvalidOperationException>(
            () => Sayim(115m, 110m).Kapat()).Message);
    }
}
