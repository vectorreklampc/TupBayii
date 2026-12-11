using TupBayiProje.Moduller.Pricing.Domain;
using Xunit;

namespace TupBayiProje.BirimTests.Pricing;

// TBP-99 / SOT-PRI-001: append-only fiyat gecmisi — v7 kimlik, pozitif
// tutar (en fazla 4 ondalik) ve bos referans redleri.
public sealed class UrunFiyatKaydiTests
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 13, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid IsletmeId = Guid.CreateVersion7();
    private static readonly Guid UrunId = Guid.CreateVersion7();
    private static readonly Guid MusteriId = Guid.CreateVersion7();

    [Fact]
    public void Olustur_V7KimlikVeAlanlariAtar()
    {
        var kayit = UrunFiyatKaydi.Olustur(IsletmeId, UrunId, 125.50m, Simdi);

        Assert.NotEqual(Guid.Empty, kayit.Id);
        Assert.Equal(7, kayit.Id.Version);
        Assert.Equal(IsletmeId, kayit.IsletmeId);
        Assert.Equal(UrunId, kayit.UrunId);
        Assert.Equal(125.50m, kayit.Tutar);
        Assert.Equal(Simdi, kayit.KayitZamani);
    }

    [Fact]
    public void Olustur_BosIsletmeVeyaUrunKimligi_Reddeder()
    {
        Assert.Throws<ArgumentException>(
            () => UrunFiyatKaydi.Olustur(Guid.Empty, UrunId, 10m, Simdi));
        Assert.Throws<ArgumentException>(
            () => UrunFiyatKaydi.Olustur(IsletmeId, Guid.Empty, 10m, Simdi));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    public void Olustur_SifirVeyaNegatifTutar_Reddeder(decimal tutar) =>
        Assert.Throws<ArgumentException>(
            () => UrunFiyatKaydi.Olustur(IsletmeId, UrunId, tutar, Simdi));

    [Fact]
    public void Olustur_DorttenFazlaOndalik_Reddeder() =>
        Assert.Throws<ArgumentException>(
            () => UrunFiyatKaydi.Olustur(IsletmeId, UrunId, 10.00001m, Simdi));

    [Fact]
    public void Olustur_OzelKayit_MusteriKimligiyleOlur()
    {
        var kayit = MusteriOzelFiyatKaydi.Olustur(IsletmeId, MusteriId, UrunId, 99.90m, Simdi);

        Assert.Equal(MusteriId, kayit.MusteriId);
        Assert.Equal(UrunId, kayit.UrunId);
        Assert.Equal(99.90m, kayit.Tutar);
    }

    [Fact]
    public void Olustur_OzelKayit_BosMusteriKimligi_Reddeder() =>
        Assert.Throws<ArgumentException>(
            () => MusteriOzelFiyatKaydi.Olustur(IsletmeId, Guid.Empty, UrunId, 10m, Simdi));

    [Fact]
    public void Olustur_OzelKayit_SifirTutar_Reddeder() =>
        Assert.Throws<ArgumentException>(
            () => MusteriOzelFiyatKaydi.Olustur(IsletmeId, MusteriId, UrunId, 0m, Simdi));
}
