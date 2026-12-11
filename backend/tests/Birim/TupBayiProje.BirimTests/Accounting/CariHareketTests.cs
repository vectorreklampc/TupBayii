using TupBayiProje.Moduller.Accounting.Domain;
using Xunit;

namespace TupBayiProje.BirimTests.Accounting;

// TBP-100 / SOT-ACC-001: append-only cari ledger — v7 kimlik, kapali tur,
// pozitif tutar, zorunlu idempotency anahtari ve bagli ters kayit.
public sealed class CariHareketTests
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 13, 14, 0, 0, TimeSpan.Zero);
    private static readonly Guid IsletmeId = Guid.CreateVersion7();
    private static readonly Guid MusteriId = Guid.CreateVersion7();

    private static CariHareket OrnekKayit(
        CariHareketTuru turu = CariHareketTuru.Borc, decimal tutar = 125.50m) =>
        CariHareket.Olustur(IsletmeId, MusteriId, turu, tutar, "TAH-2026-000042", null, "anahtar-1", Simdi);

    [Fact]
    public void Olustur_V7KimlikVeAlanlariAtar()
    {
        var kayit = OrnekKayit();

        Assert.NotEqual(Guid.Empty, kayit.Id);
        Assert.Equal(7, kayit.Id.Version);
        Assert.Equal(IsletmeId, kayit.IsletmeId);
        Assert.Equal(MusteriId, kayit.MusteriId);
        Assert.Equal(CariHareketTuru.Borc, kayit.Turu);
        Assert.Equal(125.50m, kayit.Tutar);
        Assert.Equal("TAH-2026-000042", kayit.BelgeNo);
        Assert.Equal("anahtar-1", kayit.IdempotencyAnahtari);
        Assert.False(kayit.TersKayitMi);
        Assert.Equal(Simdi, kayit.KayitZamani);
    }

    [Fact]
    public void Olustur_BosIsletmeVeyaMusteriKimligi_Reddeder()
    {
        Assert.Throws<ArgumentException>(
            () => CariHareket.Olustur(
                Guid.Empty, MusteriId, CariHareketTuru.Borc, 10m, null, null, "k", Simdi));
        Assert.Throws<ArgumentException>(
            () => CariHareket.Olustur(
                IsletmeId, Guid.Empty, CariHareketTuru.Borc, 10m, null, null, "k", Simdi));
    }

    [Fact]
    public void Olustur_BilinmeyenTuru_Reddeder() =>
        Assert.Throws<ArgumentOutOfRangeException>(
            () => CariHareket.Olustur(
                IsletmeId, MusteriId, (CariHareketTuru)99, 10m, null, null, "k", Simdi));

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void Olustur_SifirVeyaNegatifTutar_Reddeder(decimal tutar) =>
        Assert.Throws<ArgumentException>(
            () => CariHareket.Olustur(
                IsletmeId, MusteriId, CariHareketTuru.Borc, tutar, null, null, "k", Simdi));

    [Fact]
    public void Olustur_DorttenFazlaOndalik_Reddeder() =>
        Assert.Throws<ArgumentException>(
            () => CariHareket.Olustur(
                IsletmeId, MusteriId, CariHareketTuru.Borc, 10.00001m, null, null, "k", Simdi));

    // INV-FIN-004: tekrarlanabilir posting idempotency anahtari ister.
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Olustur_BosIdempotencyAnahtari_Reddeder(string? anahtar) =>
        Assert.Throws<ArgumentException>(
            () => CariHareket.Olustur(
                IsletmeId, MusteriId, CariHareketTuru.Borc, 10m, null, null, anahtar!, Simdi));

    // INV-FIN-002: duzeltme orijinal kayda bagli ters hareketle yapilir.
    [Fact]
    public void TersKayitOlustur_TersTurVeAyniTutarlaBaglar()
    {
        var orijinal = OrnekKayit(CariHareketTuru.Borc, 125.50m);

        var ters = CariHareket.TersKayitOlustur(orijinal, "ters-1", Simdi.AddMinutes(5));

        Assert.Equal(CariHareketTuru.Alacak, ters.Turu);
        Assert.Equal(orijinal.Tutar, ters.Tutar);
        Assert.Equal(orijinal.Id, ters.TersKayitId);
        Assert.True(ters.TersKayitMi);
        Assert.Equal(orijinal.IsletmeId, ters.IsletmeId);
        Assert.Equal(orijinal.MusteriId, ters.MusteriId);
    }

    [Fact]
    public void TersKayitOlustur_AlacakKaydindaBorcUretir()
    {
        var orijinal = OrnekKayit(CariHareketTuru.Alacak);
        Assert.Equal(
            CariHareketTuru.Borc,
            CariHareket.TersKayitOlustur(orijinal, "ters-1", Simdi).Turu);
    }

    [Fact]
    public void TersKayitOlustur_TersKaydinTersi_Reddeder()
    {
        var ters = CariHareket.TersKayitOlustur(OrnekKayit(), "ters-1", Simdi);
        Assert.Throws<InvalidOperationException>(
            () => CariHareket.TersKayitOlustur(ters, "ters-2", Simdi));
    }
}
