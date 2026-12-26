using TupBayiProje.Moduller.Accounting.Altyapi;
using TupBayiProje.Moduller.Customers.Altyapi;
using TupBayiProje.Moduller.Cylinders.Altyapi;
using TupBayiProje.Moduller.Delivery.Altyapi;
using TupBayiProje.Moduller.Fleet.Altyapi;
using TupBayiProje.Moduller.Inventory.Altyapi;
using TupBayiProje.Moduller.Notifications.Altyapi;
using TupBayiProje.Moduller.Orders.Altyapi;
using TupBayiProje.Moduller.Pricing.Altyapi;
using TupBayiProje.Moduller.Sales.Altyapi;
using TupBayiProje.Moduller.Sync.Altyapi;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;
using TupBayiProje.Moduller.TenantOperations.Altyapi;

namespace TupBayiProje.Api;

// TBP-187: tenant migration katalogunun tek tanimi. SqlTenantMigrationUygulayici'nin
// fiziksel adim listesi ile provisioning worker'in "guncel hedef surum" hesabi ayni
// kaynaktan beslenir; iki liste tanimlanamaz.
internal static class TenantMigrationKatalogu
{
    private static readonly TenantMigrationAdimi[] Adimlar =
    [.. TenantOperationsMigrationAdimlari.Adimlar,
       .. CustomersMigrationAdimlari.Adimlar,
       .. PricingMigrationAdimlari.Adimlar,
       .. AccountingMigrationAdimlari.Adimlar,
       .. CylindersMigrationAdimlari.Adimlar,
       .. InventoryMigrationAdimlari.Adimlar,
       .. SalesMigrationAdimlari.Adimlar,
       .. FleetMigrationAdimlari.Adimlar,
       .. DeliveryMigrationAdimlari.Adimlar,
       .. OrdersMigrationAdimlari.Adimlar,
       .. SyncMigrationAdimlari.Adimlar,
       .. NotificationsMigrationAdimlari.Adimlar];

    internal static readonly ITenantMigrationUygulayici Uygulayici =
        new SqlTenantMigrationUygulayici(Adimlar);

    // SurumId formati yyyyMMddHHmmss_Ad oldugundan ordinal karsilastirma
    // kronolojik sirayla aynidir.
    internal static readonly string EnSonSurumId = Adimlar
        .Select(adim => adim.SurumId)
        .Max(StringComparer.Ordinal)
        ?? throw new InvalidOperationException("Tenant migration katalogu bos.");
}
