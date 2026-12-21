using TupBayiProje.Moduller.Billing.Domain;
using Xunit;

namespace TupBayiProje.BirimTests.Billing;

// TBP-168 / sozlesme §3, §5: provider portunun guven siniri — artefakt uretimi
// yalniz dogrulanmis/karantina sonuclarindan dogar; ImzaGecersiz ve YukGecersiz
// artefakt ve state etkisi uretemez (INV-PAY-001). Vendor olmadan port ve seam
// sekil ve sinirlariyla dogrulanir.
public sealed class OdemeSaglayiciPortTests
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 22, 10, 0, 0, TimeSpan.Zero);

    private static readonly IReadOnlyDictionary<string, string> Basliklar =
        new Dictionary<string, string> { ["x-saglayici-imza"] = "sig" };

    private static DogrulanmisSaglayiciOlayVerisi Veri(
        Guid? niyetId,
        OdemeOlaySonucu sonuc = OdemeOlaySonucu.Basari,
        string? saglayiciDenemeId = null) =>
        new(niyetId, "evt_test", "payment.succeeded", Simdi, sonuc, saglayiciDenemeId);

    private static SaglayiciOlayZarfi Zarf() => new(new byte[] { 1, 2, 3 }, Basliklar);

    private sealed class SahteSaglayici(SaglayiciOlayDogrulamaSonucu sonuc) : IOdemeSaglayicisi
    {
        public Task<SaglayiciOlayDogrulamaSonucu> WebhookDogrulaAsync(
            SaglayiciOlayZarfi zarf, CancellationToken iptal = default) =>
            Task.FromResult(sonuc);

        public Task<SaglayiciDenemeSonucu> DenemeBaslatAsync(
            OdemeDenemeIstegi istek, CancellationToken iptal = default) =>
            Task.FromResult<SaglayiciDenemeSonucu>(new SaglayiciDenemeSonucu.Kabul("prov-dnm-1"));

        public Task<SaglayiciKomutSonucu> DenemeIptalAsync(
            string saglayiciDenemeId, CancellationToken iptal = default) =>
            Task.FromResult<SaglayiciKomutSonucu>(new SaglayiciKomutSonucu.Tamam());

        public Task<SaglayiciKomutSonucu> IadeBaslatAsync(
            OdemeIadeIstegi istek, CancellationToken iptal = default) =>
            Task.FromResult<SaglayiciKomutSonucu>(new SaglayiciKomutSonucu.Tamam());
    }

    private sealed class HataliSaglayici(
        SaglayiciDenemeSonucu denemeSonucu, SaglayiciKomutSonucu komutSonucu) : IOdemeSaglayicisi
    {
        public Task<SaglayiciOlayDogrulamaSonucu> WebhookDogrulaAsync(
            SaglayiciOlayZarfi zarf, CancellationToken iptal = default) =>
            throw new NotSupportedException();

        public Task<SaglayiciDenemeSonucu> DenemeBaslatAsync(
            OdemeDenemeIstegi istek, CancellationToken iptal = default) =>
            Task.FromResult(denemeSonucu);

        public Task<SaglayiciKomutSonucu> DenemeIptalAsync(
            string saglayiciDenemeId, CancellationToken iptal = default) =>
            Task.FromResult(komutSonucu);

        public Task<SaglayiciKomutSonucu> IadeBaslatAsync(
            OdemeIadeIstegi istek, CancellationToken iptal = default) =>
            Task.FromResult(komutSonucu);
    }

    [Fact]
    public async Task DogrulanmisOlay_BekliyorArtefaktiUretir()
    {
        var niyet = OdemeNiyeti.Baslat(
            Guid.CreateVersion7(), 100m, "TRY", "k-1", Simdi);
        var adapter = new SahteSaglayici(new SaglayiciOlayDogrulamaSonucu.Dogrulanmis(Veri(niyet.Id)));

        var sonuc = await adapter.WebhookDogrulaAsync(Zarf());
        var olay = OdemeSaglayiciOlayi.DogrulanmisSonuctanUret(sonuc, Simdi);

        Assert.NotNull(olay);
        Assert.Equal(OdemeOlayIslemeDurumu.Bekliyor, olay!.IslemeDurumu);
        Assert.Equal(OdemeOlaySonucu.Basari, olay.Sonuc);
        Assert.Equal(niyet.Id, olay.OdemeNiyetiId);
    }

    [Fact]
    public async Task DogrulanmisOlay_NiyetGecisiniKanitlar()
    {
        var niyet = OdemeNiyeti.Baslat(
            Guid.CreateVersion7(), 100m, "TRY", "k-1", Simdi);
        niyet.DenemeyeGonder(Simdi);
        var adapter = new SahteSaglayici(new SaglayiciOlayDogrulamaSonucu.Dogrulanmis(Veri(niyet.Id)));

        var olay = OdemeSaglayiciOlayi.DogrulanmisSonuctanUret(
            await adapter.WebhookDogrulaAsync(Zarf()), Simdi);
        niyet.BasariliYap(olay!, Simdi);

        Assert.Equal(OdemeNiyetiDurumu.Basarili, niyet.Durum);
        Assert.Equal(OdemeOlayIslemeDurumu.Islendi, olay!.IslemeDurumu);
    }

    [Fact]
    public async Task ImzaGecersiz_ArtefaktVeStateEtkisiUretmez()
    {
        var niyet = OdemeNiyeti.Baslat(
            Guid.CreateVersion7(), 100m, "TRY", "k-1", Simdi);
        niyet.DenemeyeGonder(Simdi);
        var adapter = new SahteSaglayici(
            new SaglayiciOlayDogrulamaSonucu.ImzaGecersiz("IMZA_UYUSMUYOR"));

        var olay = OdemeSaglayiciOlayi.DogrulanmisSonuctanUret(
            await adapter.WebhookDogrulaAsync(Zarf()), Simdi);

        Assert.Null(olay);
        Assert.Equal(OdemeNiyetiDurumu.Islemede, niyet.Durum);
    }

    [Fact]
    public async Task YukGecersiz_ArtefaktUretmez()
    {
        var adapter = new SahteSaglayici(
            new SaglayiciOlayDogrulamaSonucu.YukGecersiz("olay-id-eksik"));

        var olay = OdemeSaglayiciOlayi.DogrulanmisSonuctanUret(
            await adapter.WebhookDogrulaAsync(Zarf()), Simdi);

        Assert.Null(olay);
    }

    [Fact]
    public async Task Karantina_SirasiBelirsizArtefaktiUretir()
    {
        var adapter = new SahteSaglayici(
            new SaglayiciOlayDogrulamaSonucu.Karantina(Veri(null), "niyet-eslenemedi"));

        var olay = OdemeSaglayiciOlayi.DogrulanmisSonuctanUret(
            await adapter.WebhookDogrulaAsync(Zarf()), Simdi);

        Assert.NotNull(olay);
        Assert.Equal(OdemeOlayIslemeDurumu.SirasiBelirsiz, olay!.IslemeDurumu);
        Assert.Null(olay.OdemeNiyetiId);
    }

    [Fact]
    public async Task KarantinaArtefakti_GecisTetikleyemez()
    {
        // §5 kural 3: niyeti bilinen SirasiBelirsiz olay bile state'e
        // uygulanamaz — Bekliyor disi olay kanit dogrulamasini gecemez.
        var niyet = OdemeNiyeti.Baslat(
            Guid.CreateVersion7(), 100m, "TRY", "k-1", Simdi);
        niyet.DenemeyeGonder(Simdi);
        var adapter = new SahteSaglayici(
            new SaglayiciOlayDogrulamaSonucu.Karantina(Veri(niyet.Id), "sira-belirsiz"));

        var olay = OdemeSaglayiciOlayi.DogrulanmisSonuctanUret(
            await adapter.WebhookDogrulaAsync(Zarf()), Simdi, eslenenNiyetId: niyet.Id);

        Assert.NotNull(olay);
        Assert.Equal(niyet.Id, olay!.OdemeNiyetiId);
        var hata = Assert.Throws<InvalidOperationException>(() => niyet.BasariliYap(olay!, Simdi));
        Assert.Contains("PAY_OLAY_GECERSIZ", hata.Message);
        Assert.Equal(OdemeNiyetiDurumu.Islemede, niyet.Durum);
    }

    [Fact]
    public void DogrulanmisOlay_Niyetsiz_GecersizSonucVerir()
    {
        var sonuc = new SaglayiciOlayDogrulamaSonucu.Dogrulanmis(Veri(null));

        var hata = Assert.Throws<InvalidOperationException>(
            () => OdemeSaglayiciOlayi.DogrulanmisSonuctanUret(sonuc, Simdi));
        Assert.Contains("PAY_OLAY_GECERSIZ", hata.Message);
    }

    [Fact]
    public void DogrulanmisSonuctanUret_KarantinaDali_BeyanDogrulanmadanBaglanmaz()
    {
        // Yetim niyet: adapter'in bildirdigi niyet DB'de yok — cagiran
        // eslenenNiyetId: null gecer; artefakt payload beyanini baglayamaz,
        // aksi halde fk_odeme_saglayici_olayi_niyet ihlaliyle yazim
        // engellenirdi (SonuctanKarantinayaAl ile ayni dogrulanmis-bag kurali).
        var sonuc = new SaglayiciOlayDogrulamaSonucu.Karantina(
            Veri(Guid.CreateVersion7()), "sira-belirsiz");

        var olay = OdemeSaglayiciOlayi.DogrulanmisSonuctanUret(sonuc, Simdi);

        Assert.NotNull(olay);
        Assert.Equal(OdemeOlayIslemeDurumu.SirasiBelirsiz, olay!.IslemeDurumu);
        Assert.Null(olay.OdemeNiyetiId);
    }

    [Fact]
    public void DogrulanmisSonuctanUret_NullSonuc_Reddeder() =>
        Assert.Throws<ArgumentNullException>(
            () => OdemeSaglayiciOlayi.DogrulanmisSonuctanUret(null!, Simdi));

    [Fact]
    public void DogrulanmisSonuctanUret_EslenenNiyetId_VeriNiyetsizseDoldurur()
    {
        // Webhook niyet tasimiyorsa TBP-169 inbox'u saglayici denemesinden
        // cozdugu niyeti seam'e verir.
        var niyetId = Guid.CreateVersion7();
        var sonuc = new SaglayiciOlayDogrulamaSonucu.Dogrulanmis(Veri(null, saglayiciDenemeId: "prov-dnm-1"));

        var olay = OdemeSaglayiciOlayi.DogrulanmisSonuctanUret(sonuc, Simdi, eslenenNiyetId: niyetId);

        Assert.NotNull(olay);
        Assert.Equal(niyetId, olay!.OdemeNiyetiId);
        Assert.Equal(OdemeOlayIslemeDurumu.Bekliyor, olay.IslemeDurumu);
    }

    [Fact]
    public void DogrulanmisSonuctanUret_CelisenNiyetler_FailClosed()
    {
        // Adapter'in bildirdigi niyet ile inbox eslemesi farkli — kanit
        // celiskisi sessiz cozulmez.
        var sonuc = new SaglayiciOlayDogrulamaSonucu.Dogrulanmis(Veri(Guid.CreateVersion7()));

        var hata = Assert.Throws<InvalidOperationException>(
            () => OdemeSaglayiciOlayi.DogrulanmisSonuctanUret(
                sonuc, Simdi, eslenenNiyetId: Guid.CreateVersion7()));
        Assert.Contains("PAY_OLAY_GECERSIZ", hata.Message);
    }

    [Fact]
    public void SonuctanKarantinayaAl_Dogrulanmis_NiyetsizVeSirasiBelirsizUretir()
    {
        // TBP-169/170: adapter'in bildirdigi niyet DB'de yok (yetim) —
        // guvenli bag yoksa artefakt niyetsiz saklanir; payload beyani
        // fk_odeme_saglayici_olayi_niyet ihlaline yol acacagi icin baglanamaz.
        var sonuc = new SaglayiciOlayDogrulamaSonucu.Dogrulanmis(Veri(Guid.CreateVersion7()));

        var olay = OdemeSaglayiciOlayi.SonuctanKarantinayaAl(sonuc, Simdi);

        Assert.NotNull(olay);
        Assert.Equal(OdemeOlayIslemeDurumu.SirasiBelirsiz, olay!.IslemeDurumu);
        Assert.Null(olay.OdemeNiyetiId);
    }

    [Fact]
    public void SonuctanKarantinayaAl_DogrulanmisNiyet_DogrulananBaglanir()
    {
        // §5.3 sira belirsizligi: niyet DB'de var ve dogrulandi — artefakt
        // dogrulanan niyetle saklanir (operator cozumunde izlenebilirlik).
        var niyetId = Guid.CreateVersion7();
        var sonuc = new SaglayiciOlayDogrulamaSonucu.Dogrulanmis(Veri(niyetId));

        var olay = OdemeSaglayiciOlayi.SonuctanKarantinayaAl(sonuc, Simdi, dogrulanmisNiyetId: niyetId);

        Assert.NotNull(olay);
        Assert.Equal(niyetId, olay!.OdemeNiyetiId);
    }

    [Fact]
    public void SonuctanKarantinayaAl_CelisenBeyanVeDogrulama_FailClosed()
    {
        var sonuc = new SaglayiciOlayDogrulamaSonucu.Dogrulanmis(Veri(Guid.CreateVersion7()));

        var hata = Assert.Throws<InvalidOperationException>(
            () => OdemeSaglayiciOlayi.SonuctanKarantinayaAl(
                sonuc, Simdi, dogrulanmisNiyetId: Guid.CreateVersion7()));
        Assert.Contains("PAY_OLAY_GECERSIZ", hata.Message);
    }

    [Fact]
    public void SonuctanKarantinayaAl_ImzaVeYukGecersiz_ArtefaktUretmez()
    {
        Assert.Null(OdemeSaglayiciOlayi.SonuctanKarantinayaAl(
            new SaglayiciOlayDogrulamaSonucu.ImzaGecersiz("IMZA_UYUSMUYOR"), Simdi));
        Assert.Null(OdemeSaglayiciOlayi.SonuctanKarantinayaAl(
            new SaglayiciOlayDogrulamaSonucu.YukGecersiz("bozuk-govde"), Simdi));
    }

    [Fact]
    public void DogrulanmisVeri_TanimlanmamisSonuc_Reddeder() =>
        Assert.Throws<ArgumentException>(
            () => new DogrulanmisSaglayiciOlayVerisi(
                Guid.CreateVersion7(), "evt_x", "payment.succeeded", Simdi, (OdemeOlaySonucu)99));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void DogrulanmisVeri_BosDenemeReferansi_Reddeder(string referans) =>
        Assert.Throws<ArgumentException>(
            () => new DogrulanmisSaglayiciOlayVerisi(
                Guid.CreateVersion7(), "evt_x", "payment.succeeded", Simdi,
                OdemeOlaySonucu.Basari, referans));

    [Fact]
    public void Zarf_NullBasliklar_Reddeder() =>
        Assert.Throws<ArgumentNullException>(
            () => new SaglayiciOlayZarfi(new byte[] { 1 }, null!));

    [Fact]
    public void Veri_UzunlukSinirlari_DogrulaIleHizali()
    {
        // Mint aninda Dogrula ile ayni ust sinirlar uygulanir — uzun id/tip
        // ancak artefakt uretiminde degil veri uretiminde reddedilir.
        Assert.Throws<ArgumentException>(() => new DogrulanmisSaglayiciOlayVerisi(
            null, new string('x', OdemeSaglayiciOlayi.MaksimumOlayIdUzunlugu + 1),
            "payment.succeeded", Simdi, OdemeOlaySonucu.Basari));
        Assert.Throws<ArgumentException>(() => new DogrulanmisSaglayiciOlayVerisi(
            null, "evt_test", new string('x', OdemeSaglayiciOlayi.MaksimumOlayTipiUzunlugu + 1),
            Simdi, OdemeOlaySonucu.Basari));
        Assert.Throws<ArgumentException>(() => new DogrulanmisSaglayiciOlayVerisi(
            null, "evt_test", "payment.succeeded", Simdi, OdemeOlaySonucu.Basari,
            new string('x', OdemeDenemesi.MaksimumSaglayiciReferansUzunlugu + 1)));
    }

    [Fact]
    public void Zarf_BasliklarDegismezVeKaynakKopyadanBagimsiz()
    {
        var kaynak = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["X-Signature"] = "abc",
        };
        var zarf = new SaglayiciOlayZarfi(new byte[] { 1 }, kaynak);

        // Zarf uzerinden mutasyon NotSupported; kaynak mutasyonu zarfı etkilemez.
        Assert.Throws<NotSupportedException>(
            () => ((IDictionary<string, string>)zarf.Basliklar).Add("Yeni", "deger"));
        kaynak["X-Signature"] = "bozuk";
        Assert.Equal("abc", zarf.Basliklar["x-signature"]);
    }

    [Fact]
    public void Zarf_BasliklarCaseInsensitiveVeSmugglingKorumali()
    {
        // RFC 9110: baslik adi yazimi onemsiz — adapter istedigi yazimla okur.
        var zarf = new SaglayiciOlayZarfi(
            new byte[] { 1 }, new Dictionary<string, string> { ["X-Saglayici-IMZA"] = "sig" });
        Assert.True(zarf.Basliklar.TryGetValue("x-saglayici-imza", out var deger));
        Assert.Equal("sig", deger);

        // Ayni adin farkli yazimlarla tekrari header smuggling'dir — ret.
        Assert.Throws<ArgumentException>(
            () => new SaglayiciOlayZarfi(
                new byte[] { 1 },
                new Dictionary<string, string> { ["X-Sig"] = "a", ["x-sig"] = "b" }));
    }

    [Fact]
    public void IstekKayitlari_SinirKorumalari()
    {
        Assert.Throws<ArgumentException>(
            () => new OdemeDenemeIstegi(Guid.Empty, Guid.CreateVersion7(), 10m, "TRY", "k-1"));
        Assert.Throws<ArgumentException>(
            () => new OdemeDenemeIstegi(Guid.CreateVersion7(), Guid.Empty, 10m, "TRY", "k-1"));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new OdemeDenemeIstegi(Guid.CreateVersion7(), Guid.CreateVersion7(), 0m, "TRY", "k-1"));
        Assert.Throws<ArgumentException>(
            () => new OdemeDenemeIstegi(Guid.CreateVersion7(), Guid.CreateVersion7(), 10m, "try", "k-1"));
        Assert.Throws<ArgumentException>(
            () => new OdemeDenemeIstegi(Guid.CreateVersion7(), Guid.CreateVersion7(), 10m, "TRY", " "));
        Assert.Throws<ArgumentException>(
            () => new OdemeIadeIstegi(Guid.CreateVersion7(), "", 10m, "TRY", "ref-1"));
        Assert.Throws<ArgumentException>(
            () => new OdemeIadeIstegi(Guid.CreateVersion7(), "prov-dnm-1", 10m, "TRY", ""));
    }

    [Fact]
    public void DogrulanmisVeri_BosNiyetId_Reddeder() =>
        Assert.Throws<ArgumentException>(
            () => new DogrulanmisSaglayiciOlayVerisi(
                Guid.Empty, "evt_x", "payment.succeeded", Simdi, OdemeOlaySonucu.Basari));

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void DogrulanmisVeri_BosOlayKimligi_Reddeder(string olayId) =>
        Assert.Throws<ArgumentException>(
            () => new DogrulanmisSaglayiciOlayVerisi(
                Guid.CreateVersion7(), olayId, "payment.succeeded", Simdi, OdemeOlaySonucu.Basari));

    [Fact]
    public async Task BilinmiyorSonuc_ArtefaktGorunurKalir_GecisTetikleyemez()
    {
        var niyet = OdemeNiyeti.Baslat(
            Guid.CreateVersion7(), 100m, "TRY", "k-1", Simdi);
        niyet.DenemeyeGonder(Simdi);
        var adapter = new SahteSaglayici(
            new SaglayiciOlayDogrulamaSonucu.Dogrulanmis(Veri(niyet.Id, OdemeOlaySonucu.Bilinmiyor)));

        var olay = OdemeSaglayiciOlayi.DogrulanmisSonuctanUret(
            await adapter.WebhookDogrulaAsync(Zarf()), Simdi);

        Assert.NotNull(olay); // append-only gorunurluk
        var hata = Assert.Throws<InvalidOperationException>(() => niyet.BasariliYap(olay!, Simdi));
        Assert.Contains("PAY_OLAY_GECERSIZ", hata.Message);
    }

    [Fact]
    public async Task DenemePortu_KapaliSonuclariTasir()
    {
        var adapter = new SahteSaglayici(new SaglayiciOlayDogrulamaSonucu.ImzaGecersiz("IMZA_EKSIK"));

        var kabul = Assert.IsType<SaglayiciDenemeSonucu.Kabul>(
            await adapter.DenemeBaslatAsync(
                new OdemeDenemeIstegi(Guid.CreateVersion7(), Guid.CreateVersion7(), 10m, "TRY", "k-1")));
        Assert.Equal("prov-dnm-1", kabul.SaglayiciDenemeId);
        Assert.IsType<SaglayiciKomutSonucu.Tamam>(await adapter.DenemeIptalAsync("prov-1"));
        Assert.IsType<SaglayiciKomutSonucu.Tamam>(
            await adapter.IadeBaslatAsync(
                new OdemeIadeIstegi(Guid.CreateVersion7(), "prov-dnm-1", 10m, "TRY", "ref-1")));
    }

    [Fact]
    public async Task DenemePortu_HataSonuclari_KodTasir()
    {
        var adapter = new HataliSaglayici(
            new SaglayiciDenemeSonucu.GeciciHata("PROVIDER_TIMEOUT"),
            new SaglayiciKomutSonucu.KaliciHata("PROVIDER_REJECTED"));

        var gecici = Assert.IsType<SaglayiciDenemeSonucu.GeciciHata>(
            await adapter.DenemeBaslatAsync(
                new OdemeDenemeIstegi(Guid.CreateVersion7(), Guid.CreateVersion7(), 10m, "TRY", "k-1")));
        Assert.Equal("PROVIDER_TIMEOUT", gecici.Kod);
        var kalici = Assert.IsType<SaglayiciKomutSonucu.KaliciHata>(
            await adapter.IadeBaslatAsync(
                new OdemeIadeIstegi(Guid.CreateVersion7(), "prov-dnm-1", 10m, "TRY", "ref-1")));
        Assert.Equal("PROVIDER_REJECTED", kalici.Kod);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Sonuclar_BosKodVeReferans_Reddeder(string bos)
    {
        Assert.Throws<ArgumentException>(() => new SaglayiciDenemeSonucu.Kabul(bos));
        Assert.Throws<ArgumentException>(() => new SaglayiciDenemeSonucu.GeciciHata(bos));
        Assert.Throws<ArgumentException>(() => new SaglayiciKomutSonucu.KaliciHata(bos));
        Assert.Throws<ArgumentException>(() => new SaglayiciOlayDogrulamaSonucu.ImzaGecersiz(bos));
        Assert.Throws<ArgumentException>(() => new SaglayiciOlayDogrulamaSonucu.YukGecersiz(bos));
    }
}
