using Microsoft.EntityFrameworkCore;
using Npgsql;
using TupBayiProje.Moduller.Accounting.Domain;

namespace TupBayiProje.Moduller.Accounting.Altyapi;

// TBP-143 / SOT-ACC-002 (sozlesme §2.1): kasa tanimi + vardiya acilis/
// kapanis orkestrasyonu. KasaAcis tek-tx: kasa FOR UPDATE (Aktif) →
// vardiya insert (ux_vardiya_kasa_acik unique claim) → devir > 0 ise
// AcilisDevir kasa hareketi ('kasa-acis:{vardiyaId}' turetilmis anahtar)
// ayni commit'te. Intent anahtari ux_vardiya_idempotency ile tenant
// icinde tekildir; ayni anahtar + ayni icerik replay, farkli icerik
// IDEMPOTENCY_CONFLICT. VardiyaKapat replay'i Kapali kaydi dondurur
// (durum bariyeri replay olarak okunur — sozlesme §4).
public sealed class KasaServisi(AccountingTenantVeritabaniBaglami baglam)
{
    public async Task<Kasa> KasaTanimlaAsync(
        Guid isletmeId,
        Guid subeId,
        string ad,
        DateTimeOffset simdi,
        CancellationToken iptal = default)
    {
        var kasa = Kasa.Olustur(isletmeId, subeId, ad, simdi);
        baglam.Kasalar.Add(kasa);
        try
        {
            await baglam.SaveChangesAsync(iptal);
        }
        catch (DbUpdateException hata) when (UniqueIhlaliMi(hata, "ux_kasa_sube_ad"))
        {
            throw new InvalidOperationException(
                $"KASA_AD_TEKRAR: subede aktif kasa adi zaten var ({kasa.Ad}).");
        }

        return kasa;
    }

    public async Task<Vardiya> KasaAcisAsync(
        Guid isletmeId,
        Guid kasaId,
        decimal acilisDevirTutari,
        Guid acanKullaniciId,
        string idempotencyAnahtari,
        DateTimeOffset simdi,
        CancellationToken iptal = default)
    {
        var baglanti = (NpgsqlConnection)baglam.Database.GetDbConnection();
        if (baglanti.State != System.Data.ConnectionState.Open)
        {
            await baglanti.OpenAsync(iptal);
        }

        await using var islem = await baglanti.BeginTransactionAsync(iptal);
        try
        {
            // Intent-key once okunur — replay/conflict tx'ten once degil
            // icinde kararilir (eszamanli iki istegin sirasi tek claim).
            await baglam.Database.UseTransactionAsync(islem, iptal);

            var mevcut = await baglam.Vardiyalar
                .SingleOrDefaultAsync(
                    v => v.IsletmeId == isletmeId && v.IdempotencyAnahtari == idempotencyAnahtari,
                    iptal);
            if (mevcut is not null)
            {
                if (AcisIcerikFarkliMi(mevcut, kasaId, acilisDevirTutari, acanKullaniciId))
                {
                    throw new InvalidOperationException(
                        "IDEMPOTENCY_CONFLICT: ayni anahtar farkli kasa acis icerigiyle tekrar geldi.");
                }

                await islem.CommitAsync(iptal);
                await baglam.Database.UseTransactionAsync(null, CancellationToken.None);
                return mevcut;
            }

            // Kasa FOR UPDATE — pasif kasaya vardiya acilmaz.
            string? kasaDurum = null;
            await using (var komut = new NpgsqlCommand(
                "SELECT durum FROM tup.kasa WHERE isletme_id = @i AND id = @k FOR UPDATE",
                baglanti,
                islem))
            {
                komut.Parameters.AddWithValue("@i", isletmeId);
                komut.Parameters.AddWithValue("@k", kasaId);
                kasaDurum = (string?)await komut.ExecuteScalarAsync(iptal);
            }

            if (kasaDurum is null)
            {
                throw new InvalidOperationException($"KASA_YOK: kasa bulunamadi ({kasaId}).");
            }

            if (kasaDurum != KasaDurumu.Aktif.ToString())
            {
                throw new InvalidOperationException(
                    $"KASA_DURUM: pasif kasaya vardiya acilmaz (currentState={kasaDurum}).");
            }

            var vardiya = Vardiya.AcisOlustur(
                isletmeId, kasaId, acilisDevirTutari, acanKullaniciId,
                idempotencyAnahtari, simdi);
            baglam.Vardiyalar.Add(vardiya);
            // EF iliskisi olmadigindan insert sirasi garanti edilmez —
            // fk_kasahareket_vardiya icin once vardiya kaydedilir.
            await baglam.SaveChangesAsync(iptal);

            // Sozlesme §2.1: devir > 0 ise AcilisDevir ilk satir olarak
            // ayni tx'te yazilir; devir = 0 satir uretmez (tutar > 0
            // kisiti — TBP-138 sifir-miktar emsali).
            if (acilisDevirTutari > 0)
            {
                baglam.KasaHareketler.Add(
                    KasaHareket.AcilisDevirOlustur(
                        isletmeId, kasaId, vardiya.Id, acilisDevirTutari,
                        $"kasa-acis:{vardiya.Id}", KasaHareket.IsGunuTuret(simdi), simdi));
                await baglam.SaveChangesAsync(iptal);
            }
            await islem.CommitAsync(iptal);
            await baglam.Database.UseTransactionAsync(null, CancellationToken.None);
            return vardiya;
        }
        catch (DbUpdateException hata) when (UniqueIhlaliMi(hata, "ux_vardiya_idempotency"))
        {
            // Eszamanli ayni-anahtar acilis: kaybeden kazananin commitlenmis
            // satirini replay eder (Postgres unique kontrolunde belirsiz
            // kaydi bekletir — ihlal goruldugunde satir commitlidir).
            await islem.RollbackAsync(CancellationToken.None);
            await baglam.Database.UseTransactionAsync(null, CancellationToken.None);
            baglam.ChangeTracker.Clear();
            var sahiplenen = await baglam.Vardiyalar
                .AsNoTracking()
                .SingleOrDefaultAsync(
                    v => v.IsletmeId == isletmeId && v.IdempotencyAnahtari == idempotencyAnahtari,
                    CancellationToken.None);
            if (sahiplenen is not null &&
                !AcisIcerikFarkliMi(sahiplenen, kasaId, acilisDevirTutari, acanKullaniciId))
            {
                return sahiplenen;
            }

            throw new InvalidOperationException(
                "IDEMPOTENCY_CONFLICT: ayni anahtar farkli kasa acis icerigiyle tekrar geldi.");
        }
        catch (DbUpdateException hata) when (UniqueIhlaliMi(hata, "ux_vardiya_kasa_acik"))
        {
            await islem.RollbackAsync(CancellationToken.None);
            await baglam.Database.UseTransactionAsync(null, CancellationToken.None);
            baglam.ChangeTracker.Clear();
            // Ayni-anahtar kaybedeni iki index'i de ihlal edebilir; Postgres
            // hangisini raporlayacagi belirsiz — once anahtar sahibini kontrol
            // et ki replay/conflict maskelenmesin.
            var sahiplenen = await baglam.Vardiyalar
                .AsNoTracking()
                .SingleOrDefaultAsync(
                    v => v.IsletmeId == isletmeId && v.IdempotencyAnahtari == idempotencyAnahtari,
                    CancellationToken.None);
            if (sahiplenen is not null)
            {
                if (!AcisIcerikFarkliMi(sahiplenen, kasaId, acilisDevirTutari, acanKullaniciId))
                {
                    return sahiplenen;
                }

                throw new InvalidOperationException(
                    "IDEMPOTENCY_CONFLICT: ayni anahtar farkli kasa acis icerigiyle tekrar geldi.");
            }

            throw new InvalidOperationException(
                $"VARDIYA_ACIK: kasada zaten acik vardiya var ({kasaId}).");
        }
        catch
        {
            await islem.RollbackAsync(CancellationToken.None);
            await baglam.Database.UseTransactionAsync(null, CancellationToken.None);
            baglam.ChangeTracker.Clear();
            throw;
        }
    }

    public async Task<Vardiya> VardiyaKapatAsync(
        Guid isletmeId,
        Guid vardiyaId,
        Guid kapatanKullaniciId,
        DateTimeOffset simdi,
        CancellationToken iptal = default)
    {
        var baglanti = (NpgsqlConnection)baglam.Database.GetDbConnection();
        if (baglanti.State != System.Data.ConnectionState.Open)
        {
            await baglanti.OpenAsync(iptal);
        }

        await using var islem = await baglanti.BeginTransactionAsync(iptal);
        try
        {
            await baglam.Database.UseTransactionAsync(islem, iptal);

            Vardiya? vardiya;
            await using (var komut = new NpgsqlCommand(
                "SELECT id FROM tup.vardiya WHERE isletme_id = @i AND id = @v FOR UPDATE",
                baglanti,
                islem))
            {
                komut.Parameters.AddWithValue("@i", isletmeId);
                komut.Parameters.AddWithValue("@v", vardiyaId);
                var kilitli = await komut.ExecuteScalarAsync(iptal);
                if (kilitli is null)
                {
                    throw new InvalidOperationException(
                        $"VARDIYA_YOK: vardiya bulunamadi ({vardiyaId}).");
                }
            }

            vardiya = await baglam.Vardiyalar
                .SingleAsync(v => v.IsletmeId == isletmeId && v.Id == vardiyaId, iptal);

            if (vardiya.Durum == VardiyaDurumu.Kapali)
            {
                await islem.CommitAsync(iptal);
                await baglam.Database.UseTransactionAsync(null, CancellationToken.None);
                return vardiya;
            }

            // Kapanis beklenen tutari: bu vardiyaya ait FIZIKSEL nakit
            // satirlarinin Giris - Cikis toplami (sozlesme §2.1/§2.2).
            // SayimFarki beklenene girmez (cift sayim engeli); Kart/Banka
            // odeme_turu'lu satirlar cekmeceye girmedigi icin disarida —
            // AcilisDevir zaten bir Giris satiridir, ayri terim yok.
            decimal beklenen = 0m;
            await using (var komut = new NpgsqlCommand(
                "SELECT coalesce(sum(CASE WHEN yon = 'Giris' THEN tutar ELSE -tutar END), 0) " +
                "FROM tup.kasa_hareket " +
                "WHERE isletme_id = @i AND kasa_id = @k AND vardiya_id = @v " +
                "AND turu <> 'SayimFarki' " +
                "AND (odeme_turu IS NULL OR odeme_turu = 'Nakit')",
                baglanti,
                islem))
            {
                komut.Parameters.AddWithValue("@i", isletmeId);
                komut.Parameters.AddWithValue("@k", vardiya.KasaId);
                komut.Parameters.AddWithValue("@v", vardiyaId);
                beklenen = (decimal)(await komut.ExecuteScalarAsync(iptal))!;
            }

            vardiya.Kapat(beklenen, kapatanKullaniciId, simdi);
            await baglam.SaveChangesAsync(iptal);
            await islem.CommitAsync(iptal);
            await baglam.Database.UseTransactionAsync(null, CancellationToken.None);
            return vardiya;
        }
        catch
        {
            await islem.RollbackAsync(CancellationToken.None);
            await baglam.Database.UseTransactionAsync(null, CancellationToken.None);
            // Rollback bellekteki durumu geri almaz — izlenen entity'deki
            // Kapali/Added isaretleri stale kalmasin.
            baglam.ChangeTracker.Clear();
            throw;
        }
    }

    public Task<Vardiya?> AktifVardiyaGetirAsync(
        Guid isletmeId,
        Guid kasaId,
        CancellationToken iptal = default) =>
        baglam.Vardiyalar
            .AsNoTracking()
            .SingleOrDefaultAsync(
                v => v.IsletmeId == isletmeId && v.KasaId == kasaId &&
                    v.Durum == VardiyaDurumu.Acik,
                iptal);

    public Task<Kasa?> KasaGetirAsync(
        Guid isletmeId,
        Guid kasaId,
        CancellationToken iptal = default) =>
        baglam.Kasalar
            .AsNoTracking()
            .SingleOrDefaultAsync(k => k.IsletmeId == isletmeId && k.Id == kasaId, iptal);

    private static bool AcisIcerikFarkliMi(
        Vardiya kayit, Guid kasaId, decimal acilisDevirTutari, Guid acanKullaniciId) =>
        kayit.KasaId != kasaId || kayit.AcilisDevirTutari != acilisDevirTutari ||
        kayit.AcanKullaniciId != acanKullaniciId;

    private static bool UniqueIhlaliMi(DbUpdateException hata, string kisitAdi) =>
        hata.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: var ad,
        } && ad == kisitAdi;
}
