using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TupBayiProje.Moduller.Accounting.Domain;
using TupBayiProje.Moduller.Accounting.Sozlesmeler;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Accounting.Altyapi;

// TBP-143 / SOT-ACC-002 (sozlesme §2.2): IKasaHareketSozlesmesi
// uyarlayicisi. Baglam cagiranin baglantisi uzerine kurulur ve verilen
// transaction'a enlist edilir (owner-call; TeslimatTahsilat kalibi).
// Idempotency once tx icinde tekil okuma, sonra unique claim'le
// zorlanir; kasa/vardiya durumu FOR UPDATE okunarak dogrulanir.
public sealed class KasaHareketSozlesmeUyarlayici(DogrulanmisTenantBaglami tenantBaglami)
    : IKasaHareketSozlesmesi
{
    private readonly DogrulanmisTenantBaglami tenantBaglami =
        tenantBaglami ?? throw new ArgumentNullException(nameof(tenantBaglami));

    public Task<Guid> SatisTahsilatYazAsync(
        DbConnection baglanti, DbTransaction islem, Guid isletmeId, Guid kasaId,
        Guid? vardiyaId, decimal tutar, string odemeTuru, string? belgeNo,
        string idempotencyAnahtari,
        DateTimeOffset kayitZamani, CancellationToken iptal = default) =>
        HareketYazIciAsync(
            baglanti, islem, isletmeId, kasaId, vardiyaId, KasaHareketYonu.Giris, tutar,
            KasaHareketTuru.SatisTahsilat, odemeTuru, belgeNo, null, idempotencyAnahtari,
            kayitZamani, iptal);

    public Task<Guid> MusteriTahsilatYazAsync(
        DbConnection baglanti, DbTransaction islem, Guid isletmeId, Guid kasaId,
        Guid vardiyaId, decimal tutar, string odemeTuru, string? belgeNo,
        string idempotencyAnahtari,
        DateTimeOffset kayitZamani, CancellationToken iptal = default) =>
        HareketYazIciAsync(
            baglanti, islem, isletmeId, kasaId, vardiyaId, KasaHareketYonu.Giris, tutar,
            KasaHareketTuru.MusteriTahsilat, odemeTuru, belgeNo, null, idempotencyAnahtari,
            kayitZamani, iptal);

    public Task<Guid> GiderOdemeYazAsync(
        DbConnection baglanti, DbTransaction islem, Guid isletmeId, Guid kasaId,
        Guid vardiyaId, decimal tutar, string? belgeNo, string? aciklama,
        string idempotencyAnahtari, DateTimeOffset kayitZamani, CancellationToken iptal = default) =>
        HareketYazIciAsync(
            baglanti, islem, isletmeId, kasaId, vardiyaId, KasaHareketYonu.Cikis, tutar,
            KasaHareketTuru.GiderOdemesi, null, belgeNo, aciklama, idempotencyAnahtari,
            kayitZamani, iptal);

    public Task<Guid> ManuelHareketYazAsync(
        DbConnection baglanti, DbTransaction islem, Guid isletmeId, Guid kasaId,
        Guid vardiyaId, bool girisMi, decimal tutar, string aciklama,
        string idempotencyAnahtari, DateTimeOffset kayitZamani, CancellationToken iptal = default) =>
        HareketYazIciAsync(
            baglanti, islem, isletmeId, kasaId, vardiyaId,
            girisMi ? KasaHareketYonu.Giris : KasaHareketYonu.Cikis, tutar,
            girisMi ? KasaHareketTuru.KasayaGiris : KasaHareketTuru.KasadanCikis,
            null, null, aciklama, idempotencyAnahtari, kayitZamani, iptal);

    public Task<Guid> SayimFarkiYazAsync(
        DbConnection baglanti, DbTransaction islem, Guid isletmeId, Guid kasaId,
        Guid? vardiyaId, bool girisMi, decimal tutar, string idempotencyAnahtari,
        DateTimeOffset kayitZamani, CancellationToken iptal = default) =>
        HareketYazIciAsync(
            baglanti, islem, isletmeId, kasaId, vardiyaId,
            girisMi ? KasaHareketYonu.Giris : KasaHareketYonu.Cikis, tutar,
            KasaHareketTuru.SayimFarki, null, null, null, idempotencyAnahtari, kayitZamani, iptal);

    public async Task<Guid> TersKayitYazAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid orijinalHareketId,
        string idempotencyAnahtari,
        DateTimeOffset kayitZamani,
        CancellationToken iptal = default)
    {
        BaglantiDogrula(baglanti, islem);
        await using var baglam = BaglamOlustur(baglanti);
        await baglam.Database.UseTransactionAsync(islem, iptal);

        var mevcut = await baglam.KasaHareketler
            .SingleOrDefaultAsync(
                h => h.IsletmeId == isletmeId && h.IdempotencyAnahtari == idempotencyAnahtari,
                iptal);
        if (mevcut is not null)
        {
            if (mevcut.TersKayitId != orijinalHareketId ||
                mevcut.IsGunu != KasaHareket.IsGunuTuret(kayitZamani))
            {
                throw new InvalidOperationException(
                    "IDEMPOTENCY_CONFLICT: ayni anahtar farkli ters kayitla tekrar geldi.");
            }

            return mevcut.Id;
        }

        // Orijinal FOR UPDATE — ikinci ters ayni tx'te siralanir.
        await KilitAlAsync(baglanti, islem,
            "SELECT id FROM tup.kasa_hareket WHERE isletme_id = @i AND id = @k FOR UPDATE",
            isletmeId, orijinalHareketId, iptal);

        var orijinal = await baglam.KasaHareketler
            .SingleOrDefaultAsync(
                h => h.IsletmeId == isletmeId && h.Id == orijinalHareketId, iptal);
        if (orijinal is null)
        {
            throw new InvalidOperationException(
                $"KASA_HAREKET_YOK: terslenecek kayit bulunamadi ({orijinalHareketId}).");
        }

        if (orijinal.TersKayitMi)
        {
            throw new InvalidOperationException(
                "TERS_KAYIT: ters kayit tekrar terslenemez — tersin tersi yeni islem kaydidir.");
        }

        // Turetilmis turler terslenemez: AcilisDevir vardiya acilis kaydinin
        // parcasidir (tersi vardiya.acilis_devir ile tutarsiz kalir);
        // SayimFarki'nin tersi TersKayit olur ve beklenen tutara girer —
        // cift sayim uretir.
        if (orijinal.Turu is KasaHareketTuru.AcilisDevir or KasaHareketTuru.SayimFarki)
        {
            throw new InvalidOperationException(
                $"TERS_KAYIT: {orijinal.Turu} turu terslenemez.");
        }

        // Ters satir orijinalin vardiyasina yazilir — vardiya kapanisiyla
        // yarismamasi icin FOR UPDATE (Kapali'da VARDIYA_DURUM; kapanis
        // beklenen snapshot'i bu satiri da icerir).
        if (orijinal.VardiyaId is { } orijinalVardiyaId)
        {
            await VardiyaDogrulaAsync(baglanti, islem, isletmeId, orijinal.KasaId, orijinalVardiyaId, iptal);
        }

        // Kilit altinda ikinci kontrol: eszamanli ters yarismacisi kazanani
        // bekler ve mevcut tersi replay eder (ux_kasahareket_ters_tek
        // ihlalinden once serilestirilir).
        var sahiplenen = await baglam.KasaHareketler
            .SingleOrDefaultAsync(
                h => h.IsletmeId == isletmeId && h.TersKayitId == orijinalHareketId, iptal);
        if (sahiplenen is not null)
        {
            return sahiplenen.Id;
        }

        var ters = KasaHareket.TersKayitOlustur(
            orijinal, idempotencyAnahtari, KasaHareket.IsGunuTuret(kayitZamani), kayitZamani);
        baglam.KasaHareketler.Add(ters);

        try
        {
            // Savepoint: unique ihlali tx'i abort eder; geri alinmadan
            // recovery sorgusu 25P02 uretir.
            await islem.SaveAsync("kasa_ters_yaz", iptal);
            await baglam.SaveChangesAsync(iptal);
        }
        catch (DbUpdateException hata) when (UniqueIhlaliMi(hata))
        {
            await islem.RollbackAsync("kasa_ters_yaz", CancellationToken.None);
            baglam.ChangeTracker.Clear();
            var kazanan = await baglam.KasaHareketler
                .SingleOrDefaultAsync(
                    h => h.IsletmeId == isletmeId && h.TersKayitId == orijinalHareketId,
                    CancellationToken.None);
            return kazanan?.Id ?? throw new InvalidOperationException(
                "IDEMPOTENCY_CONFLICT: ayni anahtar farkli ters kayitla tekrar geldi.");
        }

        return ters.Id;
    }

    // Sozlesme §2.5 (TBP-146): satis koprusunun kasa baglam cozumu.
    // Kasa FOR UPDATE kilitlenir; durum Aktif ve sube_id cagiranin
    // subesiyle birebir uyumlu olmali — aksi halde KASA_UYGUNSUZ.
    // Acik vardiya varsa onu da FOR UPDATE kilitler ve kimligini
    // doner; yazim adiminin VardiyaDogrula'si kilidi zaten tutuldugu
    // icin kapanis yarisi serilestirilir.
    public async Task<Guid?> KasaBaglamCozAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid kasaId,
        Guid subeId,
        CancellationToken iptal = default)
    {
        BaglantiDogrula(baglanti, islem);

        await using var komut = new NpgsqlCommand(
            "SELECT durum, sube_id FROM tup.kasa " +
            "WHERE isletme_id = @i AND id = @k FOR UPDATE",
            (NpgsqlConnection)baglanti, (NpgsqlTransaction)islem);
        komut.Parameters.AddWithValue("@i", isletmeId);
        komut.Parameters.AddWithValue("@k", kasaId);
        await using var okuyucu = await komut.ExecuteReaderAsync(iptal);
        if (!await okuyucu.ReadAsync(iptal))
        {
            throw new InvalidOperationException($"KASA_YOK: kasa bulunamadi ({kasaId}).");
        }

        var durum = okuyucu.GetString(0);
        var kasaSubeId = okuyucu.GetGuid(1);
        await okuyucu.DisposeAsync();

        if (durum != KasaDurumu.Aktif.ToString() || kasaSubeId != subeId)
        {
            throw new InvalidOperationException(
                $"KASA_UYGUNSUZ: kasa bu islem icin uygun degil " +
                $"(currentState={durum}, kasaSube={kasaSubeId}, istenenSube={subeId}).");
        }

        await using var vardiyaKomut = new NpgsqlCommand(
            "SELECT id FROM tup.vardiya " +
            "WHERE isletme_id = @i AND kasa_id = @k AND durum = 'Acik' FOR UPDATE",
            (NpgsqlConnection)baglanti, (NpgsqlTransaction)islem);
        vardiyaKomut.Parameters.AddWithValue("@i", isletmeId);
        vardiyaKomut.Parameters.AddWithValue("@k", kasaId);
        return (Guid?)await vardiyaKomut.ExecuteScalarAsync(iptal);
    }

    // TBP-146: satis iptal/ters akisi orijinali hareket kimligi yerine
    // turetilmis anahtar kalibiyle bulur ('kasa-satis:{satisId}:{sira}').
    // Orijinal kayitsizsa null doner — etkisi hic yazilmamis kayda ters
    // uretmez.
    public async Task<Guid?> TersKayitAnahtarlaYazAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        string orijinalAnahtar,
        string idempotencyAnahtari,
        DateTimeOffset kayitZamani,
        CancellationToken iptal = default)
    {
        BaglantiDogrula(baglanti, islem);

        await using var komut = new NpgsqlCommand(
            "SELECT id FROM tup.kasa_hareket " +
            "WHERE isletme_id = @i AND idempotency_key = @a",
            (NpgsqlConnection)baglanti, (NpgsqlTransaction)islem);
        komut.Parameters.AddWithValue("@i", isletmeId);
        komut.Parameters.AddWithValue("@a", orijinalAnahtar);
        var orijinalId = (Guid?)await komut.ExecuteScalarAsync(iptal);
        if (orijinalId is null)
        {
            return null;
        }

        return await TersKayitYazAsync(
            baglanti, islem, isletmeId, orijinalId.Value, idempotencyAnahtari,
            kayitZamani, iptal);
    }

    // Sozlesme §3 (TBP-148): kapali-donem duzeltmesi. Ters satir acik
    // gune ve kasanin o an acik vardiyasina (yoksa vardiyasiz) baglanir;
    // orijinalin kapali vardiyasina dokunmaz. Kilit sirasi: orijinal →
    // kasa → acik vardiya — kasa kilidini tutan hicbir yol mevcut
    // kasa_hareket satir kilidi beklemediginden deadlock riski yok.
    public async Task<Guid> DuzeltmeKaydiYazAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid orijinalHareketId,
        string duzeltmeBelgeNo,
        string aciklama,
        string idempotencyAnahtari,
        DateTimeOffset kayitZamani,
        CancellationToken iptal = default)
    {
        BaglantiDogrula(baglanti, islem);
        if (string.IsNullOrWhiteSpace(duzeltmeBelgeNo))
        {
            throw new ArgumentException(
                "DUZELTME_BELGE: duzeltme belge numarasi bos olamaz.", nameof(duzeltmeBelgeNo));
        }

        await using var baglam = BaglamOlustur(baglanti);
        await baglam.Database.UseTransactionAsync(islem, iptal);

        var mevcut = await baglam.KasaHareketler
            .SingleOrDefaultAsync(
                h => h.IsletmeId == isletmeId && h.IdempotencyAnahtari == idempotencyAnahtari,
                iptal);
        if (mevcut is not null)
        {
            if (mevcut.TersKayitId != orijinalHareketId ||
                mevcut.BelgeNo != duzeltmeBelgeNo ||
                mevcut.Aciklama != aciklama ||
                mevcut.IsGunu != KasaHareket.IsGunuTuret(kayitZamani))
            {
                throw new InvalidOperationException(
                    "IDEMPOTENCY_CONFLICT: ayni anahtar farkli duzeltme icerigiyle tekrar geldi.");
            }

            return mevcut.Id;
        }

        // Orijinal FOR UPDATE — ikinci ters ayni tx'te siralanir.
        await KilitAlAsync(baglanti, islem,
            "SELECT id FROM tup.kasa_hareket WHERE isletme_id = @i AND id = @k FOR UPDATE",
            isletmeId, orijinalHareketId, iptal);

        var orijinal = await baglam.KasaHareketler
            .SingleOrDefaultAsync(
                h => h.IsletmeId == isletmeId && h.Id == orijinalHareketId, iptal);
        if (orijinal is null)
        {
            throw new InvalidOperationException(
                $"KASA_HAREKET_YOK: terslenecek kayit bulunamadi ({orijinalHareketId}).");
        }

        if (orijinal.TersKayitMi)
        {
            throw new InvalidOperationException(
                "TERS_KAYIT: ters kayit tekrar terslenemez — tersin tersi yeni islem kaydidir.");
        }

        if (orijinal.Turu is KasaHareketTuru.AcilisDevir or KasaHareketTuru.SayimFarki)
        {
            throw new InvalidOperationException(
                $"TERS_KAYIT: {orijinal.Turu} turu terslenemez.");
        }

        await KasaDogrulaAsync(baglanti, islem, isletmeId, orijinal.KasaId, iptal);

        // Duzeltmenin vardiya baglami: kasanin o an acik vardiyasi;
        // orijinalin (kapali olabilen) vardiyasi degil — §3.
        await using var vardiyaKomut = new NpgsqlCommand(
            "SELECT id FROM tup.vardiya " +
            "WHERE isletme_id = @i AND kasa_id = @k AND durum = 'Acik' FOR UPDATE",
            (NpgsqlConnection)baglanti, (NpgsqlTransaction)islem);
        vardiyaKomut.Parameters.AddWithValue("@i", isletmeId);
        vardiyaKomut.Parameters.AddWithValue("@k", orijinal.KasaId);
        var duzeltmeVardiyaId = (Guid?)await vardiyaKomut.ExecuteScalarAsync(iptal);

        // Kilit altinda tek-ters kontrolu (ux_kasahareket_ters_tek oncesi
        // serilestirme) — TersKayitYazAsync ile ayni kural. Mevcut ters
        // bu cagrinin icerigiyle birebir uyusuyorsa dedup dondurulur;
        // farkli belge/aciklama/gun tasiyan ikinci duzeltme talebi
        // yazilmadigi halde basarili gorunemez — kararli conflict.
        var sahiplenen = await baglam.KasaHareketler
            .SingleOrDefaultAsync(
                h => h.IsletmeId == isletmeId && h.TersKayitId == orijinalHareketId, iptal);
        if (sahiplenen is not null)
        {
            if (!DuzeltmeUyumluMu(sahiplenen, duzeltmeBelgeNo, aciklama, kayitZamani))
            {
                throw new InvalidOperationException(
                    "IDEMPOTENCY_CONFLICT: ikinci duzeltme talebi mevcut duzeltmeyle uyumsuz.");
            }

            return sahiplenen.Id;
        }

        var ters = KasaHareket.DuzeltmeKaydiOlustur(
            orijinal, duzeltmeVardiyaId, duzeltmeBelgeNo, aciklama,
            idempotencyAnahtari, KasaHareket.IsGunuTuret(kayitZamani), kayitZamani);
        baglam.KasaHareketler.Add(ters);

        try
        {
            await islem.SaveAsync("kasa_duzeltme_yaz", iptal);
            await baglam.SaveChangesAsync(iptal);
        }
        catch (DbUpdateException hata) when (UniqueIhlaliMi(hata))
        {
            await islem.RollbackAsync("kasa_duzeltme_yaz", CancellationToken.None);
            baglam.ChangeTracker.Clear();
            var kazanan = await baglam.KasaHareketler
                .SingleOrDefaultAsync(
                    h => h.IsletmeId == isletmeId && h.TersKayitId == orijinalHareketId,
                    CancellationToken.None);
            if (kazanan is null ||
                !DuzeltmeUyumluMu(kazanan, duzeltmeBelgeNo, aciklama, kayitZamani))
            {
                throw new InvalidOperationException(
                    "IDEMPOTENCY_CONFLICT: ikinci duzeltme talebi mevcut duzeltmeyle uyumsuz.");
            }

            return kazanan.Id;
        }

        return ters.Id;
    }

    // Duzeltme replay/dedup uyumu: cagiri icerigi (belge, aciklama, gun)
    // mevcut ters kayitla birebir uyusuyorsa ayni mantiksal duzeltme;
    // degilse yeni talep yazilmamis sayilip conflict doner.
    private static bool DuzeltmeUyumluMu(
        KasaHareket mevcut, string duzeltmeBelgeNo, string aciklama,
        DateTimeOffset kayitZamani) =>
        mevcut.BelgeNo == duzeltmeBelgeNo &&
        mevcut.Aciklama == aciklama &&
        mevcut.IsGunu == KasaHareket.IsGunuTuret(kayitZamani);

    public async Task<IReadOnlyList<KasaHareketSatiri>> HareketListeleAsync(
        DbConnection baglanti,
        DbTransaction? islem,
        Guid isletmeId,
        Guid kasaId,
        DateOnly isGunu,
        CancellationToken iptal = default)
    {
        ArgumentNullException.ThrowIfNull(baglanti);
        await using var baglam = BaglamOlustur(baglanti);
        if (islem is not null)
        {
            await baglam.Database.UseTransactionAsync(islem, iptal);
        }

        return await baglam.KasaHareketler
            .AsNoTracking()
            .Where(h => h.IsletmeId == isletmeId && h.KasaId == kasaId && h.IsGunu == isGunu)
            .OrderBy(h => h.KayitZamani)
            .ThenBy(h => h.Id)
            .Select(h => new KasaHareketSatiri(
                h.Id, h.KasaId, h.VardiyaId, h.Yon.ToString(), h.Tutar, h.Turu.ToString(),
                h.OdemeTuru, h.BelgeNo, h.Aciklama, h.IdempotencyAnahtari, h.TersKayitId,
                h.IsGunu, h.KayitZamani))
            .ToListAsync(iptal);
    }

    private async Task<Guid> HareketYazIciAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid kasaId,
        Guid? vardiyaId,
        KasaHareketYonu yon,
        decimal tutar,
        KasaHareketTuru turu,
        string? odemeTuru,
        string? belgeNo,
        string? aciklama,
        string idempotencyAnahtari,
        DateTimeOffset kayitZamani,
        CancellationToken iptal)
    {
        BaglantiDogrula(baglanti, islem);
        await using var baglam = BaglamOlustur(baglanti);
        await baglam.Database.UseTransactionAsync(islem, iptal);

        var mevcut = await baglam.KasaHareketler
            .SingleOrDefaultAsync(
                h => h.IsletmeId == isletmeId && h.IdempotencyAnahtari == idempotencyAnahtari,
                iptal);
        if (mevcut is not null)
        {
            if (HareketIcerikFarkliMi(
                mevcut, kasaId, vardiyaId, yon, tutar, turu, odemeTuru, belgeNo, aciklama,
                kayitZamani))
            {
                throw new InvalidOperationException(
                    "IDEMPOTENCY_CONFLICT: ayni anahtar farkli kasa hareketiyle tekrar geldi.");
            }

            return mevcut.Id;
        }

        await KasaDogrulaAsync(baglanti, islem, isletmeId, kasaId, iptal);
        if (vardiyaId is not null)
        {
            await VardiyaDogrulaAsync(baglanti, islem, isletmeId, kasaId, vardiyaId.Value, iptal);
        }
        else if (turu != KasaHareketTuru.SatisTahsilat)
        {
            // Sozlesme §2.1: vardiyasiz yazim istisnasi yalniz SatisTahsilat —
            // diger turler acik vardiya zorunludur.
            throw new InvalidOperationException(
                $"VARDIYA_YOK: {turu} hareketi acik vardiya olmadan yazilamaz.");
        }

        // SayimFarki rezerv turu — kendi fabrikasi uzerinden uretilir.
        var hareket = turu == KasaHareketTuru.SayimFarki
            ? KasaHareket.SayimFarkiOlustur(
                isletmeId, kasaId, vardiyaId, yon, tutar, idempotencyAnahtari,
                KasaHareket.IsGunuTuret(kayitZamani), kayitZamani)
            : KasaHareket.Olustur(
                isletmeId, kasaId, vardiyaId, yon, tutar, turu, odemeTuru, belgeNo, aciklama,
                idempotencyAnahtari, KasaHareket.IsGunuTuret(kayitZamani), kayitZamani);
        baglam.KasaHareketler.Add(hareket);

        try
        {
            // Savepoint: unique ihlali tx'i abort eder; geri alinmadan
            // recovery sorgusu 25P02 uretir.
            await islem.SaveAsync("kasa_hareket_yaz", iptal);
            await baglam.SaveChangesAsync(iptal);
        }
        catch (DbUpdateException hata) when (UniqueIhlaliMi(hata))
        {
            await islem.RollbackAsync("kasa_hareket_yaz", CancellationToken.None);
            // Eszamanli yazim yarisi kaybedeni: sahiplenen kaydi replay et.
            baglam.ChangeTracker.Clear();
            var sahiplenen = await baglam.KasaHareketler
                .SingleOrDefaultAsync(
                    h => h.IsletmeId == isletmeId && h.IdempotencyAnahtari == idempotencyAnahtari,
                    CancellationToken.None);
            if (sahiplenen is null)
            {
                throw;
            }

            if (HareketIcerikFarkliMi(
                sahiplenen, kasaId, vardiyaId, yon, tutar, turu, odemeTuru, belgeNo, aciklama,
                kayitZamani))
            {
                throw new InvalidOperationException(
                    "IDEMPOTENCY_CONFLICT: ayni anahtar farkli kasa hareketiyle tekrar geldi.");
            }

            return sahiplenen.Id;
        }

        return hareket.Id;
    }

    // Replay icerik karsilastirmasi: kayit zamaninin turetilmis is_gunu de
    // payload'in parcasi — ayni anahtar farkli is gununde sessiz replay
    // uretemez (§4).
    private static bool HareketIcerikFarkliMi(
        KasaHareket kayit, Guid kasaId, Guid? vardiyaId, KasaHareketYonu yon,
        decimal tutar, KasaHareketTuru turu, string? odemeTuru, string? belgeNo,
        string? aciklama,
        DateTimeOffset kayitZamani) =>
        kayit.KasaId != kasaId || kayit.VardiyaId != vardiyaId ||
        kayit.Yon != yon || kayit.Tutar != tutar || kayit.Turu != turu ||
        kayit.OdemeTuru != odemeTuru ||
        kayit.BelgeNo != belgeNo || kayit.Aciklama != aciklama ||
        kayit.IsGunu != KasaHareket.IsGunuTuret(kayitZamani);

    private AccountingTenantVeritabaniBaglami BaglamOlustur(DbConnection baglanti)
    {
        var secenekler = new DbContextOptionsBuilder<AccountingTenantVeritabaniBaglami>()
            .UseNpgsql(baglanti)
            .Options;
        return new AccountingTenantVeritabaniBaglami(secenekler, tenantBaglami);
    }

    private static void BaglantiDogrula(DbConnection baglanti, DbTransaction islem)
    {
        ArgumentNullException.ThrowIfNull(baglanti);
        ArgumentNullException.ThrowIfNull(islem);
        if (islem.Connection != baglanti)
        {
            throw new ArgumentException(
                "Islem baglantisi verilen baglantiyla ayni olmalidir.", nameof(islem));
        }
    }

    private static async Task KilitAlAsync(
        DbConnection baglanti, DbTransaction islem, string sql,
        Guid isletmeId, Guid id, CancellationToken iptal)
    {
        await using var komut = new NpgsqlCommand(sql, (NpgsqlConnection)(NpgsqlConnection)baglanti, (NpgsqlTransaction)islem);
        komut.Parameters.AddWithValue("@i", isletmeId);
        komut.Parameters.AddWithValue("@k", id);
        await komut.ExecuteNonQueryAsync(iptal);
    }

    private static async Task KasaDogrulaAsync(
        DbConnection baglanti, DbTransaction islem, Guid isletmeId, Guid kasaId,
        CancellationToken iptal)
    {
        await using var komut = new NpgsqlCommand(
            "SELECT durum FROM tup.kasa WHERE isletme_id = @i AND id = @k FOR UPDATE",
            (NpgsqlConnection)baglanti, (NpgsqlTransaction)islem);
        komut.Parameters.AddWithValue("@i", isletmeId);
        komut.Parameters.AddWithValue("@k", kasaId);
        var durum = (string?)await komut.ExecuteScalarAsync(iptal);
        if (durum is null)
        {
            throw new InvalidOperationException($"KASA_YOK: kasa bulunamadi ({kasaId}).");
        }

        if (durum != KasaDurumu.Aktif.ToString())
        {
            throw new InvalidOperationException(
                $"KASA_DURUM: pasif kasaya hareket yazilmaz (currentState={durum}).");
        }
    }

    private static async Task VardiyaDogrulaAsync(
        DbConnection baglanti, DbTransaction islem, Guid isletmeId, Guid kasaId,
        Guid vardiyaId, CancellationToken iptal)
    {
        await using var komut = new NpgsqlCommand(
            "SELECT durum FROM tup.vardiya " +
            "WHERE isletme_id = @i AND id = @v AND kasa_id = @k FOR UPDATE",
            (NpgsqlConnection)baglanti, (NpgsqlTransaction)islem);
        komut.Parameters.AddWithValue("@i", isletmeId);
        komut.Parameters.AddWithValue("@v", vardiyaId);
        komut.Parameters.AddWithValue("@k", kasaId);
        var durum = (string?)await komut.ExecuteScalarAsync(iptal);
        if (durum is null)
        {
            throw new InvalidOperationException(
                $"VARDIYA_YOK: vardiya bulunamadi veya kasa ile uyusmuyor ({vardiyaId}).");
        }

        if (durum != VardiyaDurumu.Acik.ToString())
        {
            throw new InvalidOperationException(
                $"VARDIYA_DURUM: kapali vardiyaya hareket yazilmaz (currentState={durum}).");
        }
    }

    private static bool UniqueIhlaliMi(DbUpdateException hata) =>
        hata.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
        };
}
