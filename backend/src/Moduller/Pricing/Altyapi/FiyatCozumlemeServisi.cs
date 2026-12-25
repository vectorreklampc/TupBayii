using System.Data.Common;
using Npgsql;
using TupBayiProje.Moduller.Pricing.Sozlesmeler;

namespace TupBayiProje.Moduller.Pricing.Altyapi;

// TBP-131 / SOT-PRI-001: IFiyatCozumlemeSozlesmesi implementasyonu.
// Append-only kayit tablolarinda aktif fiyat = en yeni kayit_zamani
// (esitlikte en yeni id); musteri ozel fiyat liste fiyatini ezer.
// Okuma cagiranin baglanti + transaction'inda yapilir — kendi baglami
// yoktur, boylece cozum cagiranin tek commit sinirina katilir.
public sealed class FiyatCozumlemeServisi : IFiyatCozumlemeSozlesmesi
{
    public async Task<FiyatCozumu> CozAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid musteriId,
        Guid urunId,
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

        await using (var komut = new NpgsqlCommand(
            "SELECT id, tutar FROM tup.musteri_ozel_fiyat_kaydi " +
            "WHERE isletme_id = @i AND musteri_id = @m AND urun_id = @u " +
            "ORDER BY kayit_zamani DESC, id DESC LIMIT 1",
            npgsql,
            npgsqlIslem))
        {
            komut.Parameters.AddWithValue("@i", isletmeId);
            komut.Parameters.AddWithValue("@m", musteriId);
            komut.Parameters.AddWithValue("@u", urunId);
            await using var okuyucu = await komut.ExecuteReaderAsync(iptal);
            if (await okuyucu.ReadAsync(iptal))
            {
                return new FiyatCozumu(
                    okuyucu.GetDecimal(1), FiyatKaynakTuru.MusteriOzel, okuyucu.GetGuid(0));
            }
        }

        await using var listeKomut = new NpgsqlCommand(
            "SELECT id, tutar FROM tup.urun_fiyat_kaydi " +
            "WHERE isletme_id = @i AND urun_id = @u " +
            "ORDER BY kayit_zamani DESC, id DESC LIMIT 1",
            npgsql,
            npgsqlIslem);
        listeKomut.Parameters.AddWithValue("@i", isletmeId);
        listeKomut.Parameters.AddWithValue("@u", urunId);
        await using var listeOkuyucu = await listeKomut.ExecuteReaderAsync(iptal);
        return await listeOkuyucu.ReadAsync(iptal)
            ? new FiyatCozumu(
                listeOkuyucu.GetDecimal(1), FiyatKaynakTuru.Liste, listeOkuyucu.GetGuid(0))
            : throw new InvalidOperationException(
                $"FIYAT_YOK: musteri {musteriId} / urun {urunId} icin aktif fiyat kaydi yok.");
    }

    public async Task<IReadOnlyDictionary<Guid, decimal>> ListeFiyatlariAsync(
        DbConnection baglanti,
        Guid isletmeId,
        IReadOnlyCollection<Guid> urunIdleri,
        CancellationToken iptal = default)
    {
        ArgumentNullException.ThrowIfNull(baglanti);
        ArgumentNullException.ThrowIfNull(urunIdleri);

        // Aktif kayit secimi CozAsync ile ayni siralamadir.
        await using var komut = new NpgsqlCommand(
            "SELECT DISTINCT ON (urun_id) urun_id, tutar FROM tup.urun_fiyat_kaydi " +
            "WHERE isletme_id = @i AND urun_id = ANY(@u) " +
            "ORDER BY urun_id, kayit_zamani DESC, id DESC",
            (NpgsqlConnection)baglanti);
        komut.Parameters.AddWithValue("@i", isletmeId);
        komut.Parameters.AddWithValue("@u", urunIdleri.ToArray());

        var fiyatlar = new Dictionary<Guid, decimal>();
        await using var okuyucu = await komut.ExecuteReaderAsync(iptal);
        while (await okuyucu.ReadAsync(iptal))
        {
            fiyatlar.Add(okuyucu.GetGuid(0), okuyucu.GetDecimal(1));
        }

        return fiyatlar;
    }
}
