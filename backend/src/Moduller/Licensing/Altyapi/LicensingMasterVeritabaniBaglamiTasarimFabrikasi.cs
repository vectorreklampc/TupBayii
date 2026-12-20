using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace TupBayiProje.Moduller.Licensing.Altyapi;

internal sealed class LicensingMasterVeritabaniBaglamiTasarimFabrikasi
    : IDesignTimeDbContextFactory<LicensingMasterVeritabaniBaglami>
{
    public LicensingMasterVeritabaniBaglami CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<LicensingMasterVeritabaniBaglami>().UseNpgsql().Options);
}
