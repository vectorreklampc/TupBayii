using TupBayiProje.Moduller.Customers.Domain;
using Xunit;

namespace TupBayiProje.BirimTests.Customers;

// TBP-96 / SOT-CUS-001: bireysel ve ticari musteri domaini — kimlik, iletisim
// ve durum; kapali tur kumesi ve bos/uzunluk dogrulamalari.
public sealed class MusteriTests
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 12, 17, 0, 0, TimeSpan.Zero);
    private static readonly Guid IsletmeId = Guid.CreateVersion7();

    [Fact]
    public void Olustur_V7KimlikVeAlanlariAtar()
    {
        var musteri = Musteri.Olustur(
            IsletmeId, MusteriTuru.Ticari, "  Kara Market  ", "0312 555 44 33", "1234567890", Simdi);

        Assert.NotEqual(Guid.Empty, musteri.Id);
        Assert.Equal(7, musteri.Id.Version);
        Assert.Equal(IsletmeId, musteri.IsletmeId);
        Assert.Equal(MusteriTuru.Ticari, musteri.Turu);
        Assert.Equal("Kara Market", musteri.Ad);
        Assert.Equal("03125554433", musteri.Telefon);
        Assert.Equal("1234567890", musteri.VergiNumarasi);
        Assert.Equal(Simdi, musteri.OlusturmaZamani);
        Assert.Equal(Simdi, musteri.GuncellemeZamani);
        Assert.True(musteri.AktifMi);
    }

    [Fact]
    public void Olustur_BosIsletmeKimligi_Reddeder() =>
        Assert.Throws<ArgumentException>(
            () => Musteri.Olustur(Guid.Empty, MusteriTuru.Bireysel, "Ad", null, null, Simdi));

    [Fact]
    public void Olustur_BilinmeyenTuru_Reddeder() =>
        Assert.Throws<ArgumentOutOfRangeException>(
            () => Musteri.Olustur(IsletmeId, (MusteriTuru)99, "Ad", null, null, Simdi));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Olustur_BosAd_Reddeder(string? ad) =>
        Assert.Throws<ArgumentException>(
            () => Musteri.Olustur(IsletmeId, MusteriTuru.Bireysel, ad!, null, null, Simdi));

    [Fact]
    public void Olustur_BeyazKarakterliAd_Reddeder() =>
        Assert.Throws<ArgumentException>(
            () => Musteri.Olustur(IsletmeId, MusteriTuru.Bireysel, "\t\n ", null, null, Simdi));

    [Fact]
    public void Olustur_TelefonVeVergiBosIseNullKalir()
    {
        var musteri = Musteri.Olustur(IsletmeId, MusteriTuru.Bireysel, "Ad", "  ", "", Simdi);
        Assert.Null(musteri.Telefon);
        Assert.Null(musteri.VergiNumarasi);
    }

    [Fact]
    public void Guncelle_AlanlariDegistirir()
    {
        var musteri = Musteri.Olustur(IsletmeId, MusteriTuru.Bireysel, "Ad", null, null, Simdi);
        var sonra = Simdi.AddHours(1);

        musteri.Guncelle(MusteriTuru.Ticari, "Yeni Ad", "+90 532 123 45 67", "999", sonra);

        Assert.Equal(MusteriTuru.Ticari, musteri.Turu);
        Assert.Equal("Yeni Ad", musteri.Ad);
        Assert.Equal("905321234567", musteri.Telefon);
        Assert.Equal("999", musteri.VergiNumarasi);
        Assert.Equal(sonra, musteri.GuncellemeZamani);
    }

    // TBP-98: telefonla hizli arama ve duplicate policy kanonik rakam
    // biciminde calisir — bicimlendirme isaretleri atilir.
    [Theory]
    [InlineData("0532 123 45 67", "05321234567")]
    [InlineData("+90 532 123 45 67", "905321234567")]
    [InlineData("(0)532-123-45-67", "05321234567")]
    [InlineData("+90 (532) 123-45-67", "905321234567")]
    public void Olustur_TelefonKanonikBicimeNormallestirir(string giris, string beklenen) =>
        Assert.Equal(
            beklenen,
            Musteri.Olustur(IsletmeId, MusteriTuru.Bireysel, "Ad", giris, null, Simdi).Telefon);

    [Theory]
    [InlineData("123456789")] // 9 rakam — asgari 10
    [InlineData("555")]
    [InlineData("1234567890123456")] // 16 rakam — azami 15
    [InlineData("dahili hat")] // rakam icermez
    public void Olustur_GecersizTelefon_Reddeder(string telefon) =>
        Assert.Throws<ArgumentException>(
            () => Musteri.Olustur(IsletmeId, MusteriTuru.Bireysel, "Ad", telefon, null, Simdi));

    [Fact]
    public void Pasiflestir_IdempotentKalir()
    {
        var musteri = Musteri.Olustur(IsletmeId, MusteriTuru.Bireysel, "Ad", null, null, Simdi);

        musteri.Pasiflestir(Simdi.AddHours(1));
        var ilk = musteri.PasiflestirmeZamani;
        musteri.Pasiflestir(Simdi.AddHours(2));

        Assert.Equal(ilk, musteri.PasiflestirmeZamani);
        Assert.False(musteri.AktifMi);
    }
}
