using Microsoft.EntityFrameworkCore;
using Npgsql;
using TupBayiProje.Moduller.Fleet.Sozlesmeler;
using TupBayiProje.Moduller.Orders.Domain;

namespace TupBayiProje.Moduller.Orders.Altyapi;

// TBP-132 / SOT-ORD-002 + sozlesme 2.2/4: dispatch kuyrugu ve atama.
// GorevOlustur: siparis Olusturuldu'dayken Bekliyor gorevi acar —
// gorev:{siparisId} dogal anahtarinin replay'i aktif gorevi dondurur
// (yeni key uretilmez).
// GorevAta tek-tx atomic claim: gorev satiri FOR UPDATE kilitlenir,
// gerekli kapasite siparis kalemleri x tup_turu uzerinden hesaplanir,
// Fleet uygunluk sonucu ayni tx icinde alinir, arac stok lokasyonu
// snapshot'lanir, gorev Atandi + siparis Atandi ayni commit'te yazilir.
// Yarismada unique ihlalleri (ux_gorev_kurye_aktif / ux_gorev_arac_aktif)
// ve kaybeden atama durumu kararli ATAMA_CAKISMA'ya cevrilir.
public sealed class DispatchServisi(
    OrdersTenantVeritabaniBaglami baglam,
    IAracUygunlukSozlesmesi aracUygunluk)
{
    public async Task<TeslimatGorevi> GorevOlusturAsync(
        Guid isletmeId,
        Guid siparisId,
        DateTimeOffset simdi,
        CancellationToken iptal = default)
    {
        var mevcut = await AktifGorevGetirAsync(isletmeId, siparisId, iptal);
        if (mevcut is not null)
        {
            return mevcut;
        }

        var baglanti = (NpgsqlConnection)baglam.Database.GetDbConnection();
        if (baglanti.State == System.Data.ConnectionState.Closed)
        {
            await baglanti.OpenAsync(iptal);
        }

        await using var islem = await baglanti.BeginTransactionAsync(iptal);
        try
        {
            // Siparisi FOR UPDATE kilitle — uygunluk okumasi ile gorev
            // insert'i ayni tx'te; aradaki eszamanli durum degisimi
            // gorev acmayi engelleyemez.
            string? kilitDurum = null;
            await using (var kilitKomut = new NpgsqlCommand(
                "SELECT durum FROM tup.siparis " +
                "WHERE isletme_id = @i AND id = @s FOR UPDATE",
                baglanti,
                islem))
            {
                kilitKomut.Parameters.AddWithValue("@i", isletmeId);
                kilitKomut.Parameters.AddWithValue("@s", siparisId);
                kilitDurum = (string?)await kilitKomut.ExecuteScalarAsync(iptal);
            }

            if (kilitDurum is null)
            {
                throw new InvalidOperationException(
                    $"SIPARIS_YOK: aktif siparis bulunamadi ({siparisId}).");
            }

            if (kilitDurum != SiparisDurumu.Olusturuldu.ToString())
            {
                throw new InvalidOperationException(
                    $"SIPARIS_DURUM: gorev yalniz Olusturuldu siparis icin acilir " +
                    $"(currentState={kilitDurum}).");
            }

            await baglam.Database.UseTransactionAsync(islem, iptal);
            var gorev = TeslimatGorevi.BekleyenOlustur(isletmeId, siparisId, simdi);
            baglam.TeslimatGorevleri.Add(gorev);
            await baglam.SaveChangesAsync(iptal);
            await islem.CommitAsync(iptal);
            await baglam.Database.UseTransactionAsync(null, CancellationToken.None);
            return gorev;
        }
        catch (DbUpdateException hata) when (UniqueIhlaliMi(hata, "ux_gorev_siparis_aktif"))
        {
            // Aktif-gorev yarisi kaybedeni: kazanan gorevi replay et.
            await islem.RollbackAsync(CancellationToken.None);
            await baglam.Database.UseTransactionAsync(null, CancellationToken.None);
            baglam.ChangeTracker.Clear();
            var sahiplenen = await AktifGorevGetirAsync(isletmeId, siparisId, iptal);
            if (sahiplenen is null)
            {
                throw;
            }

            return sahiplenen;
        }
        catch
        {
            await islem.RollbackAsync(CancellationToken.None);
            await baglam.Database.UseTransactionAsync(null, CancellationToken.None);
            throw;
        }
    }

    // Atomic claim — turetilmis anahtar atama:{gorevId}: ayni goreve ayni
    // (kurye, arac) ikinci kez istenirse replay; farkli atama ATAMA_CAKISMA.
    public async Task<TeslimatGorevi> GorevAtaAsync(
        Guid isletmeId,
        Guid gorevId,
        Guid kuryeId,
        Guid aracId,
        DateTimeOffset simdi,
        CancellationToken iptal = default)
    {
        var baglanti = (NpgsqlConnection)baglam.Database.GetDbConnection();
        if (baglanti.State == System.Data.ConnectionState.Closed)
        {
            await baglanti.OpenAsync(iptal);
        }

        await using var islem = await baglanti.BeginTransactionAsync(iptal);
        try
        {
            // Gorev satirini FOR UPDATE kilitle — eszamanli atama cagrilari
            // burada serilestirilir.
            Guid? kilitKurye = null;
            Guid? kilitArac = null;
            string? kilitDurum = null;
            await using (var kilitKomut = new NpgsqlCommand(
                "SELECT durum, kurye_id, arac_id FROM tup.teslimat_gorev " +
                "WHERE isletme_id = @i AND id = @g FOR UPDATE",
                baglanti,
                islem))
            {
                kilitKomut.Parameters.AddWithValue("@i", isletmeId);
                kilitKomut.Parameters.AddWithValue("@g", gorevId);
                await using var okuyucu = await kilitKomut.ExecuteReaderAsync(iptal);
                if (await okuyucu.ReadAsync(iptal))
                {
                    kilitDurum = okuyucu.GetString(0);
                    kilitKurye = okuyucu.IsDBNull(1) ? null : okuyucu.GetGuid(1);
                    kilitArac = okuyucu.IsDBNull(2) ? null : okuyucu.GetGuid(2);
                }
            }

            if (kilitDurum is null)
            {
                throw new InvalidOperationException(
                    $"GOREV_YOK: aktif gorev bulunamadi ({gorevId}).");
            }

            if (kilitDurum != GorevDurumu.Bekliyor.ToString())
            {
                if (kilitDurum == GorevDurumu.Atandi.ToString() &&
                    kilitKurye == kuryeId && kilitArac == aracId)
                {
                    await islem.CommitAsync(iptal);
                    // EF CurrentTransaction kaynagini temizle — aksi halde
                    // sonraki sorgular tamamlanmis tx'e komut baglar.
                    await baglam.Database.UseTransactionAsync(null, CancellationToken.None);
                    return await baglam.TeslimatGorevleri
                        .AsNoTracking()
                        .SingleAsync(g => g.Id == gorevId, iptal);
                }

                throw new InvalidOperationException(
                    $"ATAMA_CAKISMA: gorev zaten {kilitDurum} durumunda " +
                    $"(currentState={kilitDurum}).");
            }

            // Gerekli yuk: kalem miktari x tup turu kapasitesi toplami —
            // uygunluk sorgusunun girdisi ve gorev snapshot'i.
            decimal gerekliKapasite;
            await using (var yukKomut = new NpgsqlCommand(
                "SELECT coalesce(sum(k.miktar * t.kapasite_kg), 0) " +
                "FROM tup.teslimat_gorev g " +
                "JOIN tup.siparis_kalemi k ON k.isletme_id = g.isletme_id " +
                "AND k.siparis_id = g.siparis_id " +
                "JOIN tup.tup_turu t ON t.isletme_id = k.isletme_id " +
                "AND t.id = k.tup_turu_id " +
                "WHERE g.isletme_id = @i AND g.id = @g",
                baglanti,
                islem))
            {
                yukKomut.Parameters.AddWithValue("@i", isletmeId);
                yukKomut.Parameters.AddWithValue("@g", gorevId);
                gerekliKapasite = Convert.ToDecimal(
                    await yukKomut.ExecuteScalarAsync(iptal),
                    System.Globalization.CultureInfo.InvariantCulture);
            }

            var uygunluk = await aracUygunluk.UygunlukSorgulaAsync(
                baglanti, islem, isletmeId, kuryeId, aracId, gerekliKapasite, iptal);
            if (!uygunluk.Uygun)
            {
                throw new InvalidOperationException(
                    $"FILO_UYGUNSUZ: {uygunluk.NedenKodu}.");
            }

            // Arac stok lokasyonu snapshot'i (Inventory salt-okunur) —
            // yukleme/teslimat hareketleri bu id'yi kullanir.
            Guid aracLokasyonId;
            await using (var lokKomut = new NpgsqlCommand(
                "SELECT id FROM tup.stok_lokasyon " +
                "WHERE isletme_id = @i AND arac_id = @a AND turu = 'Arac' " +
                "AND pasiflestirme_zamani IS NULL",
                baglanti,
                islem))
            {
                lokKomut.Parameters.AddWithValue("@i", isletmeId);
                lokKomut.Parameters.AddWithValue("@a", aracId);
                var bulunan = await lokKomut.ExecuteScalarAsync(iptal);
                if (bulunan is null)
                {
                    throw new InvalidOperationException(
                        $"ARAC_LOKASYON_YOK: arac {aracId} icin aktif arac " +
                        "stok lokasyonu bulunamadi.");
                }

                aracLokasyonId = (Guid)bulunan;
            }

            await baglam.Database.UseTransactionAsync(islem, iptal);
            var gorev = await baglam.TeslimatGorevleri.SingleAsync(g => g.Id == gorevId, iptal);
            var siparis = await baglam.Siparisler.SingleAsync(
                s => s.IsletmeId == isletmeId && s.Id == gorev.SiparisId, iptal);
            gorev.Ata(kuryeId, aracId, aracLokasyonId, gerekliKapasite, simdi);
            // Gorev Atandi olunca siparis de Atandi olur — ayni commit.
            siparis.DurumDegistir(SiparisDurumu.Atandi, simdi);
            await baglam.SaveChangesAsync(iptal);
            await islem.CommitAsync(iptal);
            await baglam.Database.UseTransactionAsync(null, CancellationToken.None);
            return gorev;
        }
        catch (DbUpdateException hata) when (
            UniqueIhlaliMi(hata, "ux_gorev_kurye_aktif") ||
            UniqueIhlaliMi(hata, "ux_gorev_arac_aktif"))
        {
            await islem.RollbackAsync(CancellationToken.None);
            await baglam.Database.UseTransactionAsync(null, CancellationToken.None);
            baglam.ChangeTracker.Clear();
            throw new InvalidOperationException(
                "ATAMA_CAKISMA: kurye veya arac uzerinde baska aktif gorev var.");
        }
        catch
        {
            await islem.RollbackAsync(CancellationToken.None);
            await baglam.Database.UseTransactionAsync(null, CancellationToken.None);
            throw;
        }
    }

    private async Task<TeslimatGorevi?> AktifGorevGetirAsync(
        Guid isletmeId, Guid siparisId, CancellationToken iptal) =>
        await baglam.TeslimatGorevleri
            .AsNoTracking()
            .SingleOrDefaultAsync(
                g => g.IsletmeId == isletmeId && g.SiparisId == siparisId &&
                     (g.Durum == GorevDurumu.Bekliyor || g.Durum == GorevDurumu.Atandi),
                iptal);

    private static bool UniqueIhlaliMi(DbUpdateException hata, string kisit) =>
        hata.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg &&
        (pg.ConstraintName?.Contains(kisit) == true || pg.Message.Contains(kisit));
}
