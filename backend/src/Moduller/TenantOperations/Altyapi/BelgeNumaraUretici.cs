using Microsoft.EntityFrameworkCore;
using Npgsql;
using TupBayiProje.Moduller.TenantOperations.Domain;

namespace TupBayiProje.Moduller.TenantOperations.Altyapi;

// TBP-91 / SOT sozlesmesi 2 madde: insan okunabilir belge numarasi yalniz
// Tenant Operations'in authoritative sozlugunden uretilir. Sayaç artimi
// INSERT ... ON CONFLICT DO UPDATE ... RETURNING ile atomiktir —
// check-then-act yoktur (Transaction/Concurrency standardi).
public sealed class BelgeNumaraUretici
{
    private readonly TenantOperationsTenantVeritabaniBaglami baglam;

    public BelgeNumaraUretici(TenantOperationsTenantVeritabaniBaglami baglam)
    {
        this.baglam = baglam ?? throw new ArgumentNullException(nameof(baglam));
    }

    public async Task<string> SonrakiNumaraAsync(
        Guid isletmeId, BelgeTuru turu, int yil, CancellationToken iptal = default)
    {
        var baglanti = (NpgsqlConnection)baglam.Database.GetDbConnection();
        var acildiMi = baglanti.State == System.Data.ConnectionState.Closed;
        if (acildiMi)
        {
            await baglanti.OpenAsync(iptal);
        }

        try
        {
            return await UretAsync(baglanti, null, isletmeId, turu, yil, iptal);
        }
        finally
        {
            if (acildiMi)
            {
                await baglanti.CloseAsync();
            }
        }
    }

    // Sayaç cekirdegi — cagiranin baglantisi (ve varsa transaction'i)
    // uzerinde calisir; baglanti zaten acik kabul edilir.
    internal static async Task<string> UretAsync(
        NpgsqlConnection baglanti,
        NpgsqlTransaction? islem,
        Guid isletmeId,
        BelgeTuru turu,
        int yil,
        CancellationToken iptal = default)
    {
        if (isletmeId == Guid.Empty)
        {
            throw new ArgumentException("Isletme kimligi bos olamaz.", nameof(isletmeId));
        }

        if (yil < 1 || yil > 9999)
        {
            throw new ArgumentOutOfRangeException(nameof(yil), yil, "Yil 1..9999 olmalidir.");
        }

        var onek = turu.Onek();
        await using var komut = new NpgsqlCommand(
            "INSERT INTO tup.belge_numara_sayaci (id, isletme_id, turu, yil, son_sira, olusturma_zamani) " +
            "VALUES ($1, $2, $3, $4, 1, now()) " +
            "ON CONFLICT (isletme_id, turu, yil) " +
            "DO UPDATE SET son_sira = tup.belge_numara_sayaci.son_sira + 1 " +
            "RETURNING son_sira",
            baglanti,
            islem)
        {
            Parameters =
            {
                new NpgsqlParameter<Guid> { TypedValue = Guid.CreateVersion7() },
                new NpgsqlParameter<Guid> { TypedValue = isletmeId },
                new NpgsqlParameter<string> { TypedValue = onek },
                new NpgsqlParameter<int> { TypedValue = yil },
            },
        };
        var sonSira = (long)(await komut.ExecuteScalarAsync(iptal))!;
        return BelgeNumaraSayaci.NumaraMetni(turu, yil, sonSira);
    }
}
