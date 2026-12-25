using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using TupBayiProje.Moduller.Fleet.Sozlesmeler;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Fleet.Altyapi;

// TBP-184 / SOT-FLT-001: IAracRaporSozlesmesi implementasyonu. Yalniz
// okur — cagiranin baglantisi uzerinde kendi baglamini kurar,
// transaction istemez; arac state'i degistirilemez.
public sealed class AracRaporUyarlayici(DogrulanmisTenantBaglami tenantBaglami)
    : IAracRaporSozlesmesi
{
    private readonly DogrulanmisTenantBaglami tenantBaglami =
        tenantBaglami ?? throw new ArgumentNullException(nameof(tenantBaglami));

    public async Task<AracRaporSonucu> ListeAsync(
        DbConnection baglanti,
        Guid isletmeId,
        CancellationToken iptal = default)
    {
        ArgumentNullException.ThrowIfNull(baglanti);
        var secenekler = new DbContextOptionsBuilder<FleetTenantVeritabaniBaglami>()
            .UseNpgsql(baglanti)
            .Options;
        await using var baglam = new FleetTenantVeritabaniBaglami(secenekler, tenantBaglami);

        var araclar = await baglam.Araclar.AsNoTracking()
            .Where(a => a.IsletmeId == isletmeId)
            .OrderBy(a => a.Plaka)
            .Select(a => new AracRaporSatiri(
                a.Id, a.Plaka, a.KapasiteKg, a.PasiflestirmeZamani == null))
            .ToListAsync(iptal);

        var kaynakVersiyon = await baglam.Araclar.AsNoTracking()
            .Where(a => a.IsletmeId == isletmeId)
            .MaxAsync(a => (DateTimeOffset?)a.GuncellemeZamani, iptal);

        return new AracRaporSonucu(araclar, kaynakVersiyon);
    }
}
