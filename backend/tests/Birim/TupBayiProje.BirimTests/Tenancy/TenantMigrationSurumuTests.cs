using TupBayiProje.Moduller.Tenancy.Domain;
using Xunit;

namespace TupBayiProje.BirimTests.Tenancy;

// TBP-66 / ADR-016: registry forward-only'dir; gecersiz surum kimligi ve geriye yazim
// state birakmadan kararli hata koduyla reddedilir.
public sealed class TenantMigrationSurumuTests
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 11, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Olustur_GecerliGirdi_SurumuKaydederVeUuidV7Tasir()
    {
        var tenantId = Guid.CreateVersion7();

        var surum = TenantMigrationSurumu.Olustur(tenantId, "20261211000000_Taban", Simdi);

        Assert.Equal(tenantId, surum.TenantId);
        Assert.Equal("20261211000000_Taban", surum.SurumId);
        Assert.Equal(Simdi, surum.OlusturmaZamani);
        Assert.Equal(Simdi, surum.GuncellemeZamani);
        Assert.Equal(7, surum.Id.Version);
    }

    [Fact]
    public void Olustur_BosTenant_Reddeder()
    {
        Assert.Throws<ArgumentException>(() =>
            TenantMigrationSurumu.Olustur(Guid.Empty, "20261211000000_Taban", Simdi));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Olustur_GecersizSurumId_Reddeder(string? surumId)
    {
        Assert.ThrowsAny<ArgumentException>(() =>
            TenantMigrationSurumu.Olustur(Guid.CreateVersion7(), surumId!, Simdi));
    }

    [Fact]
    public void Olustur_UzunSurumId_Reddeder()
    {
        var uzun = new string('X', TenantMigrationSurumu.MaxSurumIdUzunlugu + 1);

        Assert.ThrowsAny<ArgumentException>(() =>
            TenantMigrationSurumu.Olustur(Guid.CreateVersion7(), uzun, Simdi));
    }

    // Kanonik EF migration kimligi (yyyyMMddHHmmss_Ad) disi bicimler ordinal karsilastirmayi
    // anlamsiz kilar; tamami olusturma ve yukseltme sinirinda reddedilir.
    [Theory]
    [InlineData("Taban")]                    // on ek yok
    [InlineData("2026_Surum")]               // kisa zaman damgasi
    [InlineData("2026121100000X_Ad")]        // rakam disi on ek
    [InlineData("20261211000000_")]          // ad kismi bos
    [InlineData("20261211000000_9Ile")]      // ad rakamla basliyor
    [InlineData("20261211000000_Ad Soyad")]  // ad bosluk iceriyor
    public void SurumId_BicimDisiKimlik_OlusturVeYukseltReddeder(string surumId)
    {
        Assert.ThrowsAny<ArgumentException>(() =>
            TenantMigrationSurumu.Olustur(Guid.CreateVersion7(), surumId, Simdi));

        var surum = TenantMigrationSurumu.Olustur(Guid.CreateVersion7(), "20261211000000_Taban", Simdi);
        Assert.ThrowsAny<ArgumentException>(() => surum.SurumYukselt(surumId, Simdi));
        Assert.Equal("20261211000000_Taban", surum.SurumId);
    }

    [Fact]
    public void SurumYukselt_IleriSurum_KaydederVeZamaniGunceller()
    {
        var surum = TenantMigrationSurumu.Olustur(Guid.CreateVersion7(), "20261211000000_Taban", Simdi);
        var sonra = Simdi.AddMinutes(5);

        surum.SurumYukselt("20261211010000_IsletmeTablolari", sonra);

        Assert.Equal("20261211010000_IsletmeTablolari", surum.SurumId);
        Assert.Equal(sonra, surum.GuncellemeZamani);
        Assert.Equal(Simdi, surum.OlusturmaZamani);
    }

    [Theory]
    [InlineData("20261211000000_Taban")]      // ayni surum
    [InlineData("20261210000000_EskiSurum")]  // geriye surum
    public void SurumYukselt_AyniVeyaGeriSurum_StateBirakmadanReddeder(string yeniSurumId)
    {
        var surum = TenantMigrationSurumu.Olustur(Guid.CreateVersion7(), "20261211000000_Taban", Simdi);

        var hata = Assert.Throws<InvalidOperationException>(() => surum.SurumYukselt(yeniSurumId, Simdi));
        Assert.Contains(TenantMigrationSurumu.HataKoduSurumGeri, hata.Message, StringComparison.Ordinal);
        Assert.Equal("20261211000000_Taban", surum.SurumId);
        Assert.Equal(Simdi, surum.GuncellemeZamani);
    }

    [Fact]
    public void SurumYukselt_GecersizVeUzunSurumId_Reddeder()
    {
        var surum = TenantMigrationSurumu.Olustur(Guid.CreateVersion7(), "20261211000000_Taban", Simdi);

        Assert.ThrowsAny<ArgumentException>(() => surum.SurumYukselt(" ", Simdi));
        Assert.ThrowsAny<ArgumentException>(() =>
            surum.SurumYukselt(new string('9', TenantMigrationSurumu.MaxSurumIdUzunlugu + 1), Simdi));
        Assert.Equal("20261211000000_Taban", surum.SurumId);
    }
}
