using Microsoft.EntityFrameworkCore;
using Npgsql;
using TupBayiProje.Moduller.Customers.Altyapi;
using TupBayiProje.Moduller.Licensing.Sozlesmeler;
using TupBayiProje.Moduller.Pricing.Altyapi;
using TupBayiProje.Moduller.Sync.Altyapi;
using TupBayiProje.Moduller.Sync.Domain;
using TupBayiProje.Moduller.Sync.Sozlesmeler;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using TupBayiProje.Moduller.Tenancy.Domain;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;
using TupBayiProje.Moduller.Tenancy.Uygulama;
using TupBayiProje.Moduller.TenantOperations.Altyapi;
using Xunit;

namespace TupBayiProje.EntegrasyonTests;

// TBP-158 / SOT-SYN-001 / ADR-008 / sozlesme §4-§5: server tarafi
// sira ve idempotency dogrulamasinin kaniti — komutId dedupe replay,
// idempotencyKey ayni-payload replay / farkli-payload conflict,
// (tenant, cihaz) sira sayaci + bosluk izi, tenant/actor/cihaz
// yeniden dogrulamasi. Pricing adimi tup.append_only_engelle()'i
// kurar; Sync'in sira ondan sonradir.
[Collection(PostgreSqlKoleksiyonu.Ad)]
public sealed class SenkronVeritabaniTests(PostgreSqlKonteyneri postgreSql)
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);

    private static readonly IReadOnlyList<TenantMigrationAdimi> TumAdimlar =
    [
        .. TenantOperationsMigrationAdimlari.Adimlar,
        .. CustomersMigrationAdimlari.Adimlar,
        .. PricingMigrationAdimlari.Adimlar,
        .. SyncMigrationAdimlari.Adimlar,
    ];

    [Fact]
    public async Task UygulaAsync_SenkronSurumu_TablolariVeGecmisKaydiniKurar()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TumAdimlar);

        await uygulayici.UygulaAsync(dize, SyncMigrationAdimlari.CozumSurumu);

        foreach (var tablo in new[]
        {
            "senkron_komut", "senkron_cihaz_durum", "senkron_cihaz", "senkron_sira_boslugu",
        })
        {
            Assert.True(await TabloVarMiAsync(dize, tablo), $"{tablo} kurulmali");
        }
        // TenantOps 9 + Customers 4 + Pricing 1 + Sync 2.
        Assert.Equal(
            16,
            await KayitSayisiAsync(dize, $"tup.{SqlTenantMigrationUygulayici.GecmisTablosu}"));
    }

    [Fact]
    public async Task KomutAl_GecerliZarf_KabulVeSiraIlerler()
    {
        var (dize, tenantBaglami, cihazId, kullaniciId) = await SahneAsync();
        var alim = Alim(dize, tenantBaglami);

        var sonuc = await alim.KomutAlAsync(Zarf(cihazId, kullaniciId, tenantBaglami, 1), kullaniciId);

        Assert.Equal("KabulEdildi", sonuc.Durum);
        Assert.False(sonuc.Replay);
        Assert.Null(sonuc.TerminalKod);
        Assert.Equal(1, sonuc.SonIslenenSira);
        Assert.Empty(sonuc.EksikSiralar);

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        var komut = Assert.Single(await oku.SenkronKomutlar.ToListAsync());
        Assert.Equal(SenkronKomutDurumu.KabulEdildi, komut.Durum);
        Assert.Equal(Simdi, komut.KabulZamani); // §5: server saati
    }

    [Fact]
    public async Task KomutAl_AyniKomutId_IlkKarariReplayEder()
    {
        var (dize, tenantBaglami, cihazId, kullaniciId) = await SahneAsync();
        var alim = Alim(dize, tenantBaglami);
        var zarf = Zarf(cihazId, kullaniciId, tenantBaglami, 1);

        var ilk = await alim.KomutAlAsync(zarf, kullaniciId);
        var ikinci = await alim.KomutAlAsync(zarf, kullaniciId);

        Assert.False(ilk.Replay);
        Assert.True(ikinci.Replay);
        Assert.Equal(ilk.Durum, ikinci.Durum);
        Assert.Equal(1, ikinci.SonIslenenSira);
        await using var oku = BaglamOlustur(dize, tenantBaglami);
        Assert.Single(await oku.SenkronKomutlar.ToListAsync());
    }

    [Fact]
    public async Task KomutAl_AyniAnahtarAyniPayload_ReplayFarkliPayload_Conflict()
    {
        var (dize, tenantBaglami, cihazId, kullaniciId) = await SahneAsync();
        var alim = Alim(dize, tenantBaglami);

        await alim.KomutAlAsync(
            Zarf(cihazId, kullaniciId, tenantBaglami, 1, anahtar: "A-1", payload: "{\"a\":1}"),
            kullaniciId);

        // Ayni anahtar + ayni payload + farkli komutId → ilk karar replay.
        var replay = await alim.KomutAlAsync(
            Zarf(cihazId, kullaniciId, tenantBaglami, 2, anahtar: "A-1", payload: "{\"a\":1}"),
            kullaniciId);
        Assert.True(replay.Replay);
        Assert.Equal("KabulEdildi", replay.Durum);

        // Ayni anahtar + farkli payload → IDEMPOTENCY_CONFLICT.
        var conflict = await alim.KomutAlAsync(
            Zarf(cihazId, kullaniciId, tenantBaglami, 3, anahtar: "A-1", payload: "{\"a\":2}"),
            kullaniciId);
        Assert.Equal("Rejected", conflict.Durum);
        Assert.Equal(SenkronKodlari.IdempotencyConflict, conflict.TerminalKod);

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        Assert.Single(await oku.SenkronKomutlar.ToListAsync());
    }

    [Fact]
    public async Task KomutAl_TenantUyumsuz_Reddedilir()
    {
        var (dize, tenantBaglami, cihazId, kullaniciId) = await SahneAsync();
        var alim = Alim(dize, tenantBaglami);
        var baskaTenant = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var zarf = Zarf(cihazId, kullaniciId, baskaTenant, 1);

        var sonuc = await alim.KomutAlAsync(zarf, kullaniciId);

        Assert.Equal("Rejected", sonuc.Durum);
        Assert.Equal(SenkronKodlari.TenantUyumsuz, sonuc.TerminalKod);
        await using var oku = BaglamOlustur(dize, tenantBaglami);
        Assert.Equal(
            "TENANT_UYUMSUZ",
            Assert.Single(await oku.SenkronKomutlar.ToListAsync()).TerminalKod);
    }

    [Fact]
    public async Task KomutAl_AktorSessionSahibiDegilse_YetkiRet()
    {
        var (dize, tenantBaglami, cihazId, kullaniciId) = await SahneAsync();
        var alim = Alim(dize, tenantBaglami);
        var zarf = Zarf(cihazId, kullaniciId, tenantBaglami, 1);

        var sonuc = await alim.KomutAlAsync(zarf, Guid.CreateVersion7());

        Assert.Equal("Rejected", sonuc.Durum);
        Assert.Equal(SenkronKodlari.Yetki, sonuc.TerminalKod);
    }

    [Fact]
    public async Task KomutAl_BaskaKullanicininKomutIdsi_ReplayDegilYetki()
    {
        var (dize, tenantBaglami, cihazId, kullaniciId) = await SahneAsync();
        var alim = Alim(dize, tenantBaglami);
        var zarf = Zarf(cihazId, kullaniciId, tenantBaglami, 1);
        await alim.KomutAlAsync(zarf, kullaniciId);

        // Magdurun komutId'sini + actor beyanini bilen baska kullanici
        // replay ciktisini elde edemez — dedupe'tan once YETKI ret.
        var saldirgan = Guid.CreateVersion7();
        var sonuc = await alim.KomutAlAsync(zarf, saldirgan);

        Assert.Equal("Rejected", sonuc.Durum);
        Assert.Equal(SenkronKodlari.Yetki, sonuc.TerminalKod);
        Assert.False(sonuc.Replay);

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        Assert.Single(await oku.SenkronKomutlar.ToListAsync());
    }

    [Fact]
    public async Task KomutAl_KayitsizVePasifCihaz_CihazRet()
    {
        var (dize, tenantBaglami, cihazId, kullaniciId) = await SahneAsync(kaydet: false);
        var alim = Alim(dize, tenantBaglami);

        // Kayitli olmayan cihaz reddedilir.
        var kayitsiz = await alim.KomutAlAsync(
            Zarf(cihazId, kullaniciId, tenantBaglami, 1), kullaniciId);
        Assert.Equal("Rejected", kayitsiz.Durum);
        Assert.Equal(SenkronKodlari.Cihaz, kayitsiz.TerminalKod);

        // Kaydedilip pasiflestirilen (revoke) cihaz da reddedilir.
        var yonetici = new SenkronCihazYoneticisi(
            BaglamOlustur(dize, tenantBaglami), new SabitZaman(Simdi));
        await yonetici.CihazKaydetAsync(cihazId);
        var pasifYonetici = new SenkronCihazYoneticisi(
            BaglamOlustur(dize, tenantBaglami), new SabitZaman(Simdi));
        await pasifYonetici.CihazPasiflestirAsync(cihazId);

        var pasif = await alim.KomutAlAsync(
            Zarf(cihazId, kullaniciId, tenantBaglami, 2), kullaniciId);
        Assert.Equal("Rejected", pasif.Durum);
        Assert.Equal(SenkronKodlari.Cihaz, pasif.TerminalKod);
    }

    [Fact]
    public async Task KomutAl_KapaliKumeDisiTipVeRevizyon_Reddedilir()
    {
        var (dize, tenantBaglami, cihazId, kullaniciId) = await SahneAsync();
        var alim = Alim(dize, tenantBaglami);

        var tip = await alim.KomutAlAsync(
            Zarf(cihazId, kullaniciId, tenantBaglami, 1, tip: "ters-satis"), kullaniciId);
        Assert.Equal(SenkronKodlari.KomutTipiBilinmiyor, tip.TerminalKod);

        var revizyon = await alim.KomutAlAsync(
            Zarf(cihazId, kullaniciId, tenantBaglami, 2, revizyon: 9), kullaniciId);
        Assert.Equal(SenkronKodlari.ZarfRevizyon, revizyon.TerminalKod);

        var bozuk = await alim.KomutAlAsync(
            Zarf(cihazId, kullaniciId, tenantBaglami, 3, komutId: Guid.NewGuid()), // v4 — v7 degil
            kullaniciId);
        Assert.Equal(SenkronKodlari.ZarfGecersiz, bozuk.TerminalKod);
    }

    [Fact]
    public async Task KomutAl_SiraBoslugu_EksikListeVeIzYazilir()
    {
        var (dize, tenantBaglami, cihazId, kullaniciId) = await SahneAsync();
        var alim = Alim(dize, tenantBaglami);

        await alim.KomutAlAsync(Zarf(cihazId, kullaniciId, tenantBaglami, 1), kullaniciId);
        var boslukZarf = Zarf(cihazId, kullaniciId, tenantBaglami, 5);
        var sonuc = await alim.KomutAlAsync(boslukZarf, kullaniciId);

        // §5: bosluk komutu reddettirmez; iz + eksik listesi uretilir.
        Assert.Equal("KabulEdildi", sonuc.Durum);
        Assert.Equal(5, sonuc.SonIslenenSira);
        Assert.Equal([2L, 3, 4], sonuc.EksikSiralar);

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        var iz = Assert.Single(await oku.SenkronSiraBosluklari.ToListAsync());
        Assert.Equal(cihazId, iz.CihazId);
        Assert.Equal(2, iz.BeklenenSira);
        Assert.Equal(5, iz.GelenSira);

        // Replay ayni eksik-sira listesini tasir — kayip cevap
        // sonrasi recovery bilgisi korunur.
        var replay = await alim.KomutAlAsync(boslukZarf, kullaniciId);
        Assert.True(replay.Replay);
        Assert.Equal([2L, 3, 4], replay.EksikSiralar);
        Assert.Equal(5, replay.SonIslenenSira);
    }

    [Fact]
    public async Task KomutAl_SiradanKucuk_OutOfOrderSayacGeriAlmaz()
    {
        var (dize, tenantBaglami, cihazId, kullaniciId) = await SahneAsync();
        var alim = Alim(dize, tenantBaglami);

        await alim.KomutAlAsync(Zarf(cihazId, kullaniciId, tenantBaglami, 5), kullaniciId);
        var geciken = await alim.KomutAlAsync(
            Zarf(cihazId, kullaniciId, tenantBaglami, 3), kullaniciId);

        Assert.Equal("KabulEdildi", geciken.Durum);
        Assert.Equal(5, geciken.SonIslenenSira); // sira geri alinmadi
        Assert.Empty(geciken.EksikSiralar);
    }

    [Fact]
    public async Task KomutAl_AyniKomutIdFarkliIcerik_ZarfUyumsuz()
    {
        var (dize, tenantBaglami, cihazId, kullaniciId) = await SahneAsync();
        var alim = Alim(dize, tenantBaglami);
        var komutId = Guid.CreateVersion7();

        await alim.KomutAlAsync(
            Zarf(cihazId, kullaniciId, tenantBaglami, 1, komutId: komutId), kullaniciId);

        // Ayni komutId farkli payload — kimlik baska zarfa bindirilemez.
        var uyumsuz = await alim.KomutAlAsync(
            Zarf(cihazId, kullaniciId, tenantBaglami, 1, komutId: komutId, payload: "{\"a\":9}"),
            kullaniciId);
        Assert.Equal("Rejected", uyumsuz.Durum);
        Assert.Equal(SenkronKodlari.ZarfUyumsuz, uyumsuz.TerminalKod);

        // Ayni komutId farkli cihaz — ayni kural.
        var baskaCihaz = await alim.KomutAlAsync(
            Zarf(Guid.CreateVersion7(), kullaniciId, tenantBaglami, 1, komutId: komutId),
            kullaniciId);
        Assert.Equal(SenkronKodlari.ZarfUyumsuz, baskaCihaz.TerminalKod);

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        Assert.Single(await oku.SenkronKomutlar.ToListAsync());
    }

    [Fact]
    public async Task KomutAl_AyniCihazSiraFarkliKomut_SiraDedupe()
    {
        var (dize, tenantBaglami, cihazId, kullaniciId) = await SahneAsync();
        var alim = Alim(dize, tenantBaglami);

        await alim.KomutAlAsync(Zarf(cihazId, kullaniciId, tenantBaglami, 1), kullaniciId);
        // Farkli anahtar — idempotency dedupe'a degil sira dedupe'a takilsin.
        var dedupeZarf = Zarf(cihazId, kullaniciId, tenantBaglami, 1, anahtar: "key-baska");
        var dedupe = await alim.KomutAlAsync(dedupeZarf, kullaniciId);

        Assert.Equal("Rejected", dedupe.Durum);
        Assert.Equal(SenkronKodlari.SiraDedupe, dedupe.TerminalKod);

        // Kayitli ret — ayni zafin tekrari komutId dedupe ile replay dondurur.
        var tekrar = await alim.KomutAlAsync(dedupeZarf, kullaniciId);
        Assert.True(tekrar.Replay);
        Assert.Equal(SenkronKodlari.SiraDedupe, tekrar.TerminalKod);

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        Assert.Equal(2, await oku.SenkronKomutlar.CountAsync());
    }

    [Fact]
    public async Task KomutAl_EszamanliAyniZarf_TekKayitIkiDeterministikSonuc()
    {
        var (dize, tenantBaglami, cihazId, kullaniciId) = await SahneAsync();
        var zarf = Zarf(cihazId, kullaniciId, tenantBaglami, 1);

        // Eszamanli iki alici: kaybeden unique violation'dan deterministik
        // replay'e doner — istisna disari sizmaz.
        var sonuclar = await Task.WhenAll(
            Alim(dize, tenantBaglami).KomutAlAsync(zarf, kullaniciId),
            Alim(dize, tenantBaglami).KomutAlAsync(zarf, kullaniciId));

        Assert.All(sonuclar, s => Assert.True(
            s.Durum == "KabulEdildi", $"{s.Durum}/{s.TerminalKod}"));
        Assert.Single(sonuclar, s => !s.Replay);
        Assert.Single(sonuclar, s => s.Replay);

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        Assert.Single(await oku.SenkronKomutlar.ToListAsync());
    }

    [Fact]
    public async Task KomutAl_ReddedilenZarf_SayaciVeBosluguOynatmaz()
    {
        var (dize, tenantBaglami, cihazId, kullaniciId) = await SahneAsync();
        var alim = Alim(dize, tenantBaglami);

        await alim.KomutAlAsync(Zarf(cihazId, kullaniciId, tenantBaglami, 1), kullaniciId);

        // YETKI ret'li, yuksek sirali zarf — sayac ve bosluk oynamaz.
        var retSonuc = await alim.KomutAlAsync(
            Zarf(cihazId, Guid.CreateVersion7(), tenantBaglami, 100, anahtar: "key-ret"),
            kullaniciId);
        Assert.Equal("Rejected", retSonuc.Durum);
        Assert.Equal(SenkronKodlari.Yetki, retSonuc.TerminalKod);
        Assert.Equal(1, retSonuc.SonIslenenSira);
        Assert.Empty(retSonuc.EksikSiralar);

        // Bir sonraki mesru sira normal akisla islenir — 1->2, bosluk yok.
        var kabul = await alim.KomutAlAsync(
            Zarf(cihazId, kullaniciId, tenantBaglami, 2, anahtar: "key-2"), kullaniciId);
        Assert.Equal("KabulEdildi", kabul.Durum);
        Assert.Equal(2, kabul.SonIslenenSira);
        Assert.Empty(kabul.EksikSiralar);

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        Assert.Empty(await oku.SenkronSiraBosluklari.ToListAsync());
    }

    [Fact]
    public async Task KomutAl_AyniKomutIdFarkliTenantBeyani_ZarfUyumsuz()
    {
        var (dize, tenantBaglami, cihazId, kullaniciId) = await SahneAsync();
        var alim = Alim(dize, tenantBaglami);
        var zarf = Zarf(cihazId, kullaniciId, tenantBaglami, 1);
        await alim.KomutAlAsync(zarf, kullaniciId);

        // Tenant beyani degisen ayni kimlik replay degil uyumsuzluktur.
        var sonuc = await alim.KomutAlAsync(
            zarf with { TenantBeyani = Guid.CreateVersion7() }, kullaniciId);
        Assert.Equal("Rejected", sonuc.Durum);
        Assert.Equal(SenkronKodlari.ZarfUyumsuz, sonuc.TerminalKod);
    }

    [Fact]
    public async Task KomutAl_NullPayload_ZarfGecersizKayitsiz()
    {
        var (dize, tenantBaglami, cihazId, kullaniciId) = await SahneAsync();
        var alim = Alim(dize, tenantBaglami);

        // Deserialization/runtime sizan null payload istisna degil
        // deterministik ZARF_GECERSIZ uretmeli; CHECK'e takilmadigindan
        // kayit da yazilmaz.
        var sonuc = await alim.KomutAlAsync(
            Zarf(cihazId, kullaniciId, tenantBaglami, 1, payload: null!), kullaniciId);
        Assert.Equal("Rejected", sonuc.Durum);
        Assert.Equal(SenkronKodlari.ZarfGecersiz, sonuc.TerminalKod);

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        Assert.Empty(await oku.SenkronKomutlar.ToListAsync());
    }

    [Fact]
    public async Task KomutAl_EszamanliAyniSiraFarkliKomut_TekKabulDigeriSiraDedupe()
    {
        var (dize, tenantBaglami, cihazId, kullaniciId) = await SahneAsync();

        // Ayni (cihaz, sira) farkli komutId — kilit altinda dedupe:
        // biri kazanir, digeri SIRA_DEDUPE ret alir; istisna sizmaz.
        var sonuclar = await Task.WhenAll(
            Alim(dize, tenantBaglami).KomutAlAsync(
                Zarf(cihazId, kullaniciId, tenantBaglami, 1, anahtar: "key-a"), kullaniciId),
            Alim(dize, tenantBaglami).KomutAlAsync(
                Zarf(cihazId, kullaniciId, tenantBaglami, 1, anahtar: "key-b"), kullaniciId));

        Assert.Single(sonuclar, s => s.Durum == "KabulEdildi");
        Assert.Single(sonuclar, s => s.TerminalKod == SenkronKodlari.SiraDedupe);

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        Assert.Single(
            await oku.SenkronKomutlar
                .Where(k => k.Durum == SenkronKomutDurumu.KabulEdildi).ToListAsync());
    }

    [Fact]
    public async Task KomutAl_KanonikEsitPayload_ConflictDegilReplay()
    {
        var (dize, tenantBaglami, cihazId, kullaniciId) = await SahneAsync();
        var alim = Alim(dize, tenantBaglami);

        await alim.KomutAlAsync(
            Zarf(cihazId, kullaniciId, tenantBaglami, 1, anahtar: "key-k",
                payload: "{\"a\":1,\"b\":2}"),
            kullaniciId);

        // Anahtar sirasi ve bosluk farkli ama ayni payload — §4 ayni
        // payload replay'i; jsonb normalizasyonuyla uyumlu kanonik
        // karsilastirma conflict uretmez.
        var replay = await alim.KomutAlAsync(
            Zarf(cihazId, kullaniciId, tenantBaglami, 2, anahtar: "key-k",
                payload: "{ \"b\":2 , \"a\":1 }"),
            kullaniciId);

        Assert.Equal("KabulEdildi", replay.Durum);
        Assert.True(replay.Replay);

        // Sayi yazimi farkli ama deger ayni (1 = 1.0) — jsonb sayisal
        // esitligiyle uyumlu kanonik hash yine conflict uretmez.
        var sayiReplay = await alim.KomutAlAsync(
            Zarf(cihazId, kullaniciId, tenantBaglami, 3, anahtar: "key-k",
                payload: "{\"b\":2.0,\"a\":1.0}"),
            kullaniciId);
        Assert.Equal("KabulEdildi", sayiReplay.Durum);
        Assert.True(sayiReplay.Replay);
    }

    [Fact]
    public async Task KomutAl_CihazBazliSira_BaskaCihazEtkilemez()
    {
        var (dize, tenantBaglami, cihazId, kullaniciId) = await SahneAsync();
        var alim = Alim(dize, tenantBaglami);
        var baskaCihaz = Guid.CreateVersion7();
        var yonetici = new SenkronCihazYoneticisi(
            BaglamOlustur(dize, tenantBaglami), new SabitZaman(Simdi));
        await yonetici.CihazKaydetAsync(baskaCihaz);

        await alim.KomutAlAsync(Zarf(cihazId, kullaniciId, tenantBaglami, 7), kullaniciId);
        var diger = await alim.KomutAlAsync(
            Zarf(baskaCihaz, kullaniciId, tenantBaglami, 1), kullaniciId);

        Assert.Equal(1, diger.SonIslenenSira); // cihaz bazli bagimsiz sayac
    }

    [Fact]
    public async Task KomutAl_KayitsizKomutTipi_KabulEdildiKaliciKuyrugu()
    {
        // Kutugu takili ama bu tip icin cozumleyici yok: intake
        // komutu KabulEdildi olarak kalici kuyruga yazar (dispatch
        // sonraki akis ticket'larina ait).
        var (dize, tenantBaglami, cihazId, kullaniciId) = await SahneAsync();
        var kutugu = new SenkronKomutCozumKutugu(new Dictionary<string, ISenkronKomutCozumleyici>
        {
            [KomutTipiKumesi.TeslimEt] = new SahteCozumleyici(new KomutCozumSonuc.Islendi()),
        });
        var alim = Alim(dize, tenantBaglami, kutugu);

        var sonuc = await alim.KomutAlAsync(
            Zarf(cihazId, kullaniciId, tenantBaglami, 1, tip: KomutTipiKumesi.SatisTaslakOlustur),
            kullaniciId);

        Assert.Equal("KabulEdildi", sonuc.Durum);
        Assert.Equal(1, sonuc.SonIslenenSira);
    }

    [Fact]
    public async Task KomutAl_CozumleyiciConflict_ConflictedVeSlotTukenir()
    {
        // §4: FIYAT_UYUMSUZ ornegi — cozulemeyen cakisma Conflicted'a
        // gider (Conflict Review kaynağı); sessiz merge yok. Sira
        // slot'u tuketilmistir: ayni (cihaz, sira) farkli komutId
        // SIRA_DEDUPE alir.
        var (dize, tenantBaglami, cihazId, kullaniciId) = await SahneAsync();
        var kutugu = new SenkronKomutCozumKutugu(new Dictionary<string, ISenkronKomutCozumleyici>
        {
            [KomutTipiKumesi.TeslimEt] = new SahteCozumleyici(
                new KomutCozumSonuc.Conflict("FIYAT_UYUMSUZ")),
        });
        var alim = Alim(dize, tenantBaglami, kutugu);

        var sonuc = await alim.KomutAlAsync(
            Zarf(cihazId, kullaniciId, tenantBaglami, 5, tip: KomutTipiKumesi.TeslimEt),
            kullaniciId);

        Assert.Equal("Conflicted", sonuc.Durum);
        Assert.Equal("FIYAT_UYUMSUZ", sonuc.TerminalKod);
        // Slot tuketildi: sayac ilerledi (domain seviyesinde islendi).
        Assert.Equal(5, sonuc.SonIslenenSira);

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        var komut = Assert.Single(await oku.SenkronKomutlar.ToListAsync());
        Assert.Equal(SenkronKomutDurumu.Conflicted, komut.Durum);

        // Ayni (cihaz, sira) farkli komutId → SIRA_DEDUPE.
        var tekrar = await alim.KomutAlAsync(
            Zarf(cihazId, kullaniciId, tenantBaglami, 5,
                anahtar: "farkli-key", tip: KomutTipiKumesi.TeslimEt),
            kullaniciId);
        Assert.Equal("Rejected", tekrar.Durum);
        Assert.Equal(SenkronKodlari.SiraDedupe, tekrar.TerminalKod);
    }

    [Fact]
    public async Task KomutAl_CozumleyiciRet_RejectedKoduTasir()
    {
        var (dize, tenantBaglami, cihazId, kullaniciId) = await SahneAsync();
        var kutugu = new SenkronKomutCozumKutugu(new Dictionary<string, ISenkronKomutCozumleyici>
        {
            [KomutTipiKumesi.SatisTamamla] = new SahteCozumleyici(
                new KomutCozumSonuc.Ret("STOK_YETMEZ")),
        });
        var alim = Alim(dize, tenantBaglami, kutugu);

        var sonuc = await alim.KomutAlAsync(
            Zarf(cihazId, kullaniciId, tenantBaglami, 1, tip: KomutTipiKumesi.SatisTamamla),
            kullaniciId);

        Assert.Equal("Rejected", sonuc.Durum);
        Assert.Equal("STOK_YETMEZ", sonuc.TerminalKod);
        await using var oku = BaglamOlustur(dize, tenantBaglami);
        Assert.Equal(
            SenkronKomutDurumu.Rejected,
            Assert.Single(await oku.SenkronKomutlar.ToListAsync()).Durum);
    }

    [Fact]
    public async Task KomutAl_ConflictedReplay_IlkKarariReplayEder()
    {
        var (dize, tenantBaglami, cihazId, kullaniciId) = await SahneAsync();
        var kutugu = new SenkronKomutCozumKutugu(new Dictionary<string, ISenkronKomutCozumleyici>
        {
            [KomutTipiKumesi.SatisTamamla] = new SahteCozumleyici(
                new KomutCozumSonuc.Conflict("FIYAT_UYUMSUZ")),
        });
        var alim = Alim(dize, tenantBaglami, kutugu);
        var zarf = Zarf(cihazId, kullaniciId, tenantBaglami, 1, tip: KomutTipiKumesi.SatisTamamla);

        var ilk = await alim.KomutAlAsync(zarf, kullaniciId);
        var ikinci = await alim.KomutAlAsync(zarf, kullaniciId);

        Assert.False(ilk.Replay);
        Assert.True(ikinci.Replay);
        Assert.Equal("Conflicted", ikinci.Durum);
        Assert.Equal("FIYAT_UYUMSUZ", ikinci.TerminalKod);
        await using var oku = BaglamOlustur(dize, tenantBaglami);
        Assert.Single(await oku.SenkronKomutlar.ToListAsync());
    }

    [Fact]
    public void CozumKutugu_MatrisDisiTipVeCiftKayit_KurulumHatasi()
    {
        Assert.Throws<ArgumentException>(() => new SenkronKomutCozumKutugu(
            new Dictionary<string, ISenkronKomutCozumleyici>
            {
                ["teslimat-iptal"] = new SahteCozumleyici(new KomutCozumSonuc.Islendi()),
            }));
    }


    private sealed class SahteLisansDenetimi(LisansDenetimSonucu sonuc) : ILisansDenetimiSozlesmesi
    {
        public Task<LisansDenetimSonucu> ErisimKontrolAsync(
            Guid tenantId, Guid cihazId, CancellationToken iptal) => Task.FromResult(sonuc);
    }

    // TBP-174 / SOT-LIC-001 §4: lisans ret'i kalici kayitlanmaz — askidaki
    // lisansin zardi istemci outbox'unda bekler; lisans Aktif'e donunce ayni
    // zarf yeniden gonderilip normal akisa girer (§4 "kuyrukta kalir").
    [Fact]
    public async Task LisansAskidayken_RetKayitlanmazVeAktiflesinceKabulEdilir()
    {
        var (dize, tenantBaglami, cihazId, kullaniciId) = await SahneAsync();
        var zarf = Zarf(cihazId, kullaniciId, tenantBaglami, 1);
        var sonuc = await Alim(dize, tenantBaglami,
                denetim: new SahteLisansDenetimi(LisansDenetimSonucu.Ret("LIC_SUSPENDED")))
            .KomutAlAsync(zarf, kullaniciId);

        Assert.Equal("Rejected", sonuc.Durum);
        Assert.Equal("LIC_SUSPENDED", sonuc.TerminalKod);
        Assert.False(sonuc.Replay);

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        Assert.Empty(await oku.SenkronKomutlar.ToListAsync());

        // Lisans aktiflesti: ayni zarf kuyruktan tekrar geldi — kabul.
        var sonraki = await Alim(dize, tenantBaglami,
                denetim: new SahteLisansDenetimi(LisansDenetimSonucu.TamErisim))
            .KomutAlAsync(zarf, kullaniciId);
        Assert.Equal("KabulEdildi", sonraki.Durum);
        Assert.Single(await oku.SenkronKomutlar.ToListAsync());
    }

    [Fact]
    public async Task LisansLisExpiredVeYok_AyniKayitsizRetKalibi()
    {
        var (dize, tenantBaglami, cihazId, kullaniciId) = await SahneAsync();
        var expired = await Alim(dize, tenantBaglami,
                denetim: new SahteLisansDenetimi(LisansDenetimSonucu.Ret("LIC_EXPIRED")))
            .KomutAlAsync(Zarf(cihazId, kullaniciId, tenantBaglami, 1, anahtar: "e-1"), kullaniciId);
        var yok = await Alim(dize, tenantBaglami,
                denetim: new SahteLisansDenetimi(LisansDenetimSonucu.Ret("LIC_YOK")))
            .KomutAlAsync(Zarf(cihazId, kullaniciId, tenantBaglami, 2, anahtar: "e-2"), kullaniciId);

        Assert.Equal("LIC_EXPIRED", expired.TerminalKod);
        Assert.Equal("LIC_YOK", yok.TerminalKod);
    }

    [Fact]
    public async Task DenetimBagliDegilse_EskiDavranisKorunur()
    {
        var (dize, tenantBaglami, cihazId, kullaniciId) = await SahneAsync();
        var sonuc = await Alim(dize, tenantBaglami)
            .KomutAlAsync(Zarf(cihazId, kullaniciId, tenantBaglami, 1), kullaniciId);

        Assert.Equal("KabulEdildi", sonuc.Durum);
    }

    [Fact]
    public async Task LisansAcik_KomutKabulEdilir()
    {
        var (dize, tenantBaglami, cihazId, kullaniciId) = await SahneAsync();
        var sonuc = await Alim(dize, tenantBaglami,
                denetim: new SahteLisansDenetimi(LisansDenetimSonucu.TamErisim))
            .KomutAlAsync(Zarf(cihazId, kullaniciId, tenantBaglami, 1), kullaniciId);

        Assert.Equal("KabulEdildi", sonuc.Durum);
    }


    [Fact]
    public async Task KodsuzLisansRet_FailClosedGecersizKodu()
    {
        var (dize, tenantBaglami, cihazId, kullaniciId) = await SahneAsync();
        var sonuc = await Alim(dize, tenantBaglami,
                denetim: new SahteLisansDenetimi(new LisansDenetimSonucu(false, null)))
            .KomutAlAsync(Zarf(cihazId, kullaniciId, tenantBaglami, 1), kullaniciId);

        Assert.Equal("Rejected", sonuc.Durum);
        Assert.Equal("LIC_DENETIM_GECERSIZ", sonuc.TerminalKod);

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        Assert.Empty(await oku.SenkronKomutlar.ToListAsync());
    }

    // Replay + aski: once kabul edilmis zarf lisans askidayken tekrar
    // gelirse dedupe replay'i kazanir — kabul karari geri alinmaz.
    [Fact]
    public async Task AskidaykenOncekiKabulunReplayiYineKabulDoner()
    {
        var (dize, tenantBaglami, cihazId, kullaniciId) = await SahneAsync();
        var zarf = Zarf(cihazId, kullaniciId, tenantBaglami, 1);
        await Alim(dize, tenantBaglami).KomutAlAsync(zarf, kullaniciId);

        var replay = await Alim(dize, tenantBaglami,
                denetim: new SahteLisansDenetimi(LisansDenetimSonucu.Ret("LIC_SUSPENDED")))
            .KomutAlAsync(zarf, kullaniciId);
        Assert.True(replay.Replay);
        Assert.Equal("KabulEdildi", replay.Durum);
    }

    private sealed class SahteCozumleyici(KomutCozumSonuc sonuc) : ISenkronKomutCozumleyici
    {
        public Task<KomutCozumSonuc> CozAsync(SenkronZarf zarf, CancellationToken iptal) =>
            Task.FromResult(sonuc);
    }

    private async Task<(string, DogrulanmisTenantBaglami, Guid, Guid)> SahneAsync(bool kaydet = true)
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        await new SqlTenantMigrationUygulayici(TumAdimlar)
            .UygulaAsync(dize, SyncMigrationAdimlari.CozumSurumu);
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var cihazId = Guid.CreateVersion7();
        var kullaniciId = Guid.CreateVersion7();
        if (kaydet)
        {
            await using var baglam = BaglamOlustur(dize, tenantBaglami);
            await new SenkronCihazYoneticisi(baglam, new SabitZaman(Simdi))
                .CihazKaydetAsync(cihazId);
        }
        return (dize, tenantBaglami, cihazId, kullaniciId);
    }

    private static SenkronKomutAlimi Alim(
        string dize,
        DogrulanmisTenantBaglami tenantBaglami,
        ISenkronKomutCozumleyiciKutugu? kutugu = null,
        ILisansDenetimiSozlesmesi? denetim = null) =>
        new(BaglamOlustur(dize, tenantBaglami), new SabitZaman(Simdi), kutugu, denetim);

    private static SenkronZarf Zarf(
        Guid cihazId,
        Guid kullaniciId,
        DogrulanmisTenantBaglami tenantBaglami,
        long sira,
        Guid? komutId = null,
        string? anahtar = null,
        string payload = "{\"miktar\":1}",
        string tip = KomutTipiKumesi.SatisTaslakOlustur,
        int revizyon = 1,
        Guid? oncekiKomutId = null) => new(
        komutId ?? Guid.CreateVersion7(),
        anahtar ?? $"key-{cihazId:N}-{sira}",
        tenantBaglami.TenantId,
        kullaniciId,
        cihazId,
        sira,
        tip,
        payload,
        revizyon,
        Simdi,
        oncekiKomutId);

    private static SyncTenantVeritabaniBaglami BaglamOlustur(
        string baglantiDizesi, DogrulanmisTenantBaglami tenantBaglami) =>
        new(new DbContextOptionsBuilder<SyncTenantVeritabaniBaglami>()
            .UseNpgsql(baglantiDizesi)
            .Options,
            tenantBaglami);

    private static async Task<bool> TabloVarMiAsync(string dize, string tablo) =>
        "1" == await TekDegerSorAsync(
            dize,
            "SELECT 1 FROM information_schema.tables " +
            $"WHERE table_schema = '{SqlTenantMigrationUygulayici.SemaAdi}' AND table_name = '{tablo}'");

    private static async Task<int> KayitSayisiAsync(string dize, string tablo) =>
        int.Parse(
            await TekDegerSorAsync(dize, $"SELECT count(*) FROM {tablo}"),
            System.Globalization.CultureInfo.InvariantCulture);

    private static async Task<string> TekDegerSorAsync(string dize, string sql)
    {
        await using var baglanti = new NpgsqlConnection(dize);
        await baglanti.OpenAsync();
        await using var komut = new NpgsqlCommand(sql, baglanti);
        return Convert.ToString(await komut.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;
    }

    // Deterministik kabul_zamani: §5 kurali server saatidir.
    private sealed class SabitZaman(DateTimeOffset an) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => an;
    }
}
