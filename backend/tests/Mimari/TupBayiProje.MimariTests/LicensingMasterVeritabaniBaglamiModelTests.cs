using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using TupBayiProje.Moduller.Licensing.Altyapi;
using TupBayiProje.Moduller.Licensing.Domain;
using Xunit;

namespace TupBayiProje.MimariTests;

// TBP-167: Licensing modeli yalniz SOT-LIC-001/SOT-DEV-001 whitelist kayitlarini
// master semasinda esler; modul ici zincir Restrict, tenant_id FK'siz kalir.
public sealed class LicensingMasterVeritabaniBaglamiModelTests
{
    private static readonly Type[] BeklenenEntityler =
    [
        typeof(Abonelik), typeof(Cihaz), typeof(Lisans),
    ];

    [Fact]
    public void ModeliDogrula_GercekLicensingModeli_YalnizWhitelistEntityleriIleIhlalUretmez()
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
    public void Model_FkSiniri_TenantIdFksizModulIciZincirRestrict()
    {
        using var baglam = BaglamOlustur();

        // Abonelik tenant_id tasir ama cross-module FK tanimlanmaz (Identity emsali).
        var abonelik = baglam.Model.FindEntityType(typeof(Abonelik))!;
        Assert.Empty(abonelik.GetForeignKeys());

        // Lisans -> Abonelik Restrict.
        var lisansFk = Assert.Single(baglam.Model.FindEntityType(typeof(Lisans))!.GetForeignKeys());
        Assert.Equal(typeof(Abonelik), lisansFk.PrincipalEntityType.ClrType);
        Assert.Equal(DeleteBehavior.Restrict, lisansFk.DeleteBehavior);

        // Cihaz -> Lisans Restrict; tenant_id yine FK'siz.
        var cihazFk = Assert.Single(baglam.Model.FindEntityType(typeof(Cihaz))!.GetForeignKeys());
        Assert.Equal(typeof(Lisans), cihazFk.PrincipalEntityType.ClrType);
        Assert.Equal(DeleteBehavior.Restrict, cihazFk.DeleteBehavior);
    }

    [Fact]
    public void Migrationlar_BekleyenModelDegisikligiIcermez_YalnizBeklenenZinciriIcerir()
    {
        using var baglam = BaglamOlustur();

        Assert.False(baglam.Database.HasPendingModelChanges());
        Assert.Equal(
            [
                "20261220220141_LicensingIlkSema",
            ],
            baglam.Database.GetMigrations());
    }

    private static LicensingMasterVeritabaniBaglami BaglamOlustur() =>
        new(new DbContextOptionsBuilder<LicensingMasterVeritabaniBaglami>().UseNpgsql().Options);
}
