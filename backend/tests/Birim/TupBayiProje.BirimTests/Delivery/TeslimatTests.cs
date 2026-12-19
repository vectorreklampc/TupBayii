using TupBayiProje.Moduller.Delivery.Domain;
using Xunit;

namespace TupBayiProje.BirimTests.Delivery;

// TBP-133 / SOT-DEL-001 + sozlesme 2.3: Teslimat aggregate kapali
// gecis kumesi, zaman guard'i ve terminal kilit kurallari.
public sealed class TeslimatTests
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 23, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void PlanlandiOlustur_AlanlariVeDurumuKurar()
    {
        var teslimat = Teslimat.PlanlandiOlustur(
            Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), Simdi);

        Assert.Equal(TeslimatDurumu.Planlandi, teslimat.Durum);
        Assert.Equal(Simdi.ToUniversalTime(), teslimat.OlusturmaZamani);
        Assert.Equal(Simdi.ToUniversalTime(), teslimat.GuncellemeZamani);
        Assert.Null(teslimat.KapanisZamani);
    }

    [Fact]
    public void DurumDegistir_SiralamaYoluyla_TerminalVeKapanisZamani()
    {
        var teslimat = Olustur();
        teslimat.DurumDegistir(TeslimatDurumu.Yuklendi, Simdi);
        teslimat.DurumDegistir(TeslimatDurumu.Yolda, Simdi.AddMinutes(1));
        teslimat.DurumDegistir(TeslimatDurumu.TeslimEdildi, Simdi.AddMinutes(2));

        Assert.Equal(TeslimatDurumu.TeslimEdildi, teslimat.Durum);
        Assert.Equal(Simdi.AddMinutes(2).ToUniversalTime(), teslimat.KapanisZamani);
    }

    [Theory]
    [InlineData(TeslimatDurumu.Yolda)]
    [InlineData(TeslimatDurumu.TeslimEdildi)]
    [InlineData(TeslimatDurumu.Basarisiz)]
    public void DurumDegistir_PlanlandidanAtlamaGecisleri_Reddeder(TeslimatDurumu hedef)
    {
        var teslimat = Olustur();
        var hata = Assert.Throws<InvalidOperationException>(
            () => teslimat.DurumDegistir(hedef, Simdi));
        Assert.Contains("TESLIMAT_DURUM", hata.Message);
        Assert.Equal(TeslimatDurumu.Planlandi, teslimat.Durum);
    }

    [Theory]
    [InlineData(TeslimatDurumu.Planlandi)]
    [InlineData(TeslimatDurumu.Yuklendi)]
    public void DurumDegistir_YoldanGecersizGecisler_Reddeder(TeslimatDurumu hedef)
    {
        var teslimat = Olustur();
        teslimat.DurumDegistir(TeslimatDurumu.Yuklendi, Simdi);
        teslimat.DurumDegistir(TeslimatDurumu.Yolda, Simdi.AddMinutes(1));

        var hata = Assert.Throws<InvalidOperationException>(
            () => teslimat.DurumDegistir(hedef, Simdi.AddMinutes(2)));
        Assert.Contains("TESLIMAT_DURUM", hata.Message);
        Assert.Equal(TeslimatDurumu.Yolda, teslimat.Durum);
    }

    [Theory]
    [InlineData(TeslimatDurumu.TeslimEdildi)]
    [InlineData(TeslimatDurumu.Basarisiz)]
    public void DurumDegistir_TerminaldenDonusYok_Reddeder(TeslimatDurumu terminal)
    {
        var teslimat = Olustur();
        teslimat.DurumDegistir(TeslimatDurumu.Yuklendi, Simdi);
        teslimat.DurumDegistir(TeslimatDurumu.Yolda, Simdi.AddMinutes(1));
        teslimat.DurumDegistir(terminal, Simdi.AddMinutes(2));

        var hata = Assert.Throws<InvalidOperationException>(
            () => teslimat.DurumDegistir(TeslimatDurumu.Yolda, Simdi.AddMinutes(3)));
        Assert.Contains("TESLIMAT_DURUM", hata.Message);
        Assert.Equal(terminal, teslimat.Durum);
    }

    [Fact]
    public void DurumDegistir_GeriTarih_MutasyonsuzZamanHatasi()
    {
        var teslimat = Olustur();
        var hata = Assert.Throws<ArgumentOutOfRangeException>(
            () => teslimat.DurumDegistir(
                TeslimatDurumu.Yuklendi, Simdi.AddMinutes(-1)));
        Assert.Contains("TESLIMAT_ZAMAN", hata.Message);
        Assert.Equal(TeslimatDurumu.Planlandi, teslimat.Durum);
    }

    [Fact]
    public void GoreveYenidenBagla_AktifTeslimatta_GorevBaglanir()
    {
        var teslimat = Olustur();
        var yeniGorev = Guid.CreateVersion7();

        teslimat.GoreveYenidenBagla(yeniGorev);

        Assert.Equal(yeniGorev, teslimat.GorevId);
        Assert.Equal(TeslimatDurumu.Planlandi, teslimat.Durum);
    }

    [Fact]
    public void GoreveYenidenBagla_TerminalTeslimatta_Reddeder()
    {
        var teslimat = Olustur();
        teslimat.DurumDegistir(TeslimatDurumu.Yuklendi, Simdi);
        teslimat.DurumDegistir(TeslimatDurumu.Yolda, Simdi.AddMinutes(1));
        teslimat.DurumDegistir(TeslimatDurumu.Basarisiz, Simdi.AddMinutes(2));
        var eski = teslimat.GorevId;

        var hata = Assert.Throws<InvalidOperationException>(
            () => teslimat.GoreveYenidenBagla(Guid.CreateVersion7()));
        Assert.Contains("TESLIMAT_DURUM", hata.Message);
        Assert.Equal(eski, teslimat.GorevId);
    }

    [Fact]
    public void IadeyiKapat_IlkCagri_KapanisZamaniYazar()
    {
        var teslimat = Olustur();

        teslimat.IadeyiKapat(Simdi.AddMinutes(30));

        Assert.Equal(Simdi.AddMinutes(30).ToUniversalTime(), teslimat.IadeKapanisZamani);
        Assert.Equal(TeslimatDurumu.Planlandi, teslimat.Durum);
    }

    [Fact]
    public void IadeyiKapat_TerminalTeslimatta_Yazar()
    {
        var teslimat = Olustur();
        teslimat.DurumDegistir(TeslimatDurumu.Yuklendi, Simdi);
        teslimat.DurumDegistir(TeslimatDurumu.Yolda, Simdi.AddMinutes(1));
        teslimat.DurumDegistir(TeslimatDurumu.TeslimEdildi, Simdi.AddMinutes(2));

        teslimat.IadeyiKapat(Simdi.AddMinutes(30));

        Assert.Equal(Simdi.AddMinutes(30).ToUniversalTime(), teslimat.IadeKapanisZamani);
        Assert.Equal(TeslimatDurumu.TeslimEdildi, teslimat.Durum);
    }

    [Fact]
    public void IadeyiKapat_IkinciCagri_ReplayNoOp()
    {
        var teslimat = Olustur();
        teslimat.IadeyiKapat(Simdi.AddMinutes(30));

        teslimat.IadeyiKapat(Simdi.AddMinutes(40));

        Assert.Equal(Simdi.AddMinutes(30).ToUniversalTime(), teslimat.IadeKapanisZamani);
    }

    private static Teslimat Olustur() =>
        Teslimat.PlanlandiOlustur(
            Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), Simdi);
}
