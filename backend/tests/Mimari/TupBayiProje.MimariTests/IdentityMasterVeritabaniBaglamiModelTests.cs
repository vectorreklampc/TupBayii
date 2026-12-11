using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using TupBayiProje.Moduller.Identity.Altyapi;
using TupBayiProje.Moduller.Identity.Domain;
using Xunit;

namespace TupBayiProje.MimariTests;

// TBP-249 + TBP-77: Identity modeli yalniz SOT-IDN-001 whitelist kayitlarini master semasinda esler.
public sealed class IdentityMasterVeritabaniBaglamiModelTests
{
    private static readonly Type[] BeklenenEntityler =
    [
        typeof(Kullanici), typeof(KullaniciOturumu), typeof(SaaSOperatoru), typeof(SaaSOperatoruOturumu),
    ];

    [Fact]
    public void ModeliDogrula_GercekIdentityModeli_YalnizWhitelistEntityleriIleIhlalUretmez()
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
    public void Model_KullaniciTenantBagiTenancyyeFkTasimaz_OturumYalnizKullaniciyaRestrictFkTasir()
    {
        using var baglam = BaglamOlustur();

        Assert.Empty(baglam.Model.FindEntityType(typeof(Kullanici))!.GetForeignKeys());
        var fk = Assert.Single(baglam.Model.FindEntityType(typeof(KullaniciOturumu))!.GetForeignKeys());
        Assert.Equal(typeof(Kullanici), fk.PrincipalEntityType.ClrType);
        Assert.Equal(DeleteBehavior.Restrict, fk.DeleteBehavior);

        // Operator kimligi tenant baglami uretmez; modelde tenant alani tasiyan hicbir operator entity'si yoktur.
        var operatoru = baglam.Model.FindEntityType(typeof(SaaSOperatoru))!;
        Assert.Empty(operatoru.GetForeignKeys());
        Assert.DoesNotContain(operatoru.GetProperties(), p => p.Name.Contains("Tenant"));
        var operatorFk = Assert.Single(baglam.Model.FindEntityType(typeof(SaaSOperatoruOturumu))!.GetForeignKeys());
        Assert.Equal(typeof(SaaSOperatoru), operatorFk.PrincipalEntityType.ClrType);
        Assert.Equal(DeleteBehavior.Restrict, operatorFk.DeleteBehavior);
    }

    [Fact]
    public void Migrationlar_BekleyenModelDegisikligiIcermez_YalnizBeklenenZinciriIcerir()
    {
        using var baglam = BaglamOlustur();

        Assert.False(baglam.Database.HasPendingModelChanges());
        Assert.Equal(
            [
                "20261011113507_IdentityIlkSema",
                "20261011115028_IdentityGirisKilidi",
                "20261211092333_IdentitySaaSOperatoru",
                "20261211094932_IdentityKullaniciPasiflestirme",
            ],
            baglam.Database.GetMigrations());
    }

    private static IdentityMasterVeritabaniBaglami BaglamOlustur() =>
        new(new DbContextOptionsBuilder<IdentityMasterVeritabaniBaglami>().UseNpgsql().Options);
}
