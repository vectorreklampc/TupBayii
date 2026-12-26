using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TupBayiProje.Moduller.Notifications.Domain;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Notifications.Altyapi;

public sealed record BildirimIsleyiciSecenekleri(
    int AzamiDeneme,
    TimeSpan KilitSuresi);

// TBP-185 (2/2) / SOT-NOT-001 / sozlesme 5.2-5.3: outbox tuketicisinin
// tek tur cekirdegi. Claim, bildirim_tuketim tablosunda durable'dir ve
// iki adimda ilerler:
//   1) claim commit'i — benzersiz message_id upsert'i atomik claim'dir;
//      surec burada cokerse kayit Isleniyor + lease ile kalir.
//   2) isleme commit'i — bildirim insert'i ve tuketim Islendi ayni
//      transaction'dadir; claim sonrasi cokme lease dolunca yeniden
//      sahiplenir (deneme sayisi artar, AzamiDeneme ustunde Karantina).
// Watermark yoktur: aday secimi message_id eslestirmelidir, gec commit
// eden satir atlanmaz. Bilinmeyen olay (sablonsuz) retry edilmez —
// kalici hata olarak dogrudan Karantina'ya yazilir (sozlesme 5.1).
public sealed class BildirimIsleyici(TimeProvider zaman, BildirimIsleyiciSecenekleri secenekler)
{
    private static readonly string[] KaynakTablolar = ["teslimat_olay", "gun_sonu_olay"];

    // Tek tur: bos bulunana kadar siradaki olayi claim'leyip isler.
    // Donen sayi bu turda islendigi kanitlanan olay sayisidir.
    public async Task<int> TaramaAsync(
        DbConnection baglanti,
        DogrulanmisTenantBaglami tenantBaglami,
        CancellationToken iptal = default)
    {
        ArgumentNullException.ThrowIfNull(baglanti);
        ArgumentNullException.ThrowIfNull(tenantBaglami);

        var islenen = 0;
        while (true)
        {
            iptal.ThrowIfCancellationRequested();
            var (claim, kaybedildi) = await SiradakiClaimAsync(baglanti, zaman.GetUtcNow(), iptal);
            if (kaybedildi)
            {
                continue;
            }

            if (claim is null)
            {
                return islenen;
            }

            if (claim.DenemeSayisi > secenekler.AzamiDeneme)
            {
                await KarantinaYazAsync(baglanti, claim.MessageId, "RETRY_TUKENDI", iptal);
                continue;
            }

            await OlayIsleAsync(baglanti, tenantBaglami, claim, iptal);
            islenen += 1;
        }
    }

    private sealed record Claim(Guid MessageId, string KaynakTablo, int DenemeSayisi);

    // kaybedildi=true: aday vardi ama claim'i baska isleyici kazandi;
    // cagiran sonraki adayla devam eder.
    private async Task<(Claim? claim, bool kaybedildi)> SiradakiClaimAsync(
        DbConnection baglanti, DateTimeOffset simdi, CancellationToken iptal)
    {
        var kilit = simdi + secenekler.KilitSuresi;
        // Aday: hic tuketim kaydi olmayan ya da lease'i dolmus Isleniyor
        // kayit. Islendi ve Karantina terminaldir, aday degildir.
        const string adaySql = """
            SELECT o.message_id, o.kaynak_tablo FROM (
                SELECT message_id, 'teslimat_olay' AS kaynak_tablo, olustugu_zaman
                FROM tup.teslimat_olay
                UNION ALL
                SELECT message_id, 'gun_sonu_olay', olustugu_zaman
                FROM tup.gun_sonu_olay
            ) o
            LEFT JOIN tup.bildirim_tuketim t ON t.message_id = o.message_id
            WHERE t.message_id IS NULL
               OR (t.durum = 'Isleniyor' AND t.kilit_zamani < @simdi)
            ORDER BY o.olustugu_zaman, o.message_id
            LIMIT 1
            """;

        const string claimSql = """
            INSERT INTO tup.bildirim_tuketim AS t
                (message_id, kaynak_tablo, durum, deneme_sayisi, kilit_zamani,
                 olusturma_zamani, guncelleme_zamani)
            VALUES (@m, @t, 'Isleniyor', 1, @kilit, @simdi, @simdi)
            ON CONFLICT (message_id) DO UPDATE
                SET deneme_sayisi = t.deneme_sayisi + 1,
                    kilit_zamani = @kilit,
                    guncelleme_zamani = @simdi
                WHERE t.durum = 'Isleniyor' AND t.kilit_zamani < @simdi
            RETURNING deneme_sayisi
            """;

        await using var islem = await baglanti.BeginTransactionAsync(iptal);
        string? messageId = null;
        string? kaynakTablo = null;
        await using (var komut = new NpgsqlCommand(adaySql, (NpgsqlConnection)baglanti, (NpgsqlTransaction)islem))
        {
            komut.Parameters.AddWithValue("@simdi", simdi);
            await using var okuyucu = await komut.ExecuteReaderAsync(iptal);
            if (await okuyucu.ReadAsync(iptal))
            {
                messageId = okuyucu.GetGuid(0).ToString();
                kaynakTablo = okuyucu.GetString(1);
            }
        }

        if (messageId is null)
        {
            await islem.RollbackAsync(iptal);
            return (null, false);
        }

        int deneme;
        await using (var komut = new NpgsqlCommand(claimSql, (NpgsqlConnection)baglanti, (NpgsqlTransaction)islem))
        {
            komut.Parameters.AddWithValue("@m", Guid.Parse(messageId));
            komut.Parameters.AddWithValue("@t", kaynakTablo!);
            komut.Parameters.AddWithValue("@kilit", kilit);
            komut.Parameters.AddWithValue("@simdi", simdi);
            var sonuc = await komut.ExecuteScalarAsync(iptal);
            if (sonuc is null)
            {
                await islem.RollbackAsync(iptal);
                return (null, true);
            }

            deneme = Convert.ToInt32(sonuc, System.Globalization.CultureInfo.InvariantCulture);
        }

        await islem.CommitAsync(iptal);
        return (new Claim(Guid.Parse(messageId), kaynakTablo!, deneme), false);
    }

    private sealed record OlayKaydi(
        string OlayAdi, int SchemaRevision, Guid IsletmeId, Guid KaynakId, int KaynakVersion);

    private static async Task<OlayKaydi?> OlayOkuAsync(
        DbConnection baglanti, Claim claim, CancellationToken iptal)
    {
        // kaynak_tablo bildirim_tuketim check kisitiyla sinirlidir; SQL
        // birlesimi kullanici girdisi tasimaz.
        var tablo = claim.KaynakTablo;
        var sql = $"SELECT olay_adi, schema_revision, isletme_id, kaynak_id, kaynak_version " +
                  $"FROM tup.{tablo} WHERE message_id = @m";
        await using var komut = new NpgsqlCommand(sql, (NpgsqlConnection)baglanti);
        komut.Parameters.AddWithValue("@m", claim.MessageId);
        await using var okuyucu = await komut.ExecuteReaderAsync(iptal);
        return await okuyucu.ReadAsync(iptal)
            ? new OlayKaydi(
                okuyucu.GetString(0), okuyucu.GetInt32(1), okuyucu.GetGuid(2),
                okuyucu.GetGuid(3), okuyucu.GetInt32(4))
            : null;
    }

    private async Task OlayIsleAsync(
        DbConnection baglanti,
        DogrulanmisTenantBaglami tenantBaglami,
        Claim claim,
        CancellationToken iptal)
    {
        var simdi = zaman.GetUtcNow();
        var olay = await OlayOkuAsync(baglanti, claim, iptal);
        if (olay is null)
        {
            // Claim edilen olay satiri yok — append-only tablodan silme
            // beklenmez; kalici sapma olarak gorunur kalsin.
            await KarantinaYazAsync(baglanti, claim.MessageId, "OLAY_SATIRI_YOK", iptal);
            return;
        }

        BildirimIcerigi icerik;
        try
        {
            icerik = BildirimSablonu.IcerikCoz(olay.OlayAdi, olay.SchemaRevision, olay.KaynakId);
        }
        catch (InvalidOperationException)
        {
            // Contract'siz/bilinmeyen surum sessizce islenmez: retry'siz
            // terminal Karantina (sozlesme 5.1, 5.3).
            await KarantinaYazAsync(baglanti, claim.MessageId, "BILDIRIM_OLAY_BILINMIYOR", iptal);
            return;
        }

        await using var islem = await baglanti.BeginTransactionAsync(iptal);
        var bildirim = Bildirim.PlanlandiOlustur(
            olay.IsletmeId,
            aliciKimligi: olay.IsletmeId,
            BildirimSablonu.KanalUygulamaIci,
            claim.MessageId,
            olay.OlayAdi,
            icerik,
            simdi);
        // Uygulama ici kanal: kaydin yazilmasi teslimin kendisidir.
        bildirim.GonderimeBasla(simdi);
        bildirim.IletildiIsaretle(simdi);

        var dedupCakismasi = false;
        await using (var baglam = BaglamKur(baglanti, tenantBaglami))
        {
            await baglam.Database.UseTransactionAsync(islem, iptal);
            baglam.Bildirimler.Add(bildirim);
            try
            {
                await baglam.SaveChangesAsync(iptal);
            }
            catch (DbUpdateException hata) when (UniqueIhlaliMi(hata, "ux_bildirim_dedup"))
            {
                dedupCakismasi = true;
            }
        }

        if (dedupCakismasi)
        {
            // Ayni (kaynakOlayId, alici, kanal) daha once yazilmis: tek
            // mantiksal sonuc — ikinci kayit olusmaz (sozlesme 5.3).
            // PostgreSQL'de hatali statement transaction'i abort eder;
            // Islendi isareti rollback sonrasi ayri transaction'da yazilir.
            await islem.RollbackAsync(iptal);
            await IslendiYazAsync(baglanti, claim.MessageId, simdi, iptal);
            return;
        }

        var guncelle = new NpgsqlCommand(
            "UPDATE tup.bildirim_tuketim SET durum = 'Islendi', guncelleme_zamani = @z " +
            "WHERE message_id = @m AND durum = 'Isleniyor'",
            (NpgsqlConnection)baglanti, (NpgsqlTransaction)islem);
        guncelle.Parameters.AddWithValue("@z", simdi);
        guncelle.Parameters.AddWithValue("@m", claim.MessageId);
        await guncelle.ExecuteNonQueryAsync(iptal);
        await islem.CommitAsync(iptal);
    }

    private static async Task IslendiYazAsync(
        DbConnection baglanti, Guid messageId, DateTimeOffset simdi, CancellationToken iptal)
    {
        await using var komut = new NpgsqlCommand(
            "UPDATE tup.bildirim_tuketim SET durum = 'Islendi', guncelleme_zamani = @z " +
            "WHERE message_id = @m AND durum = 'Isleniyor'",
            (NpgsqlConnection)baglanti);
        komut.Parameters.AddWithValue("@z", simdi);
        komut.Parameters.AddWithValue("@m", messageId);
        await komut.ExecuteNonQueryAsync(iptal);
    }

    private static async Task KarantinaYazAsync(
        DbConnection baglanti, Guid messageId, string hata, CancellationToken iptal)
    {
        await using var komut = new NpgsqlCommand(
            "UPDATE tup.bildirim_tuketim SET durum = 'Karantina', son_hata = @h, " +
            "guncelleme_zamani = @z WHERE message_id = @m AND durum = 'Isleniyor'",
            (NpgsqlConnection)baglanti);
        komut.Parameters.AddWithValue("@h", hata);
        komut.Parameters.AddWithValue("@z", DateTimeOffset.UtcNow);
        komut.Parameters.AddWithValue("@m", messageId);
        await komut.ExecuteNonQueryAsync(iptal);
    }

    private static NotificationsTenantVeritabaniBaglami BaglamKur(
        DbConnection baglanti, DogrulanmisTenantBaglami tenantBaglami) =>
        new(
            new DbContextOptionsBuilder<NotificationsTenantVeritabaniBaglami>()
                .UseNpgsql(baglanti).Options,
            tenantBaglami);

    private static bool UniqueIhlaliMi(DbUpdateException hata, string kisit) =>
        hata.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg &&
        pg.ConstraintName == kisit;
}
