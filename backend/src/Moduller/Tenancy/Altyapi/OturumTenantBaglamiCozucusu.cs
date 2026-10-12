using Microsoft.EntityFrameworkCore;
using TupBayiProje.Moduller.Identity.Sozlesmeler;
using TupBayiProje.Moduller.Tenancy.Domain;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Tenancy.Altyapi;

// Kimlik dogrulama sonrasinda tenant baglamini yalniz Master kaydindan uretir.
// Istemciden gelen tenant id veya connection string bu sinira hic girmez.
public sealed class OturumTenantBaglamiCozucusu(MasterVeritabaniBaglami baglam)
{
    public async Task<DogrulanmisTenantBaglami?> CozAsync(
        DogrulanmisOturum oturum,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(oturum);

        var tenant = await baglam.Set<Tenant>()
            .AsNoTracking()
            .SingleOrDefaultAsync(kayit => kayit.Id == oturum.TenantId, cancellationToken);

        return tenant is null ? null : new DogrulanmisTenantBaglami(tenant.Id);
    }
}
