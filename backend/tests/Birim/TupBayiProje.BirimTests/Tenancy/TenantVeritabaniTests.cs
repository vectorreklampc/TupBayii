using TupBayiProje.Moduller.Tenancy.Domain;
using Xunit;

namespace TupBayiProje.BirimTests.Tenancy;

// TBP-69: TenantVeritabani.BaglantiYaz — Master DB kisitlarinin domain aynasi.
// Alanlar ya hep bos ya hep doludur; gecersiz girdi hicbir alani yazmaz.
public sealed class TenantVeritabaniTests
{
    [Fact]
    public void BaglantiYaz_GecerliGirdi_AlanlariVeTuretilenSecretReferansiYazar()
    {
        var veritabani = TenantVeritabani.Olustur(Guid.CreateVersion7());

        veritabani.BaglantiYaz("db.ornek.local", 5432, "tup_tenant_01", "tup_tenant");

        Assert.Equal("db.ornek.local", veritabani.Sunucu);
        Assert.Equal(5432, veritabani.Port);
        Assert.Equal("tup_tenant_01", veritabani.VeritabaniAdi);
        Assert.Equal("tup_tenant", veritabani.KullaniciAdi);
        Assert.Equal($"tenants/{veritabani.TenantId}/db", veritabani.SecretReferansi);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("sun\u0000ucu")]
    public void BaglantiYaz_GecersizSunucu_Reddeder(string sunucu)
    {
        var veritabani = TenantVeritabani.Olustur(Guid.CreateVersion7());

        var hata = Assert.Throws<ArgumentException>(
            () => veritabani.BaglantiYaz(sunucu, 5432, "tup_tenant_01", "tup_tenant"));

        Assert.Contains(TenantVeritabani.HataKoduBaglantiGecersiz, hata.Message);
        Assert.Null(veritabani.Sunucu);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(65536)]
    public void BaglantiYaz_GecersizPort_Reddeder(int port)
    {
        var veritabani = TenantVeritabani.Olustur(Guid.CreateVersion7());

        var hata = Assert.Throws<ArgumentOutOfRangeException>(
            () => veritabani.BaglantiYaz("db.ornek.local", port, "tup_tenant_01", "tup_tenant"));

        Assert.Contains(TenantVeritabani.HataKoduBaglantiGecersiz, hata.Message);
        Assert.Null(veritabani.Port);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Tup_Tenant")]
    [InlineData("1tup")]
    [InlineData("tup-tenant")]
    [InlineData("tup tenant")]
    public void BaglantiYaz_GecersizVeritabaniAdi_Reddeder(string veritabaniAdi)
    {
        var veritabani = TenantVeritabani.Olustur(Guid.CreateVersion7());

        var hata = Assert.Throws<ArgumentException>(
            () => veritabani.BaglantiYaz("db.ornek.local", 5432, veritabaniAdi, "tup_tenant"));

        Assert.Contains(TenantVeritabani.HataKoduBaglantiGecersiz, hata.Message);
        Assert.Null(veritabani.VeritabaniAdi);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Root")]
    [InlineData("9rol")]
    [InlineData("rol-adi")]
    public void BaglantiYaz_GecersizKullaniciAdi_Reddeder(string kullaniciAdi)
    {
        var veritabani = TenantVeritabani.Olustur(Guid.CreateVersion7());

        var hata = Assert.Throws<ArgumentException>(
            () => veritabani.BaglantiYaz("db.ornek.local", 5432, "tup_tenant_01", kullaniciAdi));

        Assert.Contains(TenantVeritabani.HataKoduBaglantiGecersiz, hata.Message);
        Assert.Null(veritabani.KullaniciAdi);
    }

    [Fact]
    public void BaglantiYaz_GecersizGirdi_HicbirAlanYazilmaz()
    {
        var veritabani = TenantVeritabani.Olustur(Guid.CreateVersion7());

        Assert.Throws<ArgumentException>(
            () => veritabani.BaglantiYaz("db.ornek.local", 5432, "GECERSIZ-AD", "tup_tenant"));

        Assert.Null(veritabani.Sunucu);
        Assert.Null(veritabani.Port);
        Assert.Null(veritabani.VeritabaniAdi);
        Assert.Null(veritabani.KullaniciAdi);
        Assert.Null(veritabani.SecretReferansi);
    }
}
