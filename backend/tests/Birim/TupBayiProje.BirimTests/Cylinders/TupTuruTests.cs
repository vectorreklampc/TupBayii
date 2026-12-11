using TupBayiProje.Moduller.Cylinders.Domain;
using TupBayiProje.Moduller.Cylinders.Sozlesmeler;
using Xunit;

namespace TupBayiProje.BirimTests.Cylinders;

// TBP-107 / SOT-CYL-001: tup turu katalog kaydinin domain dogrulamalari ve
// canonical hareket turu sozlugunun kapalilik kaniti.
public sealed class TupTuruTests
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Olustur_GecerliDegerlerle_TupTuruDondurur()
    {
        var isletmeId = Guid.CreateVersion7();

        var tupTuru = TupTuru.Olustur(isletmeId, " 12 kg Ev Tupu ", " Aygaz ", 12m, Simdi);

        Assert.Equal(isletmeId, tupTuru.IsletmeId);
        Assert.Equal("12 kg Ev Tupu", tupTuru.Ad);
        Assert.Equal("Aygaz", tupTuru.Marka);
        Assert.Equal(12m, tupTuru.KapasiteKg);
        Assert.Equal(Simdi.ToUniversalTime(), tupTuru.OlusturmaZamani);
        Assert.Equal(Simdi.ToUniversalTime(), tupTuru.GuncellemeZamani);
        Assert.Null(tupTuru.PasiflestirmeZamani);
        Assert.Equal(7, tupTuru.Id.Version);
    }

    [Fact]
    public void Olustur_BosIsletmeKimligiyle_HataVerir()
    {
        Assert.Throws<ArgumentException>(
            () => TupTuru.Olustur(Guid.Empty, "Tup", "Aygaz", 12m, Simdi));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t\n")]
    public void Olustur_BosAdla_HataVerir(string ad)
    {
        Assert.Throws<ArgumentException>(
            () => TupTuru.Olustur(Guid.CreateVersion7(), ad, "Aygaz", 12m, Simdi));
    }

    [Fact]
    public void Olustur_AzamiUzunluguAsanAdla_HataVerir()
    {
        Assert.Throws<ArgumentException>(
            () => TupTuru.Olustur(
                Guid.CreateVersion7(), new string('a', TupTuru.AdAzamiUzunlugu + 1), "Aygaz", 12m, Simdi));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Olustur_BosMarkayla_HataVerir(string marka)
    {
        Assert.Throws<ArgumentException>(
            () => TupTuru.Olustur(Guid.CreateVersion7(), "Tup", marka, 12m, Simdi));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(10000)]
    public void Olustur_AralikDisiKapasiteyle_HataVerir(double kapasite)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => TupTuru.Olustur(
                Guid.CreateVersion7(), "Tup", "Aygaz", (decimal)kapasite, Simdi));
    }

    [Fact]
    public void Olustur_IkidenFazlaOndalikliKapasiteyle_HataVerir()
    {
        // numeric(6,2) sessiz yuvarlama yapar; domain kurali reddeder.
        Assert.Throws<ArgumentOutOfRangeException>(
            () => TupTuru.Olustur(Guid.CreateVersion7(), "Tup", "Aygaz", 12.345m, Simdi));
    }

    [Fact]
    public void Guncelle_GecerliDegerlerle_AlanlariVeZamaniYeniler()
    {
        var tupTuru = TupTuru.Olustur(Guid.CreateVersion7(), "Eski", "Aygaz", 12m, Simdi);
        var sonra = Simdi.AddMinutes(5);

        tupTuru.Guncelle("Yeni Ad", "BP", 45m, sonra);

        Assert.Equal("Yeni Ad", tupTuru.Ad);
        Assert.Equal("BP", tupTuru.Marka);
        Assert.Equal(45m, tupTuru.KapasiteKg);
        Assert.Equal(sonra.ToUniversalTime(), tupTuru.GuncellemeZamani);
    }

    [Fact]
    public void Pasiflestir_IdempotentKalir()
    {
        var tupTuru = TupTuru.Olustur(Guid.CreateVersion7(), "Tup", "Aygaz", 12m, Simdi);
        var ilk = Simdi.AddMinutes(5);

        tupTuru.Pasiflestir(ilk);
        tupTuru.Pasiflestir(ilk.AddMinutes(10));

        Assert.Equal(ilk.ToUniversalTime(), tupTuru.PasiflestirmeZamani);
    }

    [Fact]
    public void HareketTuru_Sozlugu_KapaliKumeKalir()
    {
        // SOT-CYL-001 canonical sozlugu: yeni tur ancak bu kume genisletilerek
        // eklenir (TBP-113/110'in turleri dahil); sessiz ek/eksiltme yasak.
        var turler = Enum.GetValues<HareketTuru>();

        Assert.Equal(
            [
                HareketTuru.TedariktenDoluKabul,
                HareketTuru.TedarikciyeBosIade,
                HareketTuru.DepodanAraca,
                HareketTuru.AractanDepoya,
                HareketTuru.AractanMusteriyeTeslim,
                HareketTuru.MusteridenBosAlim,
                HareketTuru.SayimFarkDuzeltme,
                HareketTuru.TersKayit,
            ],
            turler);
    }
}
