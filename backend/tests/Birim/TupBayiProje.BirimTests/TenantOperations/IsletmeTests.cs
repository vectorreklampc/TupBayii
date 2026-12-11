using TupBayiProje.Moduller.TenantOperations.Domain;
using Xunit;

namespace TupBayiProje.BirimTests.TenantOperations;

// TBP-86 / SOT-OPS-001: isletme profili domain kurallari.
public sealed class IsletmeTests
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 12, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Olustur_GecerliUnvan_V7KimlikVeZamanlariAtar()
    {
        var isletme = Isletme.Olustur("  Deneme Tup Bayii  ", Simdi);

        Assert.NotEqual(Guid.Empty, isletme.Id);
        Assert.Equal(7, isletme.Id.Version);
        Assert.Equal("Deneme Tup Bayii", isletme.Unvan);
        Assert.Null(isletme.VergiNumarasi);
        Assert.Equal(Simdi, isletme.OlusturmaZamani);
        Assert.Equal(Simdi, isletme.GuncellemeZamani);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Olustur_BosUnvan_Reddeder(string unvan) =>
        Assert.Throws<ArgumentException>(() => Isletme.Olustur(unvan, Simdi));

    [Fact]
    public void Olustur_AzamiUzunlukAsimi_Reddeder() =>
        Assert.Throws<ArgumentException>(() => Isletme.Olustur(new string('a', 201), Simdi));

    [Fact]
    public void Guncelle_UnvanVeVergiNumarasi_GuncellemeZamaniniIlerletir()
    {
        var isletme = Isletme.Olustur("Eski Unvan", Simdi);
        var sonra = Simdi.AddMinutes(5);

        isletme.Guncelle("Yeni Unvan", "1234567890", sonra);

        Assert.Equal("Yeni Unvan", isletme.Unvan);
        Assert.Equal("1234567890", isletme.VergiNumarasi);
        Assert.Equal(Simdi, isletme.OlusturmaZamani);
        Assert.Equal(sonra, isletme.GuncellemeZamani);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Guncelle_BosVergiNumarasi_NullYazar(string? vergiNumarasi)
    {
        var isletme = Isletme.Olustur("Unvan", Simdi);
        isletme.Guncelle("Unvan", "1234567890", Simdi);

        isletme.Guncelle("Unvan", vergiNumarasi, Simdi);

        Assert.Null(isletme.VergiNumarasi);
    }

    [Fact]
    public void Guncelle_UzunVergiNumarasi_Reddeder()
    {
        var isletme = Isletme.Olustur("Unvan", Simdi);
        Assert.Throws<ArgumentException>(() => isletme.Guncelle("Unvan", new string('1', 33), Simdi));
    }
}
