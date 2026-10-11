using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace TupBayiProje.Moduller.Identity.Altyapi;

internal sealed class IdentityMasterVeritabaniBaglamiTasarimFabrikasi
    : IDesignTimeDbContextFactory<IdentityMasterVeritabaniBaglami>
{
    public IdentityMasterVeritabaniBaglami CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<IdentityMasterVeritabaniBaglami>().UseNpgsql().Options);
}
