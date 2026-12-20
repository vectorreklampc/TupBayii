using System.Data.Common;
using Npgsql;
using TupBayiProje.Moduller.Accounting.Sozlesmeler;

namespace TupBayiProje.Moduller.Accounting.Altyapi;

// TBP-146 / SOT-ACC-002 (sozlesme §2.6): IGunSonuSozlesmesi
// uyarlayicisi. Beklenen kasa ozetini kasa_hareket defterinden tek
// SQL ile turetir — vardiyali ve vardiyasiz (SatisTahsilat istisnasi)
// satirlarin tamami ayni is_gunu altinda toplanir.
public sealed class GunSonuSozlesmeUyarlayici : IGunSonuSozlesmesi
{
    // Fiziksel nakit: odeme_turu NULL (kasa ic akisi — acilis devri,
    // sayim-disindaki turlerin fiziksel bacagi) veya 'Nakit'. Kart ve
    // Banka beklenen disinda ayri net toplam dondurulur. SayimFarki
    // hicbir kovaya girmez (§2.2 — cift sayim engeli); ters satirlari
    // ters yon tasidigi icin orijinalini net olarak cikarir.
    public async Task<BeklenenKasaSonucu> BeklenenKasaAsync(
        DbConnection baglanti,
        DbTransaction? islem,
        Guid isletmeId,
        Guid kasaId,
        DateOnly isGunu,
        CancellationToken iptal = default)
    {
        ArgumentNullException.ThrowIfNull(baglanti);

        await using var komut = new NpgsqlCommand(
            "SELECT " +
            "COALESCE(SUM(CASE WHEN turu <> 'SayimFarki' " +
            "AND (odeme_turu IS NULL OR odeme_turu = 'Nakit') " +
            "THEN CASE WHEN yon = 'Giris' THEN tutar ELSE -tutar END END), 0), " +
            "COALESCE(SUM(CASE WHEN turu <> 'SayimFarki' AND odeme_turu = 'Kart' " +
            "THEN CASE WHEN yon = 'Giris' THEN tutar ELSE -tutar END END), 0), " +
            "COALESCE(SUM(CASE WHEN turu <> 'SayimFarki' AND odeme_turu = 'Banka' " +
            "THEN CASE WHEN yon = 'Giris' THEN tutar ELSE -tutar END END), 0) " +
            "FROM tup.kasa_hareket " +
            "WHERE isletme_id = @i AND kasa_id = @k AND is_gunu = @g",
            (NpgsqlConnection)baglanti, (NpgsqlTransaction?)islem);
        komut.Parameters.AddWithValue("@i", isletmeId);
        komut.Parameters.AddWithValue("@k", kasaId);
        komut.Parameters.AddWithValue("@g", isGunu);
        await using var okuyucu = await komut.ExecuteReaderAsync(iptal);
        await okuyucu.ReadAsync(iptal);
        return new BeklenenKasaSonucu(
            okuyucu.GetDecimal(0), okuyucu.GetDecimal(1), okuyucu.GetDecimal(2));
    }
}
