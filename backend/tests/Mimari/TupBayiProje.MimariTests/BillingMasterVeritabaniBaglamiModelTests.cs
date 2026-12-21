using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using TupBayiProje.Moduller.Billing.Altyapi;
using TupBayiProje.Moduller.Billing.Domain;
using Xunit;

namespace TupBayiProje.MimariTests;

// TBP-167: Billing modeli yalniz SOT-BIL-001 whitelist kayitlarini master
// semasinda esler; deneme/olay niyete Restrict FK ile bagli, tenant_id FK'siz.
public sealed class BillingMasterVeritabaniBaglamiModelTests
{
    private static readonly Type[] BeklenenEntityler =
    [
        typeof(OdemeDenemesi), typeof(OdemeNiyeti), typeof(OdemeSaglayiciOlayi),
    ];

    [Fact]
    public void ModeliDogrula_GercekBillingModeli_YalnizWhitelistEntityleriIleIhlalUretmez()
    {
        using var baglam = BaglamOlustur();

        Assert.Equal(
            BeklenenEntityler,
            baglam.Model.GetEntityTypes().Select(varlik => varlik.ClrType).OrderBy(tip => tip.Name, StringComparer.Ordinal));
        Assert.Empty(MasterVeritabaniBeyazListesi.ModeliDogrula(baglam.Model, BeklenenEntityler));
    }

    [Fact]
    public void Model_KimliklerUygulamaUretimlidir()
    {
        using var baglam = BaglamOlustur();

        foreach (var varlik in baglam.Model.GetEntityTypes())
        {
            Assert.Equal(ValueGenerated.Never, varlik.FindPrimaryKey()!.Properties.Single().ValueGenerated);
        }
    }

    [Fact]
    public void Model_FkSiniri_TenantIdFksizNiyetZinciriRestrict()
    {
        using var baglam = BaglamOlustur();

        // Niyet tenant_id tasir ama cross-module FK tanimlanmaz (Identity emsali).
        var niyet = baglam.Model.FindEntityType(typeof(OdemeNiyeti))!;
        Assert.Empty(niyet.GetForeignKeys());

        // Deneme -> Niyet Restrict.
        var denemeFk = Assert.Single(baglam.Model.FindEntityType(typeof(OdemeDenemesi))!.GetForeignKeys());
        Assert.Equal(typeof(OdemeNiyeti), denemeFk.PrincipalEntityType.ClrType);
        Assert.Equal(DeleteBehavior.Restrict, denemeFk.DeleteBehavior);

        // Olay -> Niyet Restrict (niyet_id nullable: SirasiBelirsiz karantina kaydi).
        var olayFk = Assert.Single(baglam.Model.FindEntityType(typeof(OdemeSaglayiciOlayi))!.GetForeignKeys());
        Assert.Equal(typeof(OdemeNiyeti), olayFk.PrincipalEntityType.ClrType);
        Assert.Equal(DeleteBehavior.Restrict, olayFk.DeleteBehavior);
    }

    [Fact]
    public void Migrationlar_BekleyenModelDegisikligiIcermez_YalnizBeklenenZinciriIcerir()
    {
        using var baglam = BaglamOlustur();

        Assert.False(baglam.Database.HasPendingModelChanges());
        Assert.Equal(
            [
                "20261220221606_BillingIlkSema",
                "20261221131830_BillingSaglayiciDenemeIndeksi",
                "20261221141948_BillingOlayDenemeReferansi",
                "20261221143340_BillingOlayNiyetBeyani",
            ],
            baglam.Database.GetMigrations());
    }

    private static BillingMasterVeritabaniBaglami BaglamOlustur() =>
        new(new DbContextOptionsBuilder<BillingMasterVeritabaniBaglami>().UseNpgsql().Options);
}
