using TupBayiProje.Moduller.TenantOperations.Domain;
using Xunit;

namespace TupBayiProje.BirimTests.TenantOperations;

// TBP-86 / SOT-OPS-001: sube domain kurallari ve idempotent pasiflestirme.
public sealed class SubeTests
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 12, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid IsletmeId = Guid.CreateVersion7();

    [Fact]
    public void Olustur_GecerliDegerler_V7KimlikVeZamanlariAtar()
    {
        var sube = Sube.Olustur(IsletmeId, "  Merkez Sube  ", Simdi);

        Assert.NotEqual(Guid.Empty, sube.Id);
        Assert.Equal(7, sube.Id.Version);
        Assert.Equal(IsletmeId, sube.IsletmeId);
        Assert.Equal("Merkez Sube", sube.Ad);
        Assert.Null(sube.PasiflestirmeZamani);
        Assert.Equal(Simdi, sube.OlusturmaZamani);
        Assert.Equal(Simdi, sube.GuncellemeZamani);
    }

    [Fact]
    public void Olustur_BosIsletmeKimligi_Reddeder() =>
        Assert.Throws<ArgumentException>(() => Sube.Olustur(Guid.Empty, "Sube", Simdi));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Olustur_BosAd_Reddeder(string ad) =>
        Assert.Throws<ArgumentException>(() => Sube.Olustur(IsletmeId, ad, Simdi));

    [Fact]
    public void Olustur_AzamiUzunlukAsimi_Reddeder() =>
        Assert.Throws<ArgumentException>(() => Sube.Olustur(IsletmeId, new string('s', 121), Simdi));

    [Fact]
    public void YenidenAdlandir_GecerliAd_GuncellemeZamaniniIlerletir()
    {
        var sube = Sube.Olustur(IsletmeId, "Eski Ad", Simdi);
        var sonra = Simdi.AddMinutes(5);

        sube.YenidenAdlandir("Yeni Ad", sonra);

        Assert.Equal("Yeni Ad", sube.Ad);
        Assert.Equal(sonra, sube.GuncellemeZamani);
    }

    [Fact]
    public void Pasiflestir_TekrarCagri_IlkZamaniKorur()
    {
        var sube = Sube.Olustur(IsletmeId, "Sube", Simdi);
        var ilk = Simdi.AddMinutes(1);
        var ikinci = Simdi.AddMinutes(2);

        sube.Pasiflestir(ilk);
        sube.Pasiflestir(ikinci);

        Assert.Equal(ilk, sube.PasiflestirmeZamani);
    }
}
