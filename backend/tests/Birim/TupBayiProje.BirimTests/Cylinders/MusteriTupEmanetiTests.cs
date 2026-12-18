using TupBayiProje.Moduller.Cylinders.Domain;
using Xunit;

namespace TupBayiProje.BirimTests.Cylinders;

// TBP-111 / SOT-CYL-003: musteri-tup iliskisi ve depozito
// sorumlulugunun domain kurallari — kayit fiziksel adet tutmaz,
// depozito adet basina anlasilan tutardir; Kapali terminaldir.
public sealed class MusteriTupEmanetiTests
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Olustur_GecerliDegerlerle_AktifEmanetKurar()
    {
        var isletmeId = Guid.CreateVersion7();
        var musteriId = Guid.CreateVersion7();
        var tupTuruId = Guid.CreateVersion7();

        var emanet = MusteriTupEmaneti.Olustur(isletmeId, musteriId, tupTuruId, 450.50m, Simdi);

        Assert.NotEqual(Guid.Empty, emanet.Id);
        Assert.Equal(isletmeId, emanet.IsletmeId);
        Assert.Equal(musteriId, emanet.MusteriId);
        Assert.Equal(tupTuruId, emanet.TupTuruId);
        Assert.Equal(450.50m, emanet.DepozitoBirimTutari);
        Assert.Equal(EmanetDurumu.Aktif, emanet.Durum);
        Assert.Equal(Simdi.ToUniversalTime(), emanet.OlusturmaZamani);
        Assert.Null(emanet.KapanisZamani);
    }

    [Fact]
    public void Olustur_DepozitosuzEmanet_SifirTutarlaKurulur()
    {
        var emanet = MusteriTupEmaneti.Olustur(
            Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), 0m, Simdi);

        Assert.Equal(0m, emanet.DepozitoBirimTutari);
    }

    [Fact]
    public void Olustur_BosKimlikleriReddeder()
    {
        Assert.Throws<ArgumentException>(
            () => MusteriTupEmaneti.Olustur(
                Guid.Empty, Guid.CreateVersion7(), Guid.CreateVersion7(), 100m, Simdi));
        Assert.Throws<ArgumentException>(
            () => MusteriTupEmaneti.Olustur(
                Guid.CreateVersion7(), Guid.Empty, Guid.CreateVersion7(), 100m, Simdi));
        Assert.Throws<ArgumentException>(
            () => MusteriTupEmaneti.Olustur(
                Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.Empty, 100m, Simdi));
    }

    [Fact]
    public void Olustur_GecersizDepozitoyuReddeder()
    {
        Assert.Throws<ArgumentException>(
            () => MusteriTupEmaneti.Olustur(
                Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), -1m, Simdi));
        // numeric(19,4): besinci ondalik hane sessiz yuvarlanamaz.
        Assert.Throws<ArgumentException>(
            () => MusteriTupEmaneti.Olustur(
                Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), 10.12345m, Simdi));
    }

    [Fact]
    public void DepozitoGuncelle_AktifEmanetteTutariDegistirir()
    {
        var emanet = EmanetOlustur();
        emanet.DepozitoGuncelle(500m);
        Assert.Equal(500m, emanet.DepozitoBirimTutari);
        Assert.Throws<ArgumentException>(() => emanet.DepozitoGuncelle(-5m));
        // Hatali giriste eski deger korunur.
        Assert.Equal(500m, emanet.DepozitoBirimTutari);
    }

    [Fact]
    public void Kapat_EmanetiTerminaleTasir()
    {
        var emanet = EmanetOlustur();
        var kapanis = Simdi.AddHours(2);

        emanet.Kapat(kapanis);

        Assert.Equal(EmanetDurumu.Kapali, emanet.Durum);
        Assert.Equal(kapanis.ToUniversalTime(), emanet.KapanisZamani);
        Assert.Throws<InvalidOperationException>(() => emanet.Kapat(kapanis));
        Assert.Throws<InvalidOperationException>(() => emanet.DepozitoGuncelle(600m));
    }

    private static MusteriTupEmaneti EmanetOlustur() =>
        MusteriTupEmaneti.Olustur(
            Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), 450.50m, Simdi);
}
