using TupBayiProje.Moduller.Sync.Domain;
using TupBayiProje.Moduller.Sync.Sozlesmeler;

namespace TupBayiProje.Moduller.Sync.Altyapi;

// Sozlesme §8: cihaz kayit dogrulamasinin sahibi — kayit idempotent
// (kayitli aktif cihaz icin no-op); pasiflestirme tek yonludur,
// yeniden kayit pasif cihazi canlandirmaz (revoke kaniti korunur).
public sealed class SenkronCihazYoneticisi(
    SyncTenantVeritabaniBaglami baglam,
    TimeProvider zaman) : ISenkronCihazSozlesmesi
{
    public async Task CihazKaydetAsync(Guid cihazId, CancellationToken iptal = default)
    {
        var kayit = await baglam.SenkronCihazlar
            .FindAsync([cihazId], iptal)
            .ConfigureAwait(false);
        if (kayit is not null)
        {
            return; // idempotent — aktif kayit no-op, pasif kayit canlanmaz
        }

        baglam.SenkronCihazlar.Add(new SenkronCihaz(cihazId, zaman.GetUtcNow()));
        await baglam.SaveChangesAsync(iptal).ConfigureAwait(false);
    }

    public async Task CihazPasiflestirAsync(Guid cihazId, CancellationToken iptal = default)
    {
        var kayit = await baglam.SenkronCihazlar
            .FindAsync([cihazId], iptal)
            .ConfigureAwait(false);
        if (kayit is null || !kayit.Aktif)
        {
            return; // idempotent revoke — kayit yoksa veya zaten pasifse no-op
        }

        kayit.Pasiflestir();
        await baglam.SaveChangesAsync(iptal).ConfigureAwait(false);
    }
}
