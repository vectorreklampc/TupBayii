using System.Data.Common;
using Npgsql;
using TupBayiProje.Moduller.TenantOperations.Domain;
using TupBayiProje.Moduller.TenantOperations.Sozlesmeler;

namespace TupBayiProje.Moduller.TenantOperations.Altyapi;

// TBP-119 / Satis-POS sozlesmesi 2.6: IBelgeNumaraSozlesmesi
// implementasyonu — sayac artimini cagiranin baglanti + transaction'ina
// katir; boylece uretim cagiranin tek commit sinirinda yasar.
public sealed class BelgeNumaraSozlesmeUyarlayici : IBelgeNumaraSozlesmesi
{
    public async Task<string> SonrakiSatisNumarasiAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        int yil,
        CancellationToken iptal = default)
    {
        ArgumentNullException.ThrowIfNull(baglanti);
        ArgumentNullException.ThrowIfNull(islem);
        if (islem.Connection != baglanti)
        {
            throw new ArgumentException(
                "Islem baglantisi verilen baglantiyla ayni olmalidir.", nameof(islem));
        }

        return await BelgeNumaraUretici.UretAsync(
            (NpgsqlConnection)baglanti,
            (NpgsqlTransaction)islem,
            isletmeId,
            BelgeTuru.Satis,
            yil,
            iptal);
    }

    public async Task<string> SonrakiSiparisNumarasiAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        int yil,
        CancellationToken iptal = default)
    {
        ArgumentNullException.ThrowIfNull(baglanti);
        ArgumentNullException.ThrowIfNull(islem);
        if (islem.Connection != baglanti)
        {
            throw new ArgumentException(
                "Islem baglantisi verilen baglantiyla ayni olmalidir.", nameof(islem));
        }

        return await BelgeNumaraUretici.UretAsync(
            (NpgsqlConnection)baglanti,
            (NpgsqlTransaction)islem,
            isletmeId,
            BelgeTuru.Siparis,
            yil,
            iptal);
    }

    public async Task<string> SonrakiTahsilatNumarasiAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        int yil,
        CancellationToken iptal = default)
    {
        ArgumentNullException.ThrowIfNull(baglanti);
        ArgumentNullException.ThrowIfNull(islem);
        if (islem.Connection != baglanti)
        {
            throw new ArgumentException(
                "Islem baglantisi verilen baglantiyla ayni olmalidir.", nameof(islem));
        }

        return await BelgeNumaraUretici.UretAsync(
            (NpgsqlConnection)baglanti,
            (NpgsqlTransaction)islem,
            isletmeId,
            BelgeTuru.Tahsilat,
            yil,
            iptal);
    }

    public async Task<string> SonrakiDuzeltmeNumarasiAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        int yil,
        CancellationToken iptal = default)
    {
        ArgumentNullException.ThrowIfNull(baglanti);
        ArgumentNullException.ThrowIfNull(islem);
        if (islem.Connection != baglanti)
        {
            throw new ArgumentException(
                "Islem baglantisi verilen baglantiyla ayni olmalidir.", nameof(islem));
        }

        return await BelgeNumaraUretici.UretAsync(
            (NpgsqlConnection)baglanti,
            (NpgsqlTransaction)islem,
            isletmeId,
            BelgeTuru.Duzeltme,
            yil,
            iptal);
    }
}
