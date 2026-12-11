using TupBayiProje.Moduller.TenantOperations.Domain;
using Xunit;

namespace TupBayiProje.BirimTests.TenantOperations;

// TBP-89 / SOT-OPS-004: urun katalog temeli ve kapali urun turu kumesi.
public sealed class UrunTests
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 12, 15, 0, 0, TimeSpan.Zero);
    private static readonly Guid IsletmeId = Guid.CreateVersion7();

    [Fact]
    public void Olustur_V7KimlikVeAlanlariAtar()
    {
        var urun = Urun.Olustur(IsletmeId, "  12kg Mutfak Tupu  ", UrunTuru.Tup, Simdi);

        Assert.NotEqual(Guid.Empty, urun.Id);
        Assert.Equal(7, urun.Id.Version);
        Assert.Equal(IsletmeId, urun.IsletmeId);
        Assert.Equal("12kg Mutfak Tupu", urun.Ad);
        Assert.Equal(UrunTuru.Tup, urun.Turu);
        Assert.Equal(Simdi, urun.OlusturmaZamani);
        Assert.Equal(Simdi, urun.GuncellemeZamani);
        Assert.Null(urun.PasiflestirmeZamani);
    }

    [Fact]
    public void Olustur_BosIsletmeKimligi_Reddeder() =>
        Assert.Throws<ArgumentException>(
            () => Urun.Olustur(Guid.Empty, "Urun", UrunTuru.Tup, Simdi));

    [Fact]
    public void Olustur_BilinmeyenTuru_Reddeder() =>
        Assert.Throws<ArgumentOutOfRangeException>(
            () => Urun.Olustur(IsletmeId, "Urun", (UrunTuru)99, Simdi));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Olustur_BosAd_Reddeder(string ad) =>
        Assert.Throws<ArgumentException>(() => Urun.Olustur(IsletmeId, ad, UrunTuru.Diger, Simdi));

    [Fact]
    public void Guncelle_AdVeTuru_Degistirir()
    {
        var urun = Urun.Olustur(IsletmeId, "Urun", UrunTuru.Tup, Simdi);
        var sonra = Simdi.AddMinutes(5);

        urun.Guncelle("Yeni Ad", UrunTuru.Diger, sonra);

        Assert.Equal("Yeni Ad", urun.Ad);
        Assert.Equal(UrunTuru.Diger, urun.Turu);
        Assert.Equal(sonra, urun.GuncellemeZamani);
    }

    [Fact]
    public void Guncelle_BilinmeyenTuru_Reddeder()
    {
        var urun = Urun.Olustur(IsletmeId, "Urun", UrunTuru.Tup, Simdi);
        Assert.Throws<ArgumentOutOfRangeException>(
            () => urun.Guncelle("Ad", (UrunTuru)99, Simdi));
    }

    [Fact]
    public void Pasiflestir_TekrarCagri_IlkZamaniKorur()
    {
        var urun = Urun.Olustur(IsletmeId, "Urun", UrunTuru.Diger, Simdi);
        var ilk = Simdi.AddMinutes(1);
        var ikinci = Simdi.AddMinutes(2);

        urun.Pasiflestir(ilk);
        urun.Pasiflestir(ikinci);

        Assert.Equal(ilk, urun.PasiflestirmeZamani);
    }
}
