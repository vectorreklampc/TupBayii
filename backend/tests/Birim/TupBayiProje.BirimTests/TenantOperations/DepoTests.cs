using TupBayiProje.Moduller.TenantOperations.Domain;
using Xunit;

namespace TupBayiProje.BirimTests.TenantOperations;

// TBP-87 / SOT-OPS-002: depo domaini, depo turu kapali kumesi ve tur-sube tutarlilik kurallari.
public sealed class DepoTests
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 12, 11, 0, 0, TimeSpan.Zero);
    private static readonly Guid IsletmeId = Guid.CreateVersion7();
    private static readonly Guid SubeId = Guid.CreateVersion7();

    [Fact]
    public void Olustur_AnaDepo_V7KimlikVeTurAtar()
    {
        var depo = Depo.Olustur(IsletmeId, null, "  Ana Depo  ", DepoTuru.AnaDepo, Simdi);

        Assert.NotEqual(Guid.Empty, depo.Id);
        Assert.Equal(7, depo.Id.Version);
        Assert.Equal(IsletmeId, depo.IsletmeId);
        Assert.Null(depo.SubeId);
        Assert.Equal("Ana Depo", depo.Ad);
        Assert.Equal(DepoTuru.AnaDepo, depo.Turu);
        Assert.Null(depo.PasiflestirmeZamani);
        Assert.Equal(Simdi, depo.OlusturmaZamani);
        Assert.Equal(Simdi, depo.GuncellemeZamani);
    }

    [Fact]
    public void Olustur_SubeDepo_SubeKimligiZorunlu()
    {
        var depo = Depo.Olustur(IsletmeId, SubeId, "Sube Deposu", DepoTuru.SubeDepo, Simdi);
        Assert.Equal(SubeId, depo.SubeId);
        Assert.Equal(DepoTuru.SubeDepo, depo.Turu);
    }

    [Fact]
    public void Olustur_SubeDepoSubesiz_Reddeder() =>
        Assert.Throws<ArgumentException>(
            () => Depo.Olustur(IsletmeId, null, "Depo", DepoTuru.SubeDepo, Simdi));

    [Fact]
    public void Olustur_SubeDepoBosSubeKimligi_Reddeder() =>
        Assert.Throws<ArgumentException>(
            () => Depo.Olustur(IsletmeId, Guid.Empty, "Depo", DepoTuru.SubeDepo, Simdi));

    [Theory]
    [InlineData(DepoTuru.AnaDepo)]
    [InlineData(DepoTuru.AracDepo)]
    public void Olustur_SubeOlmayanTurSubeKimligiyle_Reddeder(DepoTuru turu) =>
        Assert.Throws<ArgumentException>(
            () => Depo.Olustur(IsletmeId, SubeId, "Depo", turu, Simdi));

    [Fact]
    public void Olustur_BosIsletmeKimligi_Reddeder() =>
        Assert.Throws<ArgumentException>(
            () => Depo.Olustur(Guid.Empty, null, "Depo", DepoTuru.AnaDepo, Simdi));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Olustur_BosAd_Reddeder(string ad) =>
        Assert.Throws<ArgumentException>(() => Depo.Olustur(IsletmeId, null, ad, DepoTuru.AnaDepo, Simdi));

    [Fact]
    public void Guncelle_TuruSubeUyumu_Zorlanir()
    {
        var depo = Depo.Olustur(IsletmeId, null, "Depo", DepoTuru.AnaDepo, Simdi);
        var sonra = Simdi.AddMinutes(5);

        depo.Guncelle("Sube Deposu", DepoTuru.SubeDepo, SubeId, sonra);
        Assert.Equal(DepoTuru.SubeDepo, depo.Turu);
        Assert.Equal(SubeId, depo.SubeId);
        Assert.Equal(sonra, depo.GuncellemeZamani);

        Assert.Throws<ArgumentException>(() => depo.Guncelle("Ad", DepoTuru.SubeDepo, null, sonra));
        Assert.Throws<ArgumentException>(() => depo.Guncelle("Ad", DepoTuru.AnaDepo, SubeId, sonra));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => depo.Guncelle("Ad", (DepoTuru)99, null, sonra));
    }

    [Fact]
    public void Pasiflestir_TekrarCagri_IlkZamaniKorur()
    {
        var depo = Depo.Olustur(IsletmeId, null, "Depo", DepoTuru.AracDepo, Simdi);
        var ilk = Simdi.AddMinutes(1);
        var ikinci = Simdi.AddMinutes(2);

        depo.Pasiflestir(ilk);
        depo.Pasiflestir(ikinci);

        Assert.Equal(ilk, depo.PasiflestirmeZamani);
    }
}
