using TupBayiProje.Moduller.Orders.Domain;
using Xunit;

namespace TupBayiProje.BirimTests.Orders;

// TBP-132 / SOT-ORD-002: TeslimatGorevi aggregate'i birim kurallari —
// kapali gecis haritasi, atama snapshot'i, zaman sirasi ve bos-kimlik
// reddi.
public sealed class TeslimatGoreviTests
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 23, 9, 0, 0, TimeSpan.Zero);

    private static TeslimatGorevi YeniGorev() =>
        TeslimatGorevi.BekleyenOlustur(Guid.CreateVersion7(), Guid.CreateVersion7(), Simdi);

    [Fact]
    public void BekleyenOlustur_GecerliGirdi_BekliyorDurumundaDogar()
    {
        var gorev = YeniGorev();

        Assert.Equal(GorevDurumu.Bekliyor, gorev.Durum);
        Assert.Null(gorev.KuryeId);
        Assert.Null(gorev.AracId);
        Assert.Null(gorev.AracLokasyonId);
        Assert.Null(gorev.GerekliKapasiteKg);
        Assert.Null(gorev.KapanisZamani);
        Assert.Equal(Simdi.ToUniversalTime(), gorev.OlusturmaZamani);
    }

    [Fact]
    public void BekleyenOlustur_BosIsletme_Reddedilir()
    {
        Assert.Throws<ArgumentException>(() =>
            TeslimatGorevi.BekleyenOlustur(Guid.Empty, Guid.CreateVersion7(), Simdi));
    }

    [Fact]
    public void BekleyenOlustur_BosSiparis_Reddedilir()
    {
        Assert.Throws<ArgumentException>(() =>
            TeslimatGorevi.BekleyenOlustur(Guid.CreateVersion7(), Guid.Empty, Simdi));
    }

    [Fact]
    public void Ata_GecerliGirdi_AtamaSnapshotiYazar()
    {
        var gorev = YeniGorev();
        var kurye = Guid.CreateVersion7();
        var arac = Guid.CreateVersion7();
        var lokasyon = Guid.CreateVersion7();
        var simdi = Simdi.AddMinutes(10);

        gorev.Ata(kuryeId: kurye, aracId: arac, aracLokasyonId: lokasyon,
            gerekliKapasiteKg: 24m, simdi: simdi);

        Assert.Equal(GorevDurumu.Atandi, gorev.Durum);
        Assert.Equal(kurye, gorev.KuryeId);
        Assert.Equal(arac, gorev.AracId);
        Assert.Equal(lokasyon, gorev.AracLokasyonId);
        Assert.Equal(24m, gorev.GerekliKapasiteKg);
        Assert.Equal(simdi.ToUniversalTime(), gorev.GuncellemeZamani);
        Assert.Null(gorev.KapanisZamani);
    }

    [Fact]
    public void Ata_AtandiDurumunda_TekrarAtamaReddedilir()
    {
        var gorev = YeniGorev();
        gorev.Ata(Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(),
            24m, Simdi.AddMinutes(1));

        var hata = Assert.Throws<InvalidOperationException>(() =>
            gorev.Ata(Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(),
                24m, Simdi.AddMinutes(2)));

        Assert.Contains("GOREV_DURUM", hata.Message);
    }

    [Fact]
    public void Ata_GeriTarih_StateMutasyonsuzReddedilir()
    {
        var gorev = YeniGorev();

        var hata = Assert.Throws<ArgumentOutOfRangeException>(() =>
            gorev.Ata(Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(),
                10m, Simdi.AddMinutes(-1)));

        Assert.Contains("GOREV_ZAMAN", hata.Message);
        Assert.Equal(GorevDurumu.Bekliyor, gorev.Durum);
        Assert.Null(gorev.KuryeId);
    }

    [Fact]
    public void DurumDegistir_AtandidanTerminale_KapanisZamaniYazar()
    {
        var gorev = YeniGorev();
        gorev.Ata(Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(),
            10m, Simdi.AddMinutes(1));

        gorev.DurumDegistir(GorevDurumu.Tamamlandi, Simdi.AddMinutes(5));

        Assert.Equal(GorevDurumu.Tamamlandi, gorev.Durum);
        Assert.Equal(Simdi.AddMinutes(5).ToUniversalTime(), gorev.KapanisZamani);
    }

    [Theory]
    [InlineData(GorevDurumu.Tamamlandi)]
    [InlineData(GorevDurumu.Basarisiz)]
    [InlineData(GorevDurumu.Bekliyor)]
    public void DurumDegistir_BekliyordanGecersizHedef_Reddedilir(GorevDurumu hedef)
    {
        var gorev = YeniGorev();

        var hata = Assert.Throws<InvalidOperationException>(() =>
            gorev.DurumDegistir(hedef, Simdi.AddMinutes(1)));

        Assert.Contains("GOREV_DURUM", hata.Message);
        Assert.Equal(GorevDurumu.Bekliyor, gorev.Durum);
    }

    [Fact]
    public void DurumDegistir_TerminaldenCikis_Reddedilir()
    {
        var gorev = YeniGorev();
        gorev.DurumDegistir(GorevDurumu.Iptal, Simdi.AddMinutes(1));

        Assert.Throws<InvalidOperationException>(() =>
            gorev.DurumDegistir(GorevDurumu.Atandi, Simdi.AddMinutes(2)));
    }

    [Fact]
    public void IadeyiKapat_TerminalGorevde_KapanisZamaniYazar()
    {
        var gorev = YeniGorev();
        gorev.Ata(Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(),
            10m, Simdi.AddMinutes(1));
        gorev.DurumDegistir(GorevDurumu.Tamamlandi, Simdi.AddMinutes(5));

        gorev.IadeyiKapat(Simdi.AddMinutes(30));

        Assert.Equal(Simdi.AddMinutes(30).ToUniversalTime(), gorev.IadeKapanisZamani);
    }

    [Theory]
    [InlineData(GorevDurumu.Iptal)]
    [InlineData(GorevDurumu.Basarisiz)]
    public void IadeyiKapat_IptalVeBasarisizGorevde_Yazar(GorevDurumu terminal)
    {
        var gorev = YeniGorev();
        gorev.Ata(Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(),
            10m, Simdi.AddMinutes(1));
        gorev.DurumDegistir(terminal, Simdi.AddMinutes(5));

        gorev.IadeyiKapat(Simdi.AddMinutes(30));

        Assert.NotNull(gorev.IadeKapanisZamani);
    }

    [Theory]
    [InlineData(GorevDurumu.Bekliyor)]
    [InlineData(GorevDurumu.Atandi)]
    public void IadeyiKapat_AktifGorevde_Reddedilir(GorevDurumu hedef)
    {
        var gorev = YeniGorev();
        if (hedef == GorevDurumu.Atandi)
        {
            gorev.Ata(Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(),
                10m, Simdi.AddMinutes(1));
        }

        var hata = Assert.Throws<InvalidOperationException>(
            () => gorev.IadeyiKapat(Simdi.AddMinutes(30)));
        Assert.Contains("GOREV_DURUM", hata.Message);
        Assert.Null(gorev.IadeKapanisZamani);
    }

    [Fact]
    public void IadeyiKapat_IkinciCagri_ReplayNoOp()
    {
        var gorev = YeniGorev();
        gorev.Ata(Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(),
            10m, Simdi.AddMinutes(1));
        gorev.DurumDegistir(GorevDurumu.Tamamlandi, Simdi.AddMinutes(5));
        gorev.IadeyiKapat(Simdi.AddMinutes(30));

        gorev.IadeyiKapat(Simdi.AddMinutes(40));

        Assert.Equal(Simdi.AddMinutes(30).ToUniversalTime(), gorev.IadeKapanisZamani);
    }
}
