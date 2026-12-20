using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace TupBayiProje.Moduller.Billing.Altyapi;

internal sealed class BillingMasterVeritabaniBaglamiTasarimFabrikasi
    : IDesignTimeDbContextFactory<BillingMasterVeritabaniBaglami>
{
    public BillingMasterVeritabaniBaglami CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<BillingMasterVeritabaniBaglami>().UseNpgsql().Options);
}
