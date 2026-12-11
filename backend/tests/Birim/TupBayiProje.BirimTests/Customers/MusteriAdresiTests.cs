using TupBayiProje.Moduller.Customers.Domain;
using Xunit;

namespace TupBayiProje.BirimTests.Customers;

// TBP-97 / SOT-CUS-002: coklu adres ve teslimat notu — zorunlu alanlar
// (baslik, adres_satiri), serbest alanlar ve idempotent pasiflestirme.
public sealed class MusteriAdresiTests
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 12, 18, 0, 0, TimeSpan.Zero);
    private static readonly Guid IsletmeId = Guid.CreateVersion7();
    private static readonly Guid MusteriId = Guid.CreateVersion7();

    [Fact]
    public void Olustur_V7KimlikVeAlanlariAtar()
    {
        var adres = MusteriAdresi.Olustur(
            IsletmeId, MusteriId, "  Merkez  ", "Merkez Mah.",
            "Ataturk Cad. No:25 D:3", "Pendik", "Istanbul", "Kapida birakin", true, Simdi);

        Assert.NotEqual(Guid.Empty, adres.Id);
        Assert.Equal(7, adres.Id.Version);
        Assert.Equal(IsletmeId, adres.IsletmeId);
        Assert.Equal(MusteriId, adres.MusteriId);
        Assert.Equal("Merkez", adres.Baslik);
        Assert.Equal("Merkez Mah.", adres.Mahalle);
        Assert.Equal("Ataturk Cad. No:25 D:3", adres.AdresSatiri);
        Assert.Equal("Pendik", adres.Ilce);
        Assert.Equal("Istanbul", adres.Il);
        Assert.Equal("Kapida birakin", adres.TeslimatNotu);
        Assert.True(adres.BirincilMi);
        Assert.True(adres.AktifMi);
    }

    [Fact]
    public void Olustur_BosIsletmeVeyaMusteriKimligi_Reddeder()
    {
        Assert.Throws<ArgumentException>(
            () => MusteriAdresi.Olustur(Guid.Empty, MusteriId, "Ev", null, "Adres", null, null, null, false, Simdi));
        Assert.Throws<ArgumentException>(
            () => MusteriAdresi.Olustur(IsletmeId, Guid.Empty, "Ev", null, "Adres", null, null, null, false, Simdi));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Olustur_BosBaslikVeyaAdresSatiri_Reddeder(string deger)
    {
        Assert.Throws<ArgumentException>(
            () => MusteriAdresi.Olustur(IsletmeId, MusteriId, deger, null, "Adres", null, null, null, false, Simdi));
        Assert.Throws<ArgumentException>(
            () => MusteriAdresi.Olustur(IsletmeId, MusteriId, "Ev", null, deger, null, null, null, false, Simdi));
    }

    [Fact]
    public void Olustur_SerbestAlanlarBosIseNullKalir()
    {
        var adres = MusteriAdresi.Olustur(
            IsletmeId, MusteriId, "Ev", "  ", "Adres", "", null, "   ", false, Simdi);

        Assert.Null(adres.Mahalle);
        Assert.Null(adres.Ilce);
        Assert.Null(adres.Il);
        Assert.Null(adres.TeslimatNotu);
    }

    [Fact]
    public void Guncelle_AlanlariDegistirir()
    {
        var adres = MusteriAdresi.Olustur(
            IsletmeId, MusteriId, "Ev", null, "Adres", null, null, null, false, Simdi);
        var sonra = Simdi.AddHours(1);

        adres.Guncelle("Is", "Sanayi Mah.", "12. Sk. No:8", "Kecioren", "Ankara", "Zil cal", true, sonra);

        Assert.Equal("Is", adres.Baslik);
        Assert.Equal("Sanayi Mah.", adres.Mahalle);
        Assert.True(adres.BirincilMi);
        Assert.Equal(sonra, adres.GuncellemeZamani);
    }

    [Fact]
    public void Pasiflestir_IdempotentKalir()
    {
        var adres = MusteriAdresi.Olustur(
            IsletmeId, MusteriId, "Ev", null, "Adres", null, null, null, false, Simdi);

        adres.Pasiflestir(Simdi.AddHours(1));
        var ilk = adres.PasiflestirmeZamani;
        adres.Pasiflestir(Simdi.AddHours(2));

        Assert.Equal(ilk, adres.PasiflestirmeZamani);
        Assert.False(adres.AktifMi);
    }
}
