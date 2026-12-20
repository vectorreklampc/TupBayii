using TupBayiProje.Moduller.Billing.Domain;
using Xunit;

namespace TupBayiProje.BirimTests.Billing;

// TBP-166 SM-PAY-001 + §5: niyet makinesi tanimli gecisleri uygular; Basarili'den
// tek cikis Iade, deneme sonucu tek kez kapanir, saglayici olayi append-only'dir.
public sealed class OdemeNiyetiTests
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 21, 10, 0, 0, TimeSpan.Zero);

    private static OdemeSaglayiciOlayi BekleyenOlay(
        Guid niyetId,
        OdemeOlaySonucu sonuc = OdemeOlaySonucu.Basari) => OdemeSaglayiciOlayi.DogrulanmisSonuctanUret(
        new SaglayiciOlayDogrulamaSonucu.Dogrulanmis(
            new DogrulanmisSaglayiciOlayVerisi(
                niyetId, "evt_" + Guid.NewGuid().ToString("N")[..8], "payment.succeeded", Simdi, sonuc)),
        Simdi)!;

    private static OdemeNiyeti YeniNiyet() => OdemeNiyeti.Baslat(
        Guid.CreateVersion7(), tutar: 499.90m, paraBirimi: "TRY", idempotencyKey: "abonelik-1", Simdi);

    [Fact]
    public void Baslat_YeniNiyet_BeklemedeVeUuidV7()
    {
        var niyet = YeniNiyet();

        Assert.Equal(7, niyet.Id.Version);
        Assert.Equal(OdemeNiyetiDurumu.Beklemede, niyet.Durum);
        Assert.Equal(0, niyet.DenemeSayisi);
        Assert.Equal("abonelik-1", niyet.IdempotencyKey);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Baslat_GecersizTutar_Reddeder(decimal tutar) =>
        Assert.Throws<ArgumentOutOfRangeException>(
            () => OdemeNiyeti.Baslat(Guid.CreateVersion7(), tutar, "TRY", "k-1", Simdi));

    [Theory]
    [InlineData("try")] // kucuk harf
    [InlineData("TR")]
    [InlineData("TURK")]
    public void Baslat_GecersizParaBirimi_Reddeder(string birim) =>
        Assert.Throws<ArgumentException>(
            () => OdemeNiyeti.Baslat(Guid.CreateVersion7(), 10m, birim, "k-1", Simdi));

    [Fact]
    public void DenemeDongusu_BasarisizYeniDenemeSayacArttirir()
    {
        var niyet = YeniNiyet();

        niyet.DenemeyeGonder(Simdi);
        niyet.BasarisizYap(BekleyenOlay(niyet.Id, OdemeOlaySonucu.Basarisizlik), Simdi.AddMinutes(5));
        Assert.Equal(OdemeNiyetiDurumu.Basarisiz, niyet.Durum);

        // PAY-T04: Basarisiz'ten yeni deneme mumkun.
        niyet.DenemeyeGonder(Simdi.AddMinutes(10));
        Assert.Equal(OdemeNiyetiDurumu.Islemede, niyet.Durum);
        Assert.Equal(2, niyet.DenemeSayisi);

        niyet.BasariliYap(BekleyenOlay(niyet.Id), Simdi.AddMinutes(15));
        Assert.Equal(OdemeNiyetiDurumu.Basarili, niyet.Durum);
    }

    [Fact]
    public void Basarili_YalnizIadeyeGecebilir()
    {
        var niyet = YeniNiyet();
        niyet.DenemeyeGonder(Simdi);
        niyet.BasariliYap(BekleyenOlay(niyet.Id), Simdi);

        foreach (var gecis in new Action[]
        {
            () => niyet.DenemeyeGonder(Simdi),
            () => niyet.BasarisizYap(BekleyenOlay(niyet.Id, OdemeOlaySonucu.Basarisizlik), Simdi),
            () => niyet.IptalEt(Simdi),
        })
        {
            var hata = Assert.Throws<InvalidOperationException>(gecis);
            Assert.Contains(OdemeNiyeti.HataKoduGecisGecersiz, hata.Message);
        }

        niyet.IadeEt(BekleyenOlay(niyet.Id, OdemeOlaySonucu.Iade), Simdi.AddDays(1));
        Assert.Equal(OdemeNiyetiDurumu.Iade, niyet.Durum);

        var terminal = Assert.Throws<InvalidOperationException>(() => niyet.BasariliYap(BekleyenOlay(niyet.Id), Simdi));
        Assert.Contains(OdemeNiyeti.HataKoduGecisGecersiz, terminal.Message);
    }

    [Fact]
    public void Beklemede_DogrudanSonuclanamaz()
    {
        var niyet = YeniNiyet();

        var hata = Assert.Throws<InvalidOperationException>(() => niyet.BasariliYap(BekleyenOlay(niyet.Id), Simdi));
        Assert.Contains(OdemeNiyeti.HataKoduGecisGecersiz, hata.Message);
        Assert.Equal(OdemeNiyetiDurumu.Beklemede, niyet.Durum);
    }

    [Fact]
    public void BasariliYap_OlayiIslendiOlarakTuketir_TekrarKanitOlamaz()
    {
        var niyet = YeniNiyet();
        niyet.DenemeyeGonder(Simdi);
        var olay = BekleyenOlay(niyet.Id);

        niyet.BasariliYap(olay, Simdi);
        Assert.Equal(OdemeOlayIslemeDurumu.Islendi, olay.IslemeDurumu);

        // Tuketilen olay ikinci kez kanit kullanilamaz — replay korumasi.
        var hata = Assert.Throws<InvalidOperationException>(
            () => niyet.IadeEt(olay, Simdi.AddMinutes(1)));
        Assert.Contains("PAY_OLAY_GECERSIZ", hata.Message);
    }

    [Theory]
    [InlineData(OdemeOlaySonucu.Basarisizlik)]
    [InlineData(OdemeOlaySonucu.Iade)]
    [InlineData(OdemeOlaySonucu.Bilinmiyor)]
    public void BasariliYap_SonucEslesmeyenOlay_Reddeder(OdemeOlaySonucu sonuc)
    {
        var niyet = YeniNiyet();
        niyet.DenemeyeGonder(Simdi);

        var hata = Assert.Throws<InvalidOperationException>(
            () => niyet.BasariliYap(BekleyenOlay(niyet.Id, sonuc), Simdi));
        Assert.Contains("PAY_OLAY_GECERSIZ", hata.Message);
        Assert.Equal(OdemeNiyetiDurumu.Islemede, niyet.Durum);
    }

    [Fact]
    public void BasariliYap_BaskaNiyetinOlayi_Reddeder()
    {
        var niyet = YeniNiyet();
        niyet.DenemeyeGonder(Simdi);
        var baskaOlay = BekleyenOlay(Guid.CreateVersion7());

        var hata = Assert.Throws<InvalidOperationException>(() => niyet.BasariliYap(baskaOlay, Simdi));
        Assert.Contains("PAY_OLAY_GECERSIZ", hata.Message);
        Assert.Equal(OdemeOlayIslemeDurumu.Bekliyor, baskaOlay.IslemeDurumu);
    }

    [Fact]
    public void IadeEt_SonucEslesmeyenOlay_Reddeder()
    {
        var niyet = YeniNiyet();
        niyet.DenemeyeGonder(Simdi);
        niyet.BasariliYap(BekleyenOlay(niyet.Id), Simdi);

        var hata = Assert.Throws<InvalidOperationException>(
            () => niyet.IadeEt(BekleyenOlay(niyet.Id, OdemeOlaySonucu.Basari), Simdi));
        Assert.Contains("PAY_OLAY_GECERSIZ", hata.Message);
        Assert.Equal(OdemeNiyetiDurumu.Basarili, niyet.Durum);
    }

    [Fact]
    public void Deneme_SonucTekKezKapanir()
    {
        var deneme = OdemeDenemesi.Baslat(Guid.CreateVersion7(), "prov-1", Simdi);
        deneme.Sonuclandir("SUCCESS", Simdi.AddMinutes(1));

        Assert.True(deneme.SonuclandiMi);
        var hata = Assert.Throws<InvalidOperationException>(
            () => deneme.Sonuclandir("FAILED", Simdi.AddMinutes(2)));
        Assert.Contains("PAY_DENEME_KAPALI", hata.Message);
        Assert.Equal("SUCCESS", deneme.SonucKodu);
    }

    [Fact]
    public void SaglayiciOlayi_KayitSonrasiDegismez_AlanlarKorunur()
    {
        var niyetId = Guid.CreateVersion7();
        var olayZamani = Simdi.AddMinutes(3);

        var olay = OdemeSaglayiciOlayi.DogrulanmisSonuctanUret(
            new SaglayiciOlayDogrulamaSonucu.Dogrulanmis(
                new DogrulanmisSaglayiciOlayVerisi(
                    niyetId, "evt_123", "payment.succeeded", olayZamani, OdemeOlaySonucu.Basari)),
            Simdi)!;

        Assert.Equal(7, olay.Id.Version);
        Assert.Equal(niyetId, olay.OdemeNiyetiId);
        Assert.Equal("evt_123", olay.SaglayiciOlayId);
        // Kayit yolu Islendi uretemez — olay ancak niyet gecisiyle tuketilir.
        Assert.Equal(OdemeOlayIslemeDurumu.Bekliyor, olay.IslemeDurumu);
        Assert.Equal(Simdi, olay.AlinmaZamani);
    }

    [Fact]
    public void SaglayiciOlayi_SirasiBelirsizKarantina_Kaydedilebilir()
    {
        var olay = OdemeSaglayiciOlayi.DogrulanmisSonuctanUret(
            new SaglayiciOlayDogrulamaSonucu.Karantina(
                new DogrulanmisSaglayiciOlayVerisi(
                    null, "evt_orphan", "payment.unknown", Simdi, OdemeOlaySonucu.Bilinmiyor),
                "niyet-eslenemedi"),
            Simdi)!;

        Assert.Null(olay.OdemeNiyetiId);
        Assert.Equal(OdemeOlayIslemeDurumu.SirasiBelirsiz, olay.IslemeDurumu);
    }
}
