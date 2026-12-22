using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using TupBayiProje.Moduller.Cylinders.Domain;
using TupBayiProje.Moduller.Cylinders.Sozlesmeler;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Cylinders.Altyapi;

// TBP-182 / SOT-CYL-003: IMusteriEmanetOzetSozlesmesi implementasyonu.
// Aktif emanet kayitlarini okur; yalniz okur, state degistirmez.
public sealed class MusteriEmanetOzetUyarlayici(DogrulanmisTenantBaglami tenantBaglami)
    : IMusteriEmanetOzetSozlesmesi
{
    private readonly DogrulanmisTenantBaglami tenantBaglami =
        tenantBaglami ?? throw new ArgumentNullException(nameof(tenantBaglami));

    public async Task<IReadOnlyList<EmanetSatiri>> ListeAsync(
        DbConnection baglanti,
        Guid isletmeId,
        CancellationToken iptal = default)
    {
        ArgumentNullException.ThrowIfNull(baglanti);
        await using var baglam = BaglamKur(baglanti);

        return await baglam.MusteriTupEmanetleri.AsNoTracking()
            .Where(emanet => emanet.IsletmeId == isletmeId &&
                             emanet.Durum == EmanetDurumu.Aktif)
            .Select(emanet => new EmanetSatiri(
                emanet.MusteriId, emanet.TupTuruId, emanet.DepozitoBirimTutari))
            .ToListAsync(iptal);
    }

    private CylindersTenantVeritabaniBaglami BaglamKur(DbConnection baglanti)
    {
        var secenekler = new DbContextOptionsBuilder<CylindersTenantVeritabaniBaglami>()
            .UseNpgsql(baglanti)
            .Options;
        return new CylindersTenantVeritabaniBaglami(secenekler, tenantBaglami);
    }
}
