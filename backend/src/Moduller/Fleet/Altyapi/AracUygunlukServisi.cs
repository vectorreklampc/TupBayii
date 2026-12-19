using System.Data.Common;
using Npgsql;
using TupBayiProje.Moduller.Fleet.Sozlesmeler;

namespace TupBayiProje.Moduller.Fleet.Altyapi;

// TBP-132 / SOT-FLT-002: IAracUygunlukSozlesmesi implementasyonu.
// Cagiranin baglanti + transaction'inda tek SELECT ile uc kontrol:
// arac aktif mi, kapasitesi yuk istegini karsiliyor mu, kuryenin
// isletmede aktif sube atamasi var mi (kullanici_sube_atamasi salt-
// okunur — sahip tablosuna yazma yok).
public sealed class AracUygunlukServisi : IAracUygunlukSozlesmesi
{
    public async Task<AracUygunlukSonucu> UygunlukSorgulaAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid kuryeId,
        Guid aracId,
        decimal gerekliKapasiteKg,
        CancellationToken iptal = default)
    {
        ArgumentNullException.ThrowIfNull(baglanti);
        ArgumentNullException.ThrowIfNull(islem);
        if (islem.Connection != baglanti)
        {
            throw new ArgumentException(
                "Islem baglantisi verilen baglantiyla ayni olmalidir.", nameof(islem));
        }

        var npgsql = (NpgsqlConnection)baglanti;
        var npgsqlIslem = (NpgsqlTransaction)islem;

        await using var komut = new NpgsqlCommand(
            "SELECT a.kapasite_kg, a.pasiflestirme_zamani, " +
            "EXISTS (SELECT 1 FROM tup.kullanici_sube_atamasi k " +
            "WHERE k.isletme_id = @i AND k.kullanici_id = @k " +
            "AND k.pasiflestirme_zamani IS NULL) AS kurye_atamali " +
            "FROM tup.arac a WHERE a.isletme_id = @i AND a.id = @a",
            npgsql,
            npgsqlIslem);
        komut.Parameters.AddWithValue("@i", isletmeId);
        komut.Parameters.AddWithValue("@k", kuryeId);
        komut.Parameters.AddWithValue("@a", aracId);

        await using var okuyucu = await komut.ExecuteReaderAsync(iptal);
        if (!await okuyucu.ReadAsync(iptal))
        {
            return new AracUygunlukSonucu(false, "ARAC_YOK");
        }

        if (!okuyucu.IsDBNull(1))
        {
            return new AracUygunlukSonucu(false, "ARAC_PASIF");
        }

        if (okuyucu.GetDecimal(0) < gerekliKapasiteKg)
        {
            return new AracUygunlukSonucu(false, "ARAC_KAPASITE_YETERSIZ");
        }

        return okuyucu.GetBoolean(2)
            ? new AracUygunlukSonucu(true, null)
            : new AracUygunlukSonucu(false, "KURYE_ATAMA_YOK");
    }
}
