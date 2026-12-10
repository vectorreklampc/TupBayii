using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using TupBayiProje.Moduller.Identity.Altyapi;
using TupBayiProje.Moduller.Identity.Domain;
using Xunit;

namespace TupBayiProje.MimariTests;

// TBP-249: Identity modeli yalniz SOT-IDN-001 whitelist kayitlarini master semasinda esler.
public sealed class IdentityMasterVeritabaniBaglamiModelTests
{
    [Fact]
    public void ModeliDogrula_GercekIdentityModeli_YalnizKullaniciVeOturumIleIhlalUretmez()
    {
        using var baglam = BaglamOlustur();

        Assert.Equal(
            [typeof(Kullanici), typeof(KullaniciOturumu)],
            baglam.Model.GetEntityTypes().Select(varlik => varlik.ClrType).OrderBy(tip => tip.Name, StringComparer.Ordinal));
        Assert.Empty(MasterVeritabaniBeyazListesi.ModeliDogrula(baglam.Model, [typeof(Kullanici), typeof(KullaniciOturumu)]));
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
    }

    [Fact]
    public void Migrationlar_BekleyenModelDegisikligiIcermez_YalnizBeklenenZinciriIcerir()
    {
        using var baglam = BaglamOlustur();

        Assert.False(baglam.Database.HasPendingModelChanges());
        Assert.Equal(
            ["20261011113507_IdentityIlkSema", "20261011115028_IdentityGirisKilidi"],
            baglam.Database.GetMigrations());
    }

    private static IdentityMasterVeritabaniBaglami BaglamOlustur() =>
        new(new DbContextOptionsBuilder<IdentityMasterVeritabaniBaglami>().UseNpgsql().Options);
}
