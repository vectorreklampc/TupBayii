using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using TupBayiProje.Moduller.Licensing.Sozlesmeler;
using TupBayiProje.Moduller.Sync.Domain;
using TupBayiProje.Moduller.Sync.Sozlesmeler;

namespace TupBayiProje.Moduller.Sync.Altyapi;

// TBP-158 / SOT-SYN-001 / ADR-008 / sozlesme §4-§5: server tarafi
// sira ve idempotency dogrulamasi. Tek tx'te: komutId dedupe (zarf
// binding'li replay) -> idempotencyKey dedupe -> kapali alan/tip/
// revizyon dogrulamasi -> tenant/actor/cihaz yeniden dogrulamasi ->
// sira dedupe -> (tenant, cihaz) sira ilerletme + bosluk izi. Her
// karar senkron_komut'a tek defa yazilir (append-only) — tekrar ayni
// sonucu replay eder.
//
// IDEMPOTENCY_CONFLICT ve ZARF_GECERSIZ ret'leri kalici kaydedilmez:
// ilki UNIQUE(idempotency_key)'i kirar, ikincisi CHECK'lere takilir;
// ikisi de deterministiktir — tekrar cagrisi ayni ret'i hesaplar.
//
// Eszamanlik: ayni anahtar/komutId'ye kosan ikinci tx unique
// violation alir; tx geri alinip commit olmus kayit yeniden okunur
// ve deterministik replay/conflict dondurulur — istisna disari
// sizmaz. Sira sayaci FOR UPDATE ile kilitlenir.
public sealed class SenkronKomutAlimi(
    SyncTenantVeritabaniBaglami baglam,
    TimeProvider zaman,
    ISenkronKomutCozumleyiciKutugu? cozumKutugu = null,
    ILisansDenetimiSozlesmesi? lisansDenetimi = null) : ISenkronKomutSozlesmesi
{
    public const int EksikSiraListUstSiniri = 256;

    public async Task<SenkronKomutSonuc> KomutAlAsync(
        SenkronZarf zarf,
        Guid dogrulanmisKullaniciId,
        CancellationToken iptal = default)
    {
        ArgumentNullException.ThrowIfNull(zarf);
        try
        {
            return await BirinciGecisAsync(zarf, dogrulanmisKullaniciId, iptal)
                .ConfigureAwait(false);
        }
        catch (Exception hata) when (UniqueIhlaliMi(hata))
        {
            // Eszamanli claim kaybettirici: kazanan tx commit etti;
            // deterministik sonucu kayitli karardan uret.
            return await IkinciGecisAsync(zarf, dogrulanmisKullaniciId, iptal)
                .ConfigureAwait(false);
        }
    }

    private async Task<SenkronKomutSonuc> BirinciGecisAsync(
        SenkronZarf zarf, Guid dogrulanmisKullaniciId, CancellationToken iptal)
    {
        var simdi = zaman.GetUtcNow();
        await using var islem = await baglam.Database
            .BeginTransactionAsync(iptal)
            .ConfigureAwait(false);

        // INV-OFF-003: actor beyani session sahibiyle eslesmeli — bu
        // kontrol dedupe'tan ONCE yapilir; baska kullanici magdurun
        // komutId/anahtar bilgisiyle replay ciktisi elde edemez.
        // Ret kaydedilmez: zafin komutId'si mevcut bir kayitla
        // cakisabilir; deterministik olarak yeniden hesaplanir.
        if (zarf.ActorKullaniciId != dogrulanmisKullaniciId)
        {
            var sonIslenenY = await SonIslenenSiraAsync(zarf.CihazId, iptal)
                .ConfigureAwait(false);
            await islem.CommitAsync(iptal).ConfigureAwait(false);
            return Ret(SenkronKodlari.Yetki, sonIslenenY);
        }

        // §4 satir 1: komutId dedupe — zarf alanlari kayitla birebir
        // eslesiyorsa replay; farkli icerik ZARF_UYUMSUZ ret'tir
        // (komutId'i baska zarfla tekrar gondermek replay degildir).
        var mevcut = await baglam.SenkronKomutlar
            .SingleOrDefaultAsync(k => k.KomutId == zarf.KomutId, iptal)
            .ConfigureAwait(false);
        if (mevcut is not null)
        {
            var sonIslenen0 = await SonIslenenSiraAsync(zarf.CihazId, iptal)
                .ConfigureAwait(false);
            var replaySonuc = await ReplayVeyaUyumsuzAsync(mevcut, zarf, sonIslenen0, iptal)
                .ConfigureAwait(false);
            await islem.CommitAsync(iptal).ConfigureAwait(false);
            return replaySonuc;
        }

        // §4 satir 2-3: idempotencyKey dedupe — ayni payload replay,
        // farkli payload conflict (kaydedilmez, yukaridaki not).
        var ayniAnahtar = await baglam.SenkronKomutlar
            .SingleOrDefaultAsync(k => k.IdempotencyKey == zarf.IdempotencyKey, iptal)
            .ConfigureAwait(false);
        if (ayniAnahtar is not null)
        {
            var sonIslenen1 = await SonIslenenSiraAsync(zarf.CihazId, iptal)
                .ConfigureAwait(false);
            var sonuc1 = AyniPayloadMu(ayniAnahtar, zarf)
                ? await ReplaySonucAsync(ayniAnahtar, sonIslenen1, iptal).ConfigureAwait(false)
                : Ret(SenkronKodlari.IdempotencyConflict, sonIslenen1);
            await islem.CommitAsync(iptal).ConfigureAwait(false);
            return sonuc1;
        }

        // SOT-LIC-001 §4 (TBP-174): enforcement karari tek noktada
        // (Licensing) uretilir; dedupe'dan sonra, kayitdan once ve
        // senkron-cihaz kontrolunden once gelir — LIC_*/DEV_REVOKED spec
        // kodlari maskelenmez. Ret kalici kayitlanmaz: askidaki
        // lisansin zardi outbox'ta bekleyip lisans Aktif'e donunce
        // yeniden gonderilip normal akisa girer (§4 "kuyrukta kalir");
        // terminal retler de deterministik yeniden hesaplanir.
        if (lisansDenetimi is not null)
        {
            var denetim = await lisansDenetimi
                .ErisimKontrolAsync(baglam.TenantBaglami.TenantId, zarf.CihazId, iptal)
                .ConfigureAwait(false);
            if (!denetim.Acik)
            {
                // Fail-closed: kodsuz ret sozlesme ihlalidir; kabul yoluna sokulamaz.
                var sonIslenenL = await SonIslenenSiraAsync(zarf.CihazId, iptal).ConfigureAwait(false);
                await islem.CommitAsync(iptal).ConfigureAwait(false);
                return Ret(denetim.RetKodu ?? "LIC_DENETIM_GECERSIZ", sonIslenenL);
            }
        }

        // §4: kapali alan + tenant/actor/cihaz yeniden dogrulamasi.
        var ret = await DogrulaAsync(zarf, dogrulanmisKullaniciId, iptal).ConfigureAwait(false);
        if (ret == SenkronKodlari.ZarfGecersiz)
        {
            // Format-bozuk zarf senkron_komut CHECK'lerine (v7 komutId,
            // sira>0) takilir — kaydedilmez; sonuc deterministiktir.
            var sonIslenenG = await SonIslenenSiraAsync(zarf.CihazId, iptal)
                .ConfigureAwait(false);
            await islem.CommitAsync(iptal).ConfigureAwait(false);
            return Ret(ret, sonIslenenG);
        }

        // §5: sayac yalniz islenen (kabul) komutlarla ilerler — ret
        // edilen zarf sonIslenen'i oynatamaz ve bosluk izi birakamaz;
        // aksi halde yuksek sirali red watermark'i sisirir.
        long yeniSon;
        var eksik = Array.Empty<long>();
        var durum = SenkronKomutDurumu.KabulEdildi;
        if (ret is null)
        {
            // INSERT-gor FOR UPDATE kalibi eszamanli cihaz turlarini
            // seriler; sayac geri alinmaz. Sira dedupe kilit ALTINDA
            // yapilir — ayni (cihaz, sira) farkli komutId yarisi
            // kuyruga girer ve ikincisi kaybeden olarak gorur.
            // Tuketilmemis ama sayactan kucuk sira (gec gelen) §5
            // uyarinca bagimsiz dogrulanir, reddedilmez.
            var sonIslenen = await SiraKilitleVeOkuAsync(zarf.CihazId, simdi, iptal)
                .ConfigureAwait(false);
            var siraKullanilmis = await baglam.SenkronKomutlar
                .AnyAsync(k => k.CihazId == zarf.CihazId
                    && k.CihazSirasi == zarf.CihazSirasi
                    && (k.Durum == SenkronKomutDurumu.KabulEdildi
                        || k.Durum == SenkronKomutDurumu.Conflicted),
                    iptal)
                .ConfigureAwait(false);
            if (siraKullanilmis)
            {
                ret = SenkronKodlari.SiraDedupe;
                yeniSon = sonIslenen;
                durum = SenkronKomutDurumu.Rejected;
            }
            else
            {
                var beklenen = sonIslenen + 1;
                if (zarf.CihazSirasi > beklenen)
                {
                    // Sayac gordugu maksimuma ilerlediginden [beklenen,
                    // gelen-1] araliginda kayitli sira bulunamaz.
                    var adet = (int)Math.Min(
                        zarf.CihazSirasi - beklenen, (long)EksikSiraListUstSiniri);
                    eksik = Enumerable.Range(0, adet)
                        .Select(i => beklenen + i)
                        .ToArray();
                    baglam.SenkronSiraBosluklari.Add(new SenkronSiraBoslugu(
                        Guid.CreateVersion7(),
                        zarf.CihazId,
                        zarf.KomutId,
                        beklenen,
                        zarf.CihazSirasi,
                        simdi));
                }
                yeniSon = Math.Max(sonIslenen, zarf.CihazSirasi);
                await SiraGuncelleAsync(zarf.CihazId, yeniSon, simdi, iptal)
                    .ConfigureAwait(false);

                // TBP-160 / §4: kayitli cozumleyici varsa domain karari
                // intake'te verilir. Sira slot'u tuketilmis durumdadir —
                // Ret/Conflict de slot'u tikar; cozumleyici sessiz merge
                // yapamaz (sonuc kumesi kapali, KomutCozumSonuc).
                var cozumleyici = cozumKutugu?.Bul(zarf.KomutTipi);
                if (cozumleyici is not null)
                {
                    var cozum = await cozumleyici.CozAsync(zarf, iptal)
                        .ConfigureAwait(false)
                        ?? throw new InvalidOperationException("SENKRON_COZUM_BILINMIYOR");
                    switch (cozum)
                    {
                        case KomutCozumSonuc.Islendi:
                            break;
                        case KomutCozumSonuc.Ret r:
                            ret = r.Kod;
                            durum = SenkronKomutDurumu.Rejected;
                            break;
                        case KomutCozumSonuc.Conflict c:
                            ret = c.Kod;
                            durum = SenkronKomutDurumu.Conflicted;
                            break;
                    }
                }
            }
        }
        else
        {
            yeniSon = await SonIslenenSiraAsync(zarf.CihazId, iptal).ConfigureAwait(false);
            durum = SenkronKomutDurumu.Rejected;
        }


        baglam.SenkronKomutlar.Add(new SenkronKomut(
            zarf.KomutId,
            zarf.IdempotencyKey,
            zarf.PayloadJson,
            PayloadHash(zarf),
            zarf.ActorKullaniciId,
            zarf.CihazId,
            zarf.CihazSirasi,
            zarf.KomutTipi,
            zarf.ZarfRevizyonu,
            durum,
            ret,
            simdi,
            zarf.OncekiKomutId));

        await baglam.SaveChangesAsync(iptal).ConfigureAwait(false);
        await islem.CommitAsync(iptal).ConfigureAwait(false);

        return new SenkronKomutSonuc(
            DurumAdi(durum),
            Replay: false,
            TerminalKod: ret,
            SonIslenenSira: yeniSon,
            EksikSiralar: eksik);
    }

    // Unique-violation kaybettiricisi: tx geri alinir; commit olmus
    // kayit komutId veya idempotencyKey uzerinden okunup deterministik
    // sonuc uretilir.
    private async Task<SenkronKomutSonuc> IkinciGecisAsync(
        SenkronZarf zarf, Guid dogrulanmisKullaniciId, CancellationToken iptal)
    {
        // Onceki tx'in tracked-but-failed entity'si sorguyu etkilemesin
        // diye yeni baglam guvenli degil — ayni baglam uzerinde fresh
        // sorgu DB'ye gider; Added entity tatmin etmez.
        var mevcut = await baglam.SenkronKomutlar
            .AsNoTracking()
            .SingleOrDefaultAsync(k => k.KomutId == zarf.KomutId, iptal)
            .ConfigureAwait(false);
        // Birinci gecisin await-using dispose'u unwind sirasinda tx'i
        // geri alir; buraya gelindiginde tx kalmamis olmali — fail-
        // closed olarak acik rollback + stale Added entity temizligi.
        if (baglam.Database.CurrentTransaction is not null)
        {
            await baglam.Database.RollbackTransactionAsync(iptal).ConfigureAwait(false);
        }
        baglam.ChangeTracker.Clear();

        var sonIslenen = await SonIslenenSiraAsync(zarf.CihazId, iptal)
            .ConfigureAwait(false);
        if (mevcut is not null)
        {
            return await ReplayVeyaUyumsuzAsync(mevcut, zarf, sonIslenen, iptal)
                .ConfigureAwait(false);
        }

        var ayniAnahtar = await baglam.SenkronKomutlar
            .AsNoTracking()
            .SingleOrDefaultAsync(k => k.IdempotencyKey == zarf.IdempotencyKey, iptal)
            .ConfigureAwait(false);
        if (ayniAnahtar is not null)
        {
            return AyniPayloadMu(ayniAnahtar, zarf)
                ? await ReplaySonucAsync(ayniAnahtar, sonIslenen, iptal).ConfigureAwait(false)
                : Ret(SenkronKodlari.IdempotencyConflict, sonIslenen);
        }

        // uq_senkom_cihaz_sira kaybettiricisi: ayni (cihaz, sira)
        // tuketilmis baska komuta aitse deterministik SIRA_DEDUPE —
        // Conflicted slot da tuketilmistir (§4 terminal; §5 tek tuketim).
        var siraSahibi = await baglam.SenkronKomutlar
            .AsNoTracking()
            .AnyAsync(k => k.CihazId == zarf.CihazId
                && k.CihazSirasi == zarf.CihazSirasi
                && (k.Durum == SenkronKomutDurumu.KabulEdildi
                    || k.Durum == SenkronKomutDurumu.Conflicted),
                iptal)
            .ConfigureAwait(false);
        if (siraSahibi)
        {
            return Ret(SenkronKodlari.SiraDedupe, sonIslenen);
        }

        // Unique ihlaline ragmen kayit yok — invariant bozuk; sessizce
        // gecilemez, fail-closed disari firlatilir.
        throw new InvalidOperationException("SENKRON_TUTARSIZ_DEDUPE");
    }

    private async Task<string?> DogrulaAsync(
        SenkronZarf zarf, Guid dogrulanmisKullaniciId, CancellationToken iptal)
    {
        // §2 kapali alan kumesi — format bozuksa diger kontroller anlamsiz.
        if (!UuidV7Mi(zarf.KomutId)
            || (zarf.OncekiKomutId is Guid onceki && !UuidV7Mi(onceki))
            || zarf.CihazSirasi <= 0
            || string.IsNullOrWhiteSpace(zarf.IdempotencyKey)
            || zarf.IdempotencyKey.Length > 128 // uq kolonu varchar(128) — 22001 degil deterministik ret
            || !JsonNesnesiMi(zarf.PayloadJson))
        {
            return SenkronKodlari.ZarfGecersiz;
        }
        if (zarf.TenantBeyani != baglam.TenantBaglami.TenantId)
        {
            return SenkronKodlari.TenantUyumsuz;
        }
        // INV-OFF-003: actor beyani istek-zamani session sahibiyle
        // birebir eslesmeli — offline beyana guvenilmez.
        if (zarf.ActorKullaniciId != dogrulanmisKullaniciId)
        {
            return SenkronKodlari.Yetki;
        }
        if (!KomutTipiKumesi.AcikMi(zarf.KomutTipi))
        {
            return SenkronKodlari.KomutTipiBilinmiyor;
        }
        if (zarf.ZarfRevizyonu != 1)
        {
            return SenkronKodlari.ZarfRevizyon;
        }
        var cihazKayitli = await baglam.SenkronCihazlar
            .AnyAsync(c => c.CihazId == zarf.CihazId && c.Aktif, iptal)
            .ConfigureAwait(false);
        if (!cihazKayitli)
        {
            return SenkronKodlari.Cihaz;
        }

        return null;
    }

    // §4 dedupe-binding: replay yalnizca zarf alanlari birebir ayniysa
    // dondurulur; farkli icerik ayni kimlige bindirilemez.
    private async Task<SenkronKomutSonuc> ReplayVeyaUyumsuzAsync(
        SenkronKomut mevcut, SenkronZarf zarf, long sonIslenen, CancellationToken iptal)
    {
        // payload_json jsonb'dir — PostgreSQL metni normalize eder;
        // binding kalici payload_hash (giris zamani ham payload'dan)
        // uzerinden yapilir. tenantBeyani kayda yazilmaz; baglam
        // tenant'iyla karsilastirilir.
        var ayni =
            zarf.TenantBeyani == baglam.TenantBaglami.TenantId
            && string.Equals(mevcut.IdempotencyKey, zarf.IdempotencyKey, StringComparison.Ordinal)
            && AyniPayloadMu(mevcut, zarf)
            && mevcut.ActorKullaniciId == zarf.ActorKullaniciId
            && mevcut.CihazId == zarf.CihazId
            && mevcut.CihazSirasi == zarf.CihazSirasi
            && string.Equals(mevcut.KomutTipi, zarf.KomutTipi, StringComparison.Ordinal)
            && mevcut.ZarfRevizyonu == zarf.ZarfRevizyonu
            && mevcut.OncekiKomutId == zarf.OncekiKomutId;
        return ayni
            ? await ReplaySonucAsync(mevcut, sonIslenen, iptal).ConfigureAwait(false)
            : Ret(SenkronKodlari.ZarfUyumsuz, sonIslenen);
    }

    // §5 gap-recovery: replay ilk kabulle ayni eksik-sira listesini
    // tasimak zorunda; kayit senkron_sira_boslugu'ndan yeniden uretilir.
    private async Task<SenkronKomutSonuc> ReplaySonucAsync(
        SenkronKomut komut, long sonIslenen, CancellationToken iptal)
    {
        var bosluk = await baglam.SenkronSiraBosluklari
            .SingleOrDefaultAsync(b => b.KomutId == komut.KomutId, iptal)
            .ConfigureAwait(false);
        var eksik = bosluk is null
            ? Array.Empty<long>()
            : Enumerable.Range(0, (int)Math.Min(
                    bosluk.GelenSira - bosluk.BeklenenSira, (long)EksikSiraListUstSiniri))
                .Select(i => bosluk.BeklenenSira + i)
                .ToArray();
        return new SenkronKomutSonuc(
            DurumAdi(komut.Durum),
            Replay: true,
            TerminalKod: komut.TerminalKod,
            SonIslenenSira: sonIslenen,
            EksikSiralar: eksik);
    }

    private static SenkronKomutSonuc Ret(string kod, long sonIslenenSira) => new(
        DurumAdi(SenkronKomutDurumu.Rejected),
        Replay: false,
        TerminalKod: kod,
        SonIslenenSira: sonIslenenSira,
        EksikSiralar: []);

    // Geri alinmis tx'in ardindan EF baglantiyi kapatabilir; her ham
    // SQL cagrisi acik baglanti uzerinde kosar.
    private async Task<System.Data.Common.DbConnection> BaglantiAcAsync(
        CancellationToken iptal)
    {
        var baglanti = baglam.Database.GetDbConnection();
        if (baglanti.State != ConnectionState.Open)
        {
            await baglanti.OpenAsync(iptal).ConfigureAwait(false);
        }
        return baglanti;
    }

    // Ham SQL komutlari EF tx'ine acikca enlist edilir (Npgsql
    // ambient enlist olsa da davranis sozlesmeye bagli birakilmaz).
    private System.Data.Common.DbTransaction? EfIslem() =>
        baglam.Database.CurrentTransaction?.GetDbTransaction();

    // ON CONFLICT DO NOTHING + SELECT FOR UPDATE: satir yoksa kurulur,
    // varsa kilitlenip okunur — eszamanli ikinci tx kuyrukta bekler.
    private async Task<long> SiraKilitleVeOkuAsync(
        Guid cihazId, DateTimeOffset simdi, CancellationToken iptal)
    {
        var baglanti = await BaglantiAcAsync(iptal).ConfigureAwait(false);
        await using (var komut = baglanti.CreateCommand())
        {
            komut.Transaction = EfIslem();
            komut.CommandText =
                "INSERT INTO tup.senkron_cihaz_durum " +
                "(cihaz_id, son_islenen_sira, guncelleme_zamani) " +
                "VALUES ($1, 0, $2) ON CONFLICT (cihaz_id) DO NOTHING";
            var p1 = komut.CreateParameter();
            p1.Value = cihazId;
            var p2 = komut.CreateParameter();
            p2.Value = simdi;
            komut.Parameters.Add(p1);
            komut.Parameters.Add(p2);
            await komut.ExecuteNonQueryAsync(iptal).ConfigureAwait(false);
        }
        await using var oku = baglanti.CreateCommand();
        oku.Transaction = EfIslem();
        oku.CommandText =
            "SELECT son_islenen_sira FROM tup.senkron_cihaz_durum " +
            "WHERE cihaz_id = $1 FOR UPDATE";
        var pa = oku.CreateParameter();
        pa.Value = cihazId;
        oku.Parameters.Add(pa);
        var son = await oku.ExecuteScalarAsync(iptal).ConfigureAwait(false);
        return Convert.ToInt64(son, System.Globalization.CultureInfo.InvariantCulture);
    }

    private async Task<long> SonIslenenSiraAsync(Guid cihazId, CancellationToken iptal)
    {
        var baglanti = await BaglantiAcAsync(iptal).ConfigureAwait(false);
        await using var oku = baglanti.CreateCommand();
        oku.Transaction = EfIslem();
        oku.CommandText =
            "SELECT son_islenen_sira FROM tup.senkron_cihaz_durum " +
            "WHERE cihaz_id = $1";
        var p = oku.CreateParameter();
        p.Value = cihazId;
        oku.Parameters.Add(p);
        var son = await oku.ExecuteScalarAsync(iptal).ConfigureAwait(false);
        return son is null or DBNull
            ? 0
            : Convert.ToInt64(son, System.Globalization.CultureInfo.InvariantCulture);
    }

    private async Task SiraGuncelleAsync(
        Guid cihazId, long yeniSon, DateTimeOffset simdi, CancellationToken iptal)
    {
        var baglanti = await BaglantiAcAsync(iptal).ConfigureAwait(false);
        await using var komut = baglanti.CreateCommand();
        komut.Transaction = EfIslem();
        komut.CommandText =
            "UPDATE tup.senkron_cihaz_durum " +
            "SET son_islenen_sira = $2, guncelleme_zamani = $3 WHERE cihaz_id = $1";
        var p1 = komut.CreateParameter();
        p1.Value = cihazId;
        var p2 = komut.CreateParameter();
        p2.Value = yeniSon;
        var p3 = komut.CreateParameter();
        p3.Value = simdi;
        komut.Parameters.Add(p1);
        komut.Parameters.Add(p2);
        komut.Parameters.Add(p3);
        await komut.ExecuteNonQueryAsync(iptal).ConfigureAwait(false);
    }

    // Hash giris zamani payload'in kanonik biciminden uretilir —
    // jsonb normalizasyonuyla ayni semantikte (anahtar sirasiz,
    // bosluksuz) birebir icerik karsilastirmasi.
    private static bool AyniPayloadMu(SenkronKomut komut, SenkronZarf zarf) =>
        string.Equals(komut.PayloadHash, PayloadHash(zarf), StringComparison.Ordinal);

    private static string PayloadHash(SenkronZarf zarf)
    {
        if (zarf.PayloadJson is null)
        {
            return string.Empty;
        }
        try
        {
            using var doc = JsonDocument.Parse(zarf.PayloadJson);
            var kanonik = KanonikJson(doc.RootElement);
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(kanonik)));
        }
        catch (JsonException)
        {
            return Convert.ToHexString(
                SHA256.HashData(Encoding.UTF8.GetBytes(zarf.PayloadJson)));
        }
    }

    // §4 "ayni payload" semantik esitlik demektir: anahtar sirasi
    // alfabetik, girinti/bosluk yok — jsonb'nin esitlik anlamiyla
    // uyumludur. Skalarlar ham metin olarak korunur.
    private static string KanonikJson(JsonElement eleman) => eleman.ValueKind switch
    {
        JsonValueKind.Object => "{" + string.Join(
            ",",
            eleman.EnumerateObject()
                .OrderBy(p => p.Name, StringComparer.Ordinal)
                .Select(p => JsonSerializer.Serialize(p.Name) + ":" + KanonikJson(p.Value))) + "}",
        JsonValueKind.Array => "[" + string.Join(
            ",", eleman.EnumerateArray().Select(KanonikJson)) + "]",
        // jsonb sayi esitligi sayisaldir (1 = 1.0 = 1e0 = 1e1000 ile
        // esdegerleri) — yazim degil deger kanoniklestrilir; metinsel
        // mantis/ust normalize keyfi duyarliliklidir.
        JsonValueKind.Number => KanonikSayiMetin(eleman.GetRawText()),
        _ => eleman.GetRawText(),
    };

    // EF SaveChanges unique ihlalini DbUpdateException'a sarar; ham
    // Npgsql yolu dogrudan PostgresException firlatir.
    private static bool UniqueIhlaliMi(Exception hata) =>
        hata is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation }
        || (hata is DbUpdateException
            && hata.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation,
            });

    private static string DurumAdi(SenkronKomutDurumu durum) => durum.ToString();

    private static bool UuidV7Mi(Guid id) => id.Version == 7;

    // JSON sayi gramerini [-]mantis e ust bicimine indirger —
    // keyfi duyarlilik (1e1000, 10e999 gibi esdegerler ayni forma
    // duser); sifir ve sondaki sifirlar mantis uzerinden normalize
    // edilir.
    private static string KanonikSayiMetin(string ham)
    {
        var kesim = ham.IndexOfAny(['e', 'E']);
        var mantis = kesim < 0 ? ham : ham[..kesim];
        var ust = kesim < 0
            ? 0L
            : long.Parse(ham[(kesim + 1)..], System.Globalization.CultureInfo.InvariantCulture);

        var negatif = mantis.StartsWith('-');
        if (negatif || mantis.StartsWith('+'))
        {
            mantis = mantis[1..];
        }
        var nokta = mantis.IndexOf('.');
        if (nokta >= 0)
        {
            ust -= mantis.Length - nokta - 1;
            mantis = mantis[..nokta] + mantis[(nokta + 1)..];
        }
        var rakamlar = mantis.TrimStart('0');
        if (rakamlar.Length == 0)
        {
            return "0";
        }
        // "12300" -> "123", ust +2 — esdeger yazimlar tek forma duser.
        var kirpilmis = rakamlar.TrimEnd('0');
        ust += rakamlar.Length - kirpilmis.Length;
        return (negatif ? "-" : string.Empty) + kirpilmis + "e" + ust.ToString(
            System.Globalization.CultureInfo.InvariantCulture);
    }

    private static bool JsonNesnesiMi(string? payloadJson)
    {
        if (string.IsNullOrWhiteSpace(payloadJson))
        {
            return false;
        }
        try
        {
            using var doc = JsonDocument.Parse(payloadJson);
            return doc.RootElement.ValueKind == JsonValueKind.Object;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
