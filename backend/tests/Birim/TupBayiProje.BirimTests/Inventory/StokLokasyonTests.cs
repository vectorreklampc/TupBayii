using TupBayiProje.Moduller.Inventory.Domain;
using Xunit;

namespace TupBayiProje.BirimTests.Inventory;

// TBP-108 / SOT-INV-001: kapali lokasyon kumesinin domain kurallari.
public sealed class StokLokasyonTests
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 18, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void DepoIcinOlustur_GecerliDegerlerle_LokasyonKurar()
    {
        var isletmeId = Guid.CreateVersion7();
        var depoId = Guid.CreateVersion7();

        var lokasyon = StokLokasyon.DepoIcinOlustur(isletmeId, depoId, Simdi);

        Assert.NotEqual(Guid.Empty, lokasyon.Id);
        Assert.Equal(isletmeId, lokasyon.IsletmeId);
        Assert.Equal(LokasyonTuru.Depo, lokasyon.Turu);
        Assert.Equal(depoId, lokasyon.DepoId);
        Assert.Null(lokasyon.AracId);
        Assert.Null(lokasyon.MusteriId);
        Assert.Equal(Simdi.ToUniversalTime(), lokasyon.OlusturmaZamani);
        Assert.Equal(Simdi.ToUniversalTime(), lokasyon.GuncellemeZamani);
        Assert.Null(lokasyon.PasiflestirmeZamani);
    }

    [Fact]
    public void AracIcinOlustur_AracLokasyonuBagimsizKurar()
    {
        var aracId = Guid.CreateVersion7();

        var lokasyon = StokLokasyon.AracIcinOlustur(Guid.CreateVersion7(), aracId, Simdi);

        Assert.Equal(LokasyonTuru.Arac, lokasyon.Turu);
        Assert.Equal(aracId, lokasyon.AracId);
        Assert.Null(lokasyon.DepoId);
        Assert.Null(lokasyon.MusteriId);
    }

    [Fact]
    public void MusteriIcinOlustur_MusteriLokasyonuKurar()
    {
        var musteriId = Guid.CreateVersion7();

        var lokasyon = StokLokasyon.MusteriIcinOlustur(Guid.CreateVersion7(), musteriId, Simdi);

        Assert.Equal(LokasyonTuru.Musteri, lokasyon.Turu);
        Assert.Equal(musteriId, lokasyon.MusteriId);
        Assert.Null(lokasyon.DepoId);
        Assert.Null(lokasyon.AracId);
    }

    [Fact]
    public void Olustur_BosIsletmeKimligiyle_HataVerir()
    {
        Assert.Throws<ArgumentException>(
            () => StokLokasyon.DepoIcinOlustur(Guid.Empty, Guid.CreateVersion7(), Simdi));
    }

    [Fact]
    public void Olustur_BosHedefKimligiyle_HataVerir()
    {
        Assert.Throws<ArgumentException>(
            () => StokLokasyon.DepoIcinOlustur(Guid.CreateVersion7(), Guid.Empty, Simdi));
        Assert.Throws<ArgumentException>(
            () => StokLokasyon.AracIcinOlustur(Guid.CreateVersion7(), Guid.Empty, Simdi));
        Assert.Throws<ArgumentException>(
            () => StokLokasyon.MusteriIcinOlustur(Guid.CreateVersion7(), Guid.Empty, Simdi));
    }

    [Fact]
    public void Pasiflestir_IdempotentKalir()
    {
        var lokasyon = StokLokasyon.AracIcinOlustur(
            Guid.CreateVersion7(), Guid.CreateVersion7(), Simdi);
        var ilk = Simdi.AddMinutes(5);

        lokasyon.Pasiflestir(ilk);
        lokasyon.Pasiflestir(ilk.AddMinutes(10));

        Assert.Equal(ilk.ToUniversalTime(), lokasyon.PasiflestirmeZamani);
    }
}
