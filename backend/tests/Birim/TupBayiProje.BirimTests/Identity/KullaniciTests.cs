using TupBayiProje.Moduller.Identity.Domain;
using Xunit;

namespace TupBayiProje.BirimTests.Identity;

public sealed class KullaniciTests
{
    private const string Parola = "dogru-at-pil-zimba";
    private const string YeniParola = "yeni-at-pil-zimba";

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

    [Fact]
    public void ParolaDegistir_OzetiDondururVeKilidiSifirlar()
    {
        var kullanici = Kullanici.Olustur(Guid.CreateVersion7(), "bayi", Parola);
        typeof(Kullanici).GetProperty(nameof(Kullanici.BasarisizGirisSayisi))!
            .SetValue(kullanici, 3);
        typeof(Kullanici).GetProperty(nameof(Kullanici.GirisKilidiBitisZamani))!
            .SetValue(kullanici, DateTimeOffset.UtcNow.AddMinutes(5));
        var eskiOzet = kullanici.ParolaOzeti;

        kullanici.ParolaDegistir(YeniParola);

        Assert.NotEqual(eskiOzet, kullanici.ParolaOzeti);
        Assert.False(kullanici.ParolaDogrula(Parola));
        Assert.True(kullanici.ParolaDogrula(YeniParola));
        Assert.Equal(0, kullanici.BasarisizGirisSayisi);
        Assert.Null(kullanici.GirisKilidiBitisZamani);
    }

    [Theory]
    [InlineData(11)]
    [InlineData(257)]
    public void ParolaDegistir_SozlesmeDisiUzunluk_Reddeder(int uzunluk)
    {
        var kullanici = Kullanici.Olustur(Guid.CreateVersion7(), "bayi", Parola);
        var eskiOzet = kullanici.ParolaOzeti;

        Assert.Throws<ArgumentException>(() => kullanici.ParolaDegistir(new string('a', uzunluk)));

        Assert.Equal(eskiOzet, kullanici.ParolaOzeti);
    }

    [Fact]
    public void Pasiflestir_IlkZamaniKorur()
    {
        var kullanici = Kullanici.Olustur(Guid.CreateVersion7(), "bayi", Parola);
        var ilk = new DateTimeOffset(2026, 10, 11, 12, 0, 0, TimeSpan.Zero);

        kullanici.Pasiflestir(ilk);
        kullanici.Pasiflestir(ilk.AddDays(1));

        Assert.Equal(ilk, kullanici.PasiflestirmeZamani);
    }
}
