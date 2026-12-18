using TupBayiProje.Moduller.Cylinders.Domain;
using Xunit;

namespace TupBayiProje.BirimTests.Cylinders;

// TBP-112 / SOT-CYL-002: cross-brand degisim kabul listesinin domain
// kurallari — kayit yalniz marka kabulu tasir; evaluation semantigi
// (ayni tur implicit izin, kapasite esitligi) Sales'e acilacak
// contract'in kurali olarak domain doc'unda tanimlidir.
public sealed class TupDegisimKabulTests
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Olustur_GecerliDegerlerle_AktifKabulKurar()
    {
        var isletmeId = Guid.CreateVersion7();

        var kabul = TupDegisimKabul.Olustur(isletmeId, "Ipragaz", Simdi);

        Assert.NotEqual(Guid.Empty, kabul.Id);
        Assert.Equal(isletmeId, kabul.IsletmeId);
        Assert.Equal("Ipragaz", kabul.Marka);
        Assert.True(kabul.Aktif);
        Assert.Null(kabul.PasiflestirmeZamani);
        Assert.Equal(Simdi.ToUniversalTime(), kabul.OlusturmaZamani);
    }

    [Fact]
    public void Olustur_MarkaNormallestirilir()
    {
        var kabul = TupDegisimKabul.Olustur(Guid.CreateVersion7(), "  Bizimgaz  ", Simdi);

        Assert.Equal("Bizimgaz", kabul.Marka);
    }

    [Fact]
    public void Olustur_BosVeyaUzunMarka_Reddedilir()
    {
        Assert.Throws<ArgumentException>(() =>
            TupDegisimKabul.Olustur(Guid.CreateVersion7(), "   ", Simdi));
        Assert.Throws<ArgumentException>(() =>
            TupDegisimKabul.Olustur(
                Guid.CreateVersion7(), new string('a', TupDegisimKabul.MarkaAzamiUzunlugu + 1), Simdi));
        Assert.Throws<ArgumentNullException>(() =>
            TupDegisimKabul.Olustur(Guid.CreateVersion7(), null!, Simdi));
    }

    [Fact]
    public void Olustur_BosIsletmeKimligi_Reddedilir()
    {
        Assert.Throws<ArgumentException>(() =>
            TupDegisimKabul.Olustur(Guid.Empty, "Aygaz", Simdi));
    }

    [Fact]
    public void Pasiflestir_TekrarCagridaZamaniKorur()
    {
        var kabul = TupDegisimKabul.Olustur(Guid.CreateVersion7(), "Aygaz", Simdi);

        kabul.Pasiflestir(Simdi.AddDays(1));
        kabul.Pasiflestir(Simdi.AddDays(5));

        Assert.False(kabul.Aktif);
        Assert.Equal(Simdi.AddDays(1).ToUniversalTime(), kabul.PasiflestirmeZamani);
    }
}
