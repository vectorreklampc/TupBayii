using TupBayiProje.Moduller.Inventory.Domain;
using Xunit;

namespace TupBayiProje.BirimTests.Inventory;

// TBP-115 / SOT-INV-003: reconciliation kaydinin domain dogrulamalari.
public sealed class StokUyumTests
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 19, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Olustur_GecerliDegerlerle_UyumKaydiKurar()
    {
        var isletmeId = Guid.CreateVersion7();

        var uyum = StokUyum.Olustur(isletmeId, true, 2, true, "a->b", Simdi);

        Assert.NotEqual(Guid.Empty, uyum.Id);
        Assert.Equal(isletmeId, uyum.IsletmeId);
        Assert.True(uyum.DriftVar);
        Assert.Equal(2, uyum.KalemSayisi);
        Assert.True(uyum.Onarildi);
        Assert.Equal("a->b", uyum.Detay);
        Assert.Equal(Simdi.ToUniversalTime(), uyum.CalismaZamani);
    }

    [Fact]
    public void Olustur_DriftBayragiKalemSayisiylaTutarsizsa_Reddeder()
    {
        var isletmeId = Guid.CreateVersion7();

        Assert.Throws<ArgumentException>(
            () => StokUyum.Olustur(isletmeId, true, 0, false, "x", Simdi));
        Assert.Throws<ArgumentException>(
            () => StokUyum.Olustur(isletmeId, false, 3, false, "x", Simdi));
    }

    [Fact]
    public void Olustur_DriftsizOnarimVeNegatifKalem_Reddeder()
    {
        var isletmeId = Guid.CreateVersion7();

        Assert.Throws<ArgumentException>(
            () => StokUyum.Olustur(isletmeId, false, 0, true, "x", Simdi));
        Assert.Throws<ArgumentException>(
            () => StokUyum.Olustur(isletmeId, true, -1, false, "x", Simdi));
        Assert.Throws<ArgumentException>(
            () => StokUyum.Olustur(isletmeId, false, 0, false, " ", Simdi));
        Assert.Throws<ArgumentException>(
            () => StokUyum.Olustur(isletmeId, false, 0, false, new string('a', 4001), Simdi));
    }
}
