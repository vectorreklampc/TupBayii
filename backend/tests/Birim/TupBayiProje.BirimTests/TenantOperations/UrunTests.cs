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

    // TBP-270 AC-1: katalog bilgisi verilmeyen urun adetle satilir.
    [Fact]
    public void Olustur_KatalogBilgisiz_AdetVeBosAlanlarlaBaslar()
    {
        var urun = Urun.Olustur(IsletmeId, "Urun", UrunTuru.Diger, Simdi);

        Assert.Equal(UrunBirimi.Adet, urun.Birim);
        Assert.Null(urun.Barkod);
        Assert.Null(urun.Ozellik);
        Assert.Null(urun.GorselAnahtari);
        Assert.Null(urun.TupTuruId);
    }

    [Fact]
    public void KatalogBilgisiYaz_AlanlariNormallestirir()
    {
        var urun = Urun.Olustur(IsletmeId, "Soba Borusu", UrunTuru.Diger, Simdi);
        var sonra = Simdi.AddMinutes(5);

        urun.KatalogBilgisiYaz(
            new UrunKatalogBilgisi(UrunBirimi.Metre, " 8690000000012 ", " Ø 120 mm ", "soba-borusu"), sonra);

        Assert.Equal(UrunBirimi.Metre, urun.Birim);
        Assert.Equal("8690000000012", urun.Barkod);
        Assert.Equal("Ø 120 mm", urun.Ozellik);
        Assert.Equal("soba-borusu", urun.GorselAnahtari);
        Assert.Equal(sonra, urun.GuncellemeZamani);
    }

    [Fact]
    public void KatalogBilgisiYaz_BosMetinler_NullOlur()
    {
        var urun = Urun.Olustur(IsletmeId, "Urun", UrunTuru.Diger, Simdi);

        urun.KatalogBilgisiYaz(new UrunKatalogBilgisi(UrunBirimi.Adet, " ", "", "  "), Simdi);

        Assert.Null(urun.Barkod);
        Assert.Null(urun.Ozellik);
        Assert.Null(urun.GorselAnahtari);
    }

    // AC-2: gecersiz bilgi urunu yarim degistirmez.
    [Theory]
    [InlineData("869 001", null, null)]
    [InlineData("8690Ş", null, null)]
    [InlineData(null, null, "Soba Borusu")]
    [InlineData(null, null, "soba--borusu")]
    [InlineData(null, null, "../soba")]
    public void KatalogBilgisiYaz_GecersizMetin_ReddederVeDegistirmez(
        string? barkod, string? ozellik, string? gorselAnahtari)
    {
        var urun = Urun.Olustur(IsletmeId, "Urun", UrunTuru.Diger, Simdi);

        Assert.Throws<ArgumentException>(() => urun.KatalogBilgisiYaz(
            new UrunKatalogBilgisi(UrunBirimi.Litre, barkod, ozellik, gorselAnahtari), Simdi.AddMinutes(1)));
        Assert.Equal(UrunBirimi.Adet, urun.Birim);
        Assert.Equal(Simdi, urun.GuncellemeZamani);
    }

    [Fact]
    public void KatalogBilgisiYaz_AzamiUzunlukAsimi_Reddeder()
    {
        var urun = Urun.Olustur(IsletmeId, "Urun", UrunTuru.Diger, Simdi);

        Assert.Throws<ArgumentException>(() => urun.KatalogBilgisiYaz(
            new UrunKatalogBilgisi(UrunBirimi.Adet, Barkod: new string('1', 65)), Simdi));
        Assert.Throws<ArgumentException>(() => urun.KatalogBilgisiYaz(
            new UrunKatalogBilgisi(UrunBirimi.Adet, Ozellik: new string('a', 61)), Simdi));
        Assert.Throws<ArgumentException>(() => urun.KatalogBilgisiYaz(
            new UrunKatalogBilgisi(UrunBirimi.Adet, GorselAnahtari: new string('a', 41)), Simdi));
    }

    [Fact]
    public void KatalogBilgisiYaz_BilinmeyenBirim_Reddeder()
    {
        var urun = Urun.Olustur(IsletmeId, "Urun", UrunTuru.Diger, Simdi);
        Assert.Throws<ArgumentOutOfRangeException>(
            () => urun.KatalogBilgisiYaz(new UrunKatalogBilgisi((UrunBirimi)99), Simdi));
    }

    [Fact]
    public void KatalogBilgisiYaz_TupUrunu_YalnizAdetVeTupTuruBagiKabulEder()
    {
        var tupTuruId = Guid.CreateVersion7();
        var tup = Urun.Olustur(IsletmeId, "Ev Tupu", UrunTuru.Tup, Simdi);

        tup.KatalogBilgisiYaz(new UrunKatalogBilgisi(UrunBirimi.Adet, TupTuruId: tupTuruId), Simdi);

        Assert.Equal(tupTuruId, tup.TupTuruId);
        Assert.Throws<ArgumentException>(
            () => tup.KatalogBilgisiYaz(new UrunKatalogBilgisi(UrunBirimi.Kilogram), Simdi));
        Assert.Throws<ArgumentException>(() => tup.KatalogBilgisiYaz(
            new UrunKatalogBilgisi(UrunBirimi.Adet, TupTuruId: Guid.Empty), Simdi));
    }

    [Fact]
    public void KatalogBilgisiYaz_TupDisiUruneTupTuruBagi_Reddeder()
    {
        var urun = Urun.Olustur(IsletmeId, "Soba", UrunTuru.Diger, Simdi);
        Assert.Throws<ArgumentException>(() => urun.KatalogBilgisiYaz(
            new UrunKatalogBilgisi(UrunBirimi.Adet, TupTuruId: Guid.CreateVersion7()), Simdi));
    }

    // Tur degisikligi katalog kuralini arkadan dolasamaz.
    [Fact]
    public void Guncelle_KatalogBilgisiyleCelisenTur_ReddederVeDegistirmez()
    {
        var bagliTup = Urun.Olustur(IsletmeId, "Ev Tupu", UrunTuru.Tup, Simdi);
        bagliTup.KatalogBilgisiYaz(
            new UrunKatalogBilgisi(UrunBirimi.Adet, TupTuruId: Guid.CreateVersion7()), Simdi);
        var komur = Urun.Olustur(IsletmeId, "Komur", UrunTuru.Diger, Simdi);
        komur.KatalogBilgisiYaz(new UrunKatalogBilgisi(UrunBirimi.Kilogram), Simdi);

        Assert.Throws<ArgumentException>(() => bagliTup.Guncelle("Yeni", UrunTuru.Diger, Simdi));
        Assert.Throws<ArgumentException>(() => komur.Guncelle("Yeni", UrunTuru.Tup, Simdi));
        Assert.Equal("Ev Tupu", bagliTup.Ad);
        Assert.Equal(UrunTuru.Diger, komur.Turu);
    }
}
