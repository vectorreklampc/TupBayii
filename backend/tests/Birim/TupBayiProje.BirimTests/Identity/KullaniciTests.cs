using TupBayiProje.Moduller.Identity.Domain;
using Xunit;

namespace TupBayiProje.BirimTests.Identity;

public sealed class KullaniciTests
{
    private const string Parola = "dogru-at-pil-zimba";

    [Fact]
    public void Olustur_TenantBaginiVeYalnizParolaOzetiniTutar()
    {
        var tenantId = Guid.CreateVersion7();

        var kullanici = Kullanici.Olustur(tenantId, "  Bayi.Yonetici ", Parola);

        Assert.Equal(7, kullanici.Id.Version);
        Assert.Equal(tenantId, kullanici.TenantId);
        Assert.Equal("bayi.yonetici", kullanici.KullaniciAdi);
        Assert.DoesNotContain(Parola, kullanici.ParolaOzeti, StringComparison.Ordinal);
        Assert.True(kullanici.ParolaDogrula(Parola));
        Assert.False(kullanici.ParolaDogrula("yanlis-parola-deneme"));
    }

    [Fact]
    public void Olustur_BosTenant_Reddeder()
    {
        Assert.Throws<ArgumentException>(() => Kullanici.Olustur(Guid.Empty, "bayi", Parola));
    }

    [Theory]
    [InlineData("")]
    [InlineData("ab")]
    [InlineData("bayi yonetici")]
    [InlineData("bayı")]
    [InlineData("bayi@ornek")]
    public void Olustur_GecersizKullaniciAdi_Reddeder(string kullaniciAdi)
    {
        Assert.Throws<ArgumentException>(() => Kullanici.Olustur(Guid.CreateVersion7(), kullaniciAdi, Parola));
    }

    [Fact]
    public void Olustur_AzamiUzunlukUstuKullaniciAdi_Reddeder()
    {
        Assert.Throws<ArgumentException>(() => Kullanici.Olustur(Guid.CreateVersion7(), new string('a', 65), Parola));
    }
}
