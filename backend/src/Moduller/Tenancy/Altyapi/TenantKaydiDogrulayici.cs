using Microsoft.EntityFrameworkCore;
using TupBayiProje.Moduller.Tenancy.Domain;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Tenancy.Altyapi;

public sealed class TenantKaydiDogrulayici(MasterVeritabaniBaglami baglam) : ITenantKaydiDogrulayici
{
    public async Task<bool> TenantKaydiVarMiAsync(Guid tenantId, CancellationToken cancellationToken = default) =>
        tenantId != Guid.Empty
        && await baglam.Set<Tenant>().AsNoTracking().AnyAsync(tenant => tenant.Id == tenantId, cancellationToken);
}
