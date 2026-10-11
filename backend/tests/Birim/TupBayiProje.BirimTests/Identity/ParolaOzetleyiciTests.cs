using TupBayiProje.Moduller.Identity.Domain;
using Xunit;

namespace TupBayiProje.BirimTests.Identity;

public sealed class ParolaOzetleyiciTests
{
    private const string Parola = "dogru-at-pil-zimba";

    [Fact]
    public void Ozetle_DuzParolayiIcermeyenTuzluBicimUretir()
    {
        var ozet = ParolaOzetleyici.Ozetle(Parola);

        Assert.StartsWith("pbkdf2-sha512$210000$", ozet, StringComparison.Ordinal);
        Assert.DoesNotContain(Parola, ozet, StringComparison.Ordinal);
        Assert.Equal(4, ozet.Split('$').Length);
    }

    [Fact]
    public void Ozetle_AyniParola_HerSeferindeFarkliTuzKullanir()
    {
        Assert.NotEqual(ParolaOzetleyici.Ozetle(Parola), ParolaOzetleyici.Ozetle(Parola));
    }

    [Fact]
    public void Dogrula_DogruParola_KabulEder()
    {
        Assert.True(ParolaOzetleyici.Dogrula(Parola, ParolaOzetleyici.Ozetle(Parola)));
    }

    [Fact]
    public void Dogrula_YanlisParola_Reddeder()
    {
        Assert.False(ParolaOzetleyici.Dogrula(Parola + "x", ParolaOzetleyici.Ozetle(Parola)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("duz-parola")]
    [InlineData("pbkdf2-sha512$210000$tuz")]
    [InlineData("pbkdf2-sha256$210000$AAAAAAAAAAAAAAAAAAAAAA==$AAAA")]
    [InlineData("pbkdf2-sha512$abc$AAAAAAAAAAAAAAAAAAAAAA==$AAAA")]
    [InlineData("pbkdf2-sha512$210000$%%%$%%%")]
    [InlineData("pbkdf2-sha512$210000$AAAA$AAAA")]
    public void Dogrula_BozukOzet_FailClosedReddeder(string ozet)
    {
        Assert.False(ParolaOzetleyici.Dogrula(Parola, ozet));
    }

    [Fact]
    public void Dogrula_DusukYinelemeliOzet_DogruParolaylaBileReddeder()
    {
        var parcalar = ParolaOzetleyici.Ozetle(Parola).Split('$');
        var dusurulmus = string.Join('$', parcalar[0], "1000", parcalar[2], parcalar[3]);

        Assert.False(ParolaOzetleyici.Dogrula(Parola, dusurulmus));
    }

    [Theory]
    [InlineData("")]
    [InlineData("kisa-parola")]
    public void Ozetle_PolitikaAltiParola_Reddeder(string parola)
    {
        Assert.Throws<ArgumentException>(() => ParolaOzetleyici.Ozetle(parola));
    }

    [Fact]
    public void Ozetle_AzamiUzunlukUstuParola_Reddeder()
    {
        Assert.Throws<ArgumentException>(() => ParolaOzetleyici.Ozetle(new string('a', 257)));
    }

    [Fact]
    public void Dogrula_AzamiUzunlukUstuParola_HesaplamadanReddeder()
    {
        Assert.False(ParolaOzetleyici.Dogrula(new string('a', 257), ParolaOzetleyici.Ozetle(Parola)));
    }
}
