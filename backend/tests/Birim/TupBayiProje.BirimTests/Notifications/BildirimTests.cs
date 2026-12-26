using TupBayiProje.Moduller.Notifications.Domain;
using Xunit;

namespace TupBayiProje.BirimTests.Notifications;

// TBP-185 (2/2) / SOT-NOT-001 + sozlesme 5.2: teslim ve kullanici
// durum makineleri — kapali gecis haritasi, terminal retler ve
// durum gecmisi uretimi.
public sealed class BildirimTests
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 26, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid IsletmeId = Guid.Parse("019b8f00-0000-7000-8000-000000000001");
    private static readonly Guid OlayId = Guid.Parse("019b8f00-0000-7000-8000-000000000002");
    private static readonly BildirimIcerigi Icerik = new("Baslik", "Govde", "/hedef");

    private static Bildirim IletilmisBildirim()
    {
        var bildirim = Bildirim.PlanlandiOlustur(
            IsletmeId, IsletmeId, BildirimSablonu.KanalUygulamaIci, OlayId,
            "DeliveryAttemptFailed", Icerik, Simdi);
        bildirim.GonderimeBasla(Simdi);
        bildirim.IletildiIsaretle(Simdi);
        return bildirim;
    }

    [Fact]
    public void PlanlandiOlustur_IletilmeyeKadar_GecmisKaydiDuser()
    {
        var bildirim = IletilmisBildirim();

        Assert.Equal(BildirimDurumu.Iletildi, bildirim.Durum);
        Assert.Equal(BildirimKullaniciDurumu.Okunmadi, bildirim.KullaniciDurumu);
        Assert.Equal(
            [("durum", "Planlandi", "Gonderiliyor"), ("durum", "Gonderiliyor", "Iletildi")],
            bildirim.Gecmis.Select(g => (g.Alan, g.Onceki, g.Sonraki)));
        Assert.Equal(BildirimSablonu.KanalUygulamaIci, bildirim.Kanal);
    }

    [Fact]
    public void TeslimGecisi_AtlananKenar_GecersizDurumHatasi()
    {
        var bildirim = Bildirim.PlanlandiOlustur(
            IsletmeId, IsletmeId, BildirimSablonu.KanalUygulamaIci, OlayId,
            "DeliveryAttemptFailed", Icerik, Simdi);

        var hata = Assert.Throws<InvalidOperationException>(() => bildirim.IletildiIsaretle(Simdi));
        Assert.StartsWith(Bildirim.HataKoduDurumGecersiz, hata.Message);
        Assert.Contains("currentState=Planlandi", hata.Message);
    }

    [Fact]
    public void KullaniciAksiyonu_IletilmemisBildirim_GecersizDurumHatasi()
    {
        var bildirim = Bildirim.PlanlandiOlustur(
            IsletmeId, IsletmeId, BildirimSablonu.KanalUygulamaIci, OlayId,
            "DeliveryAttemptFailed", Icerik, Simdi);

        Assert.StartsWith(
            Bildirim.HataKoduDurumGecersiz,
            Assert.Throws<InvalidOperationException>(() => bildirim.OkunduIsaretle(Simdi)).Message);
        Assert.StartsWith(
            Bildirim.HataKoduDurumGecersiz,
            Assert.Throws<InvalidOperationException>(() => bildirim.AksiyonAl(Simdi)).Message);
    }

    [Fact]
    public void Okundu_IletilmisBildirim_TekKenarYazilir()
    {
        var bildirim = IletilmisBildirim();

        bildirim.OkunduIsaretle(Simdi);

        Assert.Equal(BildirimKullaniciDurumu.Okundu, bildirim.KullaniciDurumu);
        var son = bildirim.Gecmis[bildirim.Gecmis.Count - 1];
        Assert.Equal(("kullanici_durumu", "Okunmadi", "Okundu"), (son.Alan, son.Onceki, son.Sonraki));
    }

    [Fact]
    public void KullaniciAksiyonu_TerminaldenSonra_GecersizDurumHatasi()
    {
        var okunan = IletilmisBildirim();
        okunan.OkunduIsaretle(Simdi);
        var aksiyonlu = IletilmisBildirim();
        aksiyonlu.AksiyonAl(Simdi);

        Assert.StartsWith(
            Bildirim.HataKoduDurumGecersiz,
            Assert.Throws<InvalidOperationException>(() => okunan.OkunduIsaretle(Simdi)).Message);
        Assert.StartsWith(
            Bildirim.HataKoduDurumGecersiz,
            Assert.Throws<InvalidOperationException>(() => okunan.AksiyonAl(Simdi)).Message);
        Assert.StartsWith(
            Bildirim.HataKoduDurumGecersiz,
            Assert.Throws<InvalidOperationException>(() => aksiyonlu.OkunduIsaretle(Simdi)).Message);
    }

    [Fact]
    public void TeslimGecisi_TerminaldenSonra_GecersizDurumHatasi()
    {
        var bildirim = IletilmisBildirim();

        Assert.StartsWith(
            Bildirim.HataKoduDurumGecersiz,
            Assert.Throws<InvalidOperationException>(() => bildirim.KarantinayaAt(Simdi)).Message);
    }

    [Fact]
    public void PlanlandiOlustur_BosKimlik_ArgumanHatasi()
    {
        Assert.Throws<ArgumentException>(() => Bildirim.PlanlandiOlustur(
            Guid.Empty, IsletmeId, "UYGULAMA_ICI", OlayId, "DeliveryAttemptFailed", Icerik, Simdi));
    }
}
