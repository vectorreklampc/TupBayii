using TupBayiProje.Moduller.Identity.Domain;
using Xunit;

namespace TupBayiProje.BirimTests.Identity;

public sealed class SaaSOperatoruTests
{
    private const string Parola = "dogru-at-pil-zimba";
    private const string YeniParola = "yeni-at-pil-zimba";

    [Fact]
    public void Olustur_TenantBagiTasimazVeYalnizParolaOzetiniTutar()
    {
        var operatoru = SaaSOperatoru.Olustur("  SaaS.Operator ", Parola);

        Assert.Equal(7, operatoru.Id.Version);
        Assert.Equal("saas.operator", operatoru.KullaniciAdi);
        Assert.DoesNotContain(Parola, operatoru.ParolaOzeti, StringComparison.Ordinal);
        Assert.True(operatoru.ParolaDogrula(Parola));
        Assert.False(operatoru.ParolaDogrula("yanlis-parola-deneme"));
        Assert.Null(operatoru.PasiflestirmeZamani);
    }

    [Theory]
    [InlineData("")]
    [InlineData("ab")]
    [InlineData("saas operator")]
    [InlineData("operatör")]
    public void Olustur_GecersizKullaniciAdi_Reddeder(string kullaniciAdi)
    {
        Assert.Throws<ArgumentException>(() => SaaSOperatoru.Olustur(kullaniciAdi, Parola));
    }

    [Fact]
    public void ParolaDegistir_OzetiDondururVeKilidiSifirlar()
    {
        var operatoru = SaaSOperatoru.Olustur("operator", Parola);
        typeof(SaaSOperatoru).GetProperty(nameof(SaaSOperatoru.BasarisizGirisSayisi))!
            .SetValue(operatoru, 3);
        typeof(SaaSOperatoru).GetProperty(nameof(SaaSOperatoru.GirisKilidiBitisZamani))!
            .SetValue(operatoru, DateTimeOffset.UtcNow.AddMinutes(5));

        operatoru.ParolaDegistir(YeniParola);

        Assert.Equal(0, operatoru.BasarisizGirisSayisi);
        Assert.Null(operatoru.GirisKilidiBitisZamani);
        Assert.True(operatoru.ParolaDogrula(YeniParola));
        Assert.False(operatoru.ParolaDogrula(Parola));
    }

    [Fact]
    public void Pasiflestir_IlkZamaniKorur()
    {
        var operatoru = SaaSOperatoru.Olustur("operator", Parola);
        var ilk = new DateTimeOffset(2026, 10, 11, 12, 0, 0, TimeSpan.Zero);

        operatoru.Pasiflestir(ilk);
        operatoru.Pasiflestir(ilk.AddDays(1));

        Assert.Equal(ilk, operatoru.PasiflestirmeZamani);
    }
}
