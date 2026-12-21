using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using TupBayiProje.Moduller.Billing.Domain;
using TupBayiProje.Moduller.Billing.Sozlesmeler;

namespace TupBayiProje.Moduller.Billing.Altyapi;

// TBP-169 / sozlesme §5: webhook inbox — providerOlayId dedup + append-only
// kayit + tek transaction'da state uygulamasi. Akis (SenkronKomutAlimi
// kalibi):
//   1. Adapter (IOdemeSaglayicisi) imzayi dogrular — ImzaGecersiz/YukGecersiz
//      artefaktsiz Ret doner (INV-PAY-001; ret cagiran tarafindan audit'lenir).
//   2. saglayici_olay_id dedup: kayit varsa ayni icerik Tekrar (idempotent
//      replay), farkli icerik PAY_OLAY_UYUMSUZ ret'i — artefakt uretilmez.
//   3. Niyet yalniz DB'de dogrulanan bag ile eslenir: beyan niyet yoksa veya
//      saglayici deneme eslemesiyle celisiyorsa guvenli bag yoktur — olay
//      niyetsiz SirasiBelirsiz saklanir (fk ihlaliyle kayit imkansiz olurdu).
//   4. Sira (§5.3): olay, niyetin son Islendi olayindan eski veya ayni
//      zamandaysa karantina — state'i geri alamaz, sessiz uygulanmaz.
//   5. Bilinmiyor sonuc (§5.5) ve state-uygulanamaz gecis (or. terminal
//      niyet) karantinaya gider — append-only kayit gorunur kalir.
//   6. Uygulanabilir olay tek tx'te: artefakt Bekliyor -> gecis (Islendi
//      isareti) + niyet state + deneme sonuclandirma atomiktir.
// Eszamanlik: ikinci tx ux_odeme_saglayici_olayi_olay_id ihlali alir; tx
// geri alinip commit olmus kayit okunarak deterministik Tekrar/uyumsuz
// dondurulur (§5.4 atomik claim).
public sealed class OdemeSaglayiciOlayAlimi(
    BillingMasterVeritabaniBaglami baglam,
    IOdemeSaglayicisi saglayici,
    TimeProvider zaman) : IOdemeSaglayiciOlayAlimi
{
    public async Task<OdemeOlayAlimSonucu> OlayAlAsync(
        ReadOnlyMemory<byte> hamGovde,
        IReadOnlyDictionary<string, string> basliklar,
        CancellationToken iptal = default)
    {
        var zarf = new SaglayiciOlayZarfi(hamGovde, basliklar);
        var sonuc = await saglayici.WebhookDogrulaAsync(zarf, iptal).ConfigureAwait(false);
        return sonuc switch
        {
            SaglayiciOlayDogrulamaSonucu.ImzaGecersiz i =>
                new OdemeOlayAlimSonucu(OdemeOlayAlimDurumu.Ret, i.Kod),
            SaglayiciOlayDogrulamaSonucu.YukGecersiz =>
                new OdemeOlayAlimSonucu(OdemeOlayAlimDurumu.Ret, "PAY_YUK_GECERSIZ"),
            SaglayiciOlayDogrulamaSonucu.Dogrulanmis or SaglayiciOlayDogrulamaSonucu.Karantina =>
                await AlimlaAsync(sonuc, iptal).ConfigureAwait(false),
            _ => throw new InvalidOperationException(
                $"PAY_OLAY_GECERSIZ: tanimlanmamis dogrulama sonucu {sonuc.GetType().Name}."),
        };
    }

    private async Task<OdemeOlayAlimSonucu> AlimlaAsync(
        SaglayiciOlayDogrulamaSonucu sonuc, CancellationToken iptal)
    {
        // Ayni niyete paralel iki olay gelirse kaybeden tx xmin concurrency
        // kontrolune takilir; karar taze state ile tekrar verilir (bounded).
        for (var deneme = 1; ; deneme++)
        {
            try
            {
                return await BirinciGecisAsync(sonuc, iptal).ConfigureAwait(false);
            }
            catch (Exception hata) when (UniqueIhlaliMi(hata))
            {
                // Eszamanli claim kaybettirici: kazanan tx commit etti;
                // deterministik sonucu kayitli karardan uret.
                return await IkinciGecisAsync(sonuc, iptal).ConfigureAwait(false);
            }
            catch (Exception hata) when (ConcurrenciaIhlaliMi(hata) && deneme < MAX_DENEME)
            {
                await EstadoTemizleAsync(iptal).ConfigureAwait(false);
            }
        }
    }

    private const int MAX_DENEME = 3;

    private async Task<OdemeOlayAlimSonucu> BirinciGecisAsync(
        SaglayiciOlayDogrulamaSonucu sonuc, CancellationToken iptal)
    {
        var simdi = zaman.GetUtcNow();
        var veri = SonucVerisi(sonuc);
        await using var islem = await baglam.Database
            .BeginTransactionAsync(iptal)
            .ConfigureAwait(false);

        // §5.2 dedup: ayni providerOlayId islenmis sonucu replay eder;
        // farkli icerik ayni kimlige bindirilemez (dedupe-binding).
        var mevcut = await baglam.OdemeSaglayiciOlaylari
            .SingleOrDefaultAsync(o => o.SaglayiciOlayId == veri.SaglayiciOlayId, iptal)
            .ConfigureAwait(false);
        if (mevcut is not null)
        {
            // Dedup-binding yalniz payload icerigine bakar: ayni olay id farkli
            // beyanla tekrar gelirse uyumsuzluktur; DB cozumunun zamana bagli
            // degismesi birebir replay'i bozamaz.
            var tekrar = AyniOlayMi(mevcut, veri)
                ? new OdemeOlayAlimSonucu(OdemeOlayAlimDurumu.Tekrar, olayId: mevcut.Id)
                : new OdemeOlayAlimSonucu(OdemeOlayAlimDurumu.Ret, "PAY_OLAY_UYUMSUZ");
            await islem.CommitAsync(iptal).ConfigureAwait(false);
            return tekrar;
        }

        var dogrulanmisNiyetId = await NiyetCozAsync(veri, iptal).ConfigureAwait(false);

        var artefakt = sonuc is SaglayiciOlayDogrulamaSonucu.Karantina || dogrulanmisNiyetId is null
            ? OdemeSaglayiciOlayi.SonuctanKarantinayaAl(sonuc, simdi, dogrulanmisNiyetId)
                ?? throw new InvalidOperationException("PAY_TUTARSIZ_KARANTINA")
            : await UygulaVeyaKarantinalaAsync(sonuc, veri, dogrulanmisNiyetId.Value, simdi, iptal)
                .ConfigureAwait(false);

        baglam.OdemeSaglayiciOlaylari.Add(artefakt);
        await baglam.SaveChangesAsync(iptal).ConfigureAwait(false);
        await islem.CommitAsync(iptal).ConfigureAwait(false);

        return new OdemeOlayAlimSonucu(
            artefakt.IslemeDurumu == OdemeOlayIslemeDurumu.Islendi
                ? OdemeOlayAlimDurumu.Islendi
                : OdemeOlayAlimDurumu.Karantina,
            olayId: artefakt.Id);
    }

    // Unique-violation kaybettiricisi: commit olmus kaydi olay id uzerinden
    // okuyup deterministik sonuc uretir.
    private async Task<OdemeOlayAlimSonucu> IkinciGecisAsync(
        SaglayiciOlayDogrulamaSonucu sonuc, CancellationToken iptal)
    {
        await EstadoTemizleAsync(iptal).ConfigureAwait(false);

        var veri = SonucVerisi(sonuc);
        var mevcut = await baglam.OdemeSaglayiciOlaylari
            .AsNoTracking()
            .SingleOrDefaultAsync(o => o.SaglayiciOlayId == veri.SaglayiciOlayId, iptal)
            .ConfigureAwait(false);
        if (mevcut is null)
        {
            // Unique ihlaline ragmen kayit yok — invariant bozuk; sessizce
            // gecilemez, fail-closed disari firlatilir.
            throw new InvalidOperationException("PAY_TUTARSIZ_DEDUPE");
        }

        return AyniOlayMi(mevcut, veri)
            ? new OdemeOlayAlimSonucu(OdemeOlayAlimDurumu.Tekrar, olayId: mevcut.Id)
            : new OdemeOlayAlimSonucu(OdemeOlayAlimDurumu.Ret, "PAY_OLAY_UYUMSUZ");
    }

    private async Task EstadoTemizleAsync(CancellationToken iptal)
    {
        if (baglam.Database.CurrentTransaction is not null)
        {
            await baglam.Database.RollbackTransactionAsync(iptal).ConfigureAwait(false);
        }
        baglam.ChangeTracker.Clear();
    }

    // Artefaktin baglayabilecegi niyet yalniz DB'de dogrulanan degerdir:
    // beyan niyet tabloda yoksa (yetim) veya deneme eslemesiyle
    // celisiyorsa guvenli bag yoktur — beyan FK olarak baglanmaz; yalniz
    // dedup-binding'in degismez parcasi olarak niyet_beyani kolonunda saklanir.
    private async Task<Guid?> NiyetCozAsync(DogrulanmisSaglayiciOlayVerisi veri, CancellationToken iptal)
    {
        Guid? cozulen = null;
        if (veri.SaglayiciDenemeId is not null)
        {
            // saglayici_deneme_id indeksi unique degil: referans verilmisse
            // tam olarak bir denemeye cozulmelidir. Sifir veya birden fazla
            // eslesme kanitin belirsiz oldugu anlamina gelir — bu durumda
            // niyet beyani da guvenilmezdir ve bag yok sayilir (olay niyetsiz
            // karantinaya duser).
            var niyetler = await baglam.OdemeDenemeleri
                .Where(d => d.SaglayiciDenemeId == veri.SaglayiciDenemeId)
                .OrderBy(d => d.Id)
                .Select(d => (Guid?)d.OdemeNiyetiId)
                .Take(2)
                .ToListAsync(iptal)
                .ConfigureAwait(false);
            if (niyetler.Count != 1)
            {
                return null;
            }

            cozulen = niyetler[0];
        }

        if (veri.OdemeNiyetiId is not { } beyan)
        {
            return cozulen;
        }

        var beyanVar = await baglam.OdemeNiyetleri
            .AnyAsync(n => n.Id == beyan, iptal)
            .ConfigureAwait(false);
        return beyanVar && (cozulen is null || cozulen == beyan) ? beyan : null;
    }

    // Dogrulanmis olayi niyete uygulamayi dener; sira belirsizligi,
    // Bilinmiyor sonuc veya gecis uyumsuzlugu karantina artefakti dondurur —
    // state'e sessiz uygulanmaz (§5.3/§5.5).
    private async Task<OdemeSaglayiciOlayi> UygulaVeyaKarantinalaAsync(
        SaglayiciOlayDogrulamaSonucu sonuc,
        DogrulanmisSaglayiciOlayVerisi veri,
        Guid niyetId,
        DateTimeOffset simdi,
        CancellationToken iptal)
    {
        var sonIslenen = await baglam.OdemeSaglayiciOlaylari
            .Where(o => o.OdemeNiyetiId == niyetId && o.IslemeDurumu == OdemeOlayIslemeDurumu.Islendi)
            .Select(o => (DateTimeOffset?)o.SaglayiciOlayZamani)
            .MaxAsync(iptal)
            .ConfigureAwait(false);
        if (sonIslenen is not null && veri.SaglayiciOlayZamani <= sonIslenen
            || veri.Sonuc == OdemeOlaySonucu.Bilinmiyor)
        {
            return OdemeSaglayiciOlayi.SonuctanKarantinayaAl(sonuc, simdi, niyetId)
                ?? throw new InvalidOperationException("PAY_TUTARSIZ_KARANTINA");
        }

        var niyet = await baglam.OdemeNiyetleri
            .SingleAsync(n => n.Id == niyetId, iptal)
            .ConfigureAwait(false);

        // Deneme bir kez sonuclanir: kapanmis denemeye ait ikinci sonuc
        // bildirimi (ayni sonucla bile) yeni state gecisi uretemez — karantina.
        // Iade'nin mesru yolu "Basari" ile kapanmis eslesen denemedir (PAY-T06);
        // referanssiz iadede kanit niyetin Basari-kapanmis denemesidir.
        OdemeDenemesi? deneme = null;
        var sonucKodu = veri.Sonuc.ToString();
        if (veri.SaglayiciDenemeId is not null)
        {
            var denemeler = await baglam.OdemeDenemeleri
                .Where(d => d.SaglayiciDenemeId == veri.SaglayiciDenemeId)
                .OrderBy(d => d.Id)
                .Take(2)
                .ToListAsync(iptal)
                .ConfigureAwait(false);
            deneme = denemeler.Count == 1 ? denemeler[0] : null;
        }

        var iadeKanitsiz = veri.Sonuc == OdemeOlaySonucu.Iade
            && (deneme is { SonuclandiMi: true } kapali
                    ? kapali.SonucKodu != OdemeOlaySonucu.Basari.ToString()
                    : deneme is not null
                        || !await baglam.OdemeDenemeleri
                            .AnyAsync(
                                d => d.OdemeNiyetiId == niyetId
                                    && d.SonucKodu == OdemeOlaySonucu.Basari.ToString(),
                                iptal)
                            .ConfigureAwait(false));
        var kapaliDenemeyeIkinciSonuc = veri.Sonuc != OdemeOlaySonucu.Iade
            && deneme is { SonuclandiMi: true };
        if (iadeKanitsiz || kapaliDenemeyeIkinciSonuc)
        {
            return OdemeSaglayiciOlayi.SonuctanKarantinayaAl(sonuc, simdi, niyetId)
                ?? throw new InvalidOperationException("PAY_TUTARSIZ_KARANTINA");
        }

        var bekliyor = OdemeSaglayiciOlayi.DogrulanmisSonuctanUret(sonuc, simdi, niyetId)
            ?? throw new InvalidOperationException("PAY_TUTARSIZ_ARTEFAKT");
        try
        {
            switch (veri.Sonuc)
            {
                case OdemeOlaySonucu.Basari:
                    niyet.BasariliYap(bekliyor, simdi);
                    break;
                case OdemeOlaySonucu.Basarisizlik:
                    niyet.BasarisizYap(bekliyor, simdi);
                    break;
                case OdemeOlaySonucu.Iade:
                    niyet.IadeEt(bekliyor, simdi);
                    break;
                default:
                    throw new InvalidOperationException(
                        $"PAY_OLAY_GECERSIZ: tanimlanmamis olay sonucu {veri.Sonuc}.");
            }

            // Deneme kaydi ayni transaction'da tek kez kapanir — niyet
            // gecisiyle atomiktir.
            if (deneme is { SonuclandiMi: false })
            {
                deneme.Sonuclandir(sonucKodu, simdi);
            }

            return bekliyor;
        }
        catch (InvalidOperationException hata) when (hata.Message.StartsWith("PAY_", StringComparison.Ordinal))
        {
            // State'e uygulanamaz gecis (or. niyet terminal, dedup'tan
            // kacan ikinci sonuc) — sessiz no-op yerine gorunur karantina.
            return OdemeSaglayiciOlayi.SonuctanKarantinayaAl(sonuc, simdi, niyetId)
                ?? throw new InvalidOperationException("PAY_TUTARSIZ_KARANTINA");
        }
    }

    private static DogrulanmisSaglayiciOlayVerisi SonucVerisi(SaglayiciOlayDogrulamaSonucu sonuc) =>
        sonuc switch
        {
            SaglayiciOlayDogrulamaSonucu.Dogrulanmis d => d.Veri,
            SaglayiciOlayDogrulamaSonucu.Karantina k => k.Veri,
            _ => throw new InvalidOperationException(
                $"PAY_OLAY_GECERSIZ: verisi olmayan dogrulama sonucu {sonuc.GetType().Name}."),
        };

    // Dedup-binding: replay yalnizca olay icerigi birebir ayniysa dondurulur.
    // Kiyasin tamami artefakta yazilan payload alanlarina dayanir (niyet
    // beyani dahil); o anki DB cozumu degisken oldugu icin karar icine
    // giremez.
    private static bool AyniOlayMi(OdemeSaglayiciOlayi mevcut, DogrulanmisSaglayiciOlayVerisi veri) =>
        string.Equals(mevcut.OlayTipi, veri.OlayTipi, StringComparison.Ordinal)
        && mevcut.SaglayiciOlayZamani == veri.SaglayiciOlayZamani.ToUniversalTime()
        && mevcut.Sonuc == veri.Sonuc
        && string.Equals(mevcut.SaglayiciDenemeId, veri.SaglayiciDenemeId, StringComparison.Ordinal)
        && mevcut.NiyetBeyani == veri.OdemeNiyetiId;

    // EF SaveChanges unique ihlalini DbUpdateException'a sarar.
    private static bool UniqueIhlaliMi(Exception hata) =>
        hata is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation }
        || (hata is DbUpdateException
            && hata.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation });

    // xmin optimistic-concurrency kaybettiricisi (EF DbUpdateConcurrencyException)
    // ve serializable-isolation hatasi (40001): karar taze state ile tekrarlanir.
    private static bool ConcurrenciaIhlaliMi(Exception hata) =>
        hata is DbUpdateConcurrencyException
        || hata is PostgresException { SqlState: PostgresErrorCodes.SerializationFailure };
}
