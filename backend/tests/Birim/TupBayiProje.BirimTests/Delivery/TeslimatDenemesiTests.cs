using TupBayiProje.Moduller.Delivery.Domain;
using Xunit;

namespace TupBayiProje.BirimTests.Delivery;

// TBP-134 / SOT-DEL-001 + sozlesme 2.3: teslimat denemesi kapali
// gecis kumesi, tek-aktif-deneme kurali ve terminal kilit.
public sealed class TeslimatDenemesiTests
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 23, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void DenemeAc_IlkCagri_SiraBirVeAcikDeneme()
    {
        var teslimat = Olustur();
        var deneme = teslimat.DenemeAc(Simdi);

        Assert.Equal(1, deneme.Sira);
        Assert.Equal(DenemeDurumu.Acik, deneme.Durum);
        Assert.Equal(teslimat.Id, deneme.TeslimatId);
        Assert.Equal(teslimat.IsletmeId, deneme.IsletmeId);
        Assert.Null(deneme.KapanisZamani);
        Assert.Same(deneme, teslimat.AktifDeneme());
    }

    [Fact]
    public void DenemeAc_AktifDenemeVarken_IkinciAcilamaz()
    {
        var teslimat = Olustur();
        teslimat.DenemeAc(Simdi);

        var hata = Assert.Throws<InvalidOperationException>(
            () => teslimat.DenemeAc(Simdi.AddMinutes(1)));
        Assert.Contains("DENEME_AKTIF", hata.Message);
        Assert.Single(teslimat.Denemeler);
    }

    [Fact]
    public void DenemeAc_OncekiDenemeTerminalde_SiraArtar()
    {
        var teslimat = Olustur();
        var ilk = teslimat.DenemeAc(Simdi);
        ilk.DurumDegistir(DenemeDurumu.Yolda, Simdi.AddMinutes(1));
        ilk.DurumDegistir(DenemeDurumu.Basarisiz, Simdi.AddMinutes(2));

        var ikinci = teslimat.DenemeAc(Simdi.AddMinutes(3));

        Assert.Equal(2, ikinci.Sira);
        Assert.Equal(DenemeDurumu.Acik, ikinci.Durum);
        Assert.Equal(2, teslimat.Denemeler.Count);
        Assert.Same(ikinci, teslimat.AktifDeneme());
    }

    [Theory]
    [InlineData(TeslimatDurumu.TeslimEdildi)]
    [InlineData(TeslimatDurumu.Basarisiz)]
    public void DenemeAc_TerminalTeslimatta_Reddeder(TeslimatDurumu terminal)
    {
        var teslimat = Olustur();
        teslimat.DurumDegistir(TeslimatDurumu.Yuklendi, Simdi);
        teslimat.DurumDegistir(TeslimatDurumu.Yolda, Simdi.AddMinutes(1));
        teslimat.DurumDegistir(terminal, Simdi.AddMinutes(2));

        var hata = Assert.Throws<InvalidOperationException>(
            () => teslimat.DenemeAc(Simdi.AddMinutes(3)));
        Assert.Contains("TESLIMAT_DURUM", hata.Message);
    }

    [Fact]
    public void DurumDegistir_AciktanYoldaya_Gecer()
    {
        var deneme = Olustur().DenemeAc(Simdi);
        deneme.DurumDegistir(DenemeDurumu.Yolda, Simdi.AddMinutes(1));

        Assert.Equal(DenemeDurumu.Yolda, deneme.Durum);
        Assert.Null(deneme.KapanisZamani);
    }

    [Theory]
    [InlineData(DenemeDurumu.TeslimEdildi)]
    [InlineData(DenemeDurumu.Basarisiz)]
    [InlineData(DenemeDurumu.IptalEdildi)]
    public void DurumDegistir_YoldanTerminallere_GecerKapanisYazar(DenemeDurumu hedef)
    {
        var deneme = Olustur().DenemeAc(Simdi);
        deneme.DurumDegistir(DenemeDurumu.Yolda, Simdi.AddMinutes(1));
        deneme.DurumDegistir(hedef, Simdi.AddMinutes(2));

        Assert.Equal(hedef, deneme.Durum);
        Assert.Equal(Simdi.AddMinutes(2).ToUniversalTime(), deneme.KapanisZamani);
    }

    [Theory]
    [InlineData(DenemeDurumu.TeslimEdildi)]
    [InlineData(DenemeDurumu.Basarisiz)]
    [InlineData(DenemeDurumu.Acik)]
    public void DurumDegistir_AciktanAtlamaGecisleri_Reddeder(DenemeDurumu hedef)
    {
        var deneme = Olustur().DenemeAc(Simdi);

        var hata = Assert.Throws<InvalidOperationException>(
            () => deneme.DurumDegistir(hedef, Simdi.AddMinutes(1)));
        Assert.Contains("DENEME_DURUM", hata.Message);
        Assert.Equal(DenemeDurumu.Acik, deneme.Durum);
    }

    [Fact]
    public void DurumDegistir_TerminaldenDonusYok_Reddeder()
    {
        var deneme = Olustur().DenemeAc(Simdi);
        deneme.DurumDegistir(DenemeDurumu.Yolda, Simdi.AddMinutes(1));
        deneme.DurumDegistir(DenemeDurumu.Basarisiz, Simdi.AddMinutes(2));

        var hata = Assert.Throws<InvalidOperationException>(
            () => deneme.DurumDegistir(DenemeDurumu.Yolda, Simdi.AddMinutes(3)));
        Assert.Contains("DENEME_DURUM", hata.Message);
        Assert.Equal(DenemeDurumu.Basarisiz, deneme.Durum);
    }

    [Fact]
    public void TeslimEt_YoldaDenemede_KanitVeKapanisYazar()
    {
        var deneme = Olustur().DenemeAc(Simdi);
        deneme.DurumDegistir(DenemeDurumu.Yolda, Simdi.AddMinutes(1));

        deneme.TeslimEt(Simdi.AddMinutes(2), alinanBosAdet: 2, notMetni: "imza alindi");

        Assert.Equal(DenemeDurumu.TeslimEdildi, deneme.Durum);
        Assert.Equal(2, deneme.AlinanBosAdet);
        Assert.Equal("imza alindi", deneme.NotMetni);
        Assert.Equal(Simdi.AddMinutes(2).ToUniversalTime(), deneme.KapanisZamani);
    }

    [Fact]
    public void TeslimEt_SifirBosVeNotsuz_KanitSifirKalir()
    {
        var deneme = Olustur().DenemeAc(Simdi);
        deneme.DurumDegistir(DenemeDurumu.Yolda, Simdi.AddMinutes(1));

        deneme.TeslimEt(Simdi.AddMinutes(2), alinanBosAdet: 0, notMetni: null);

        Assert.Equal(0, deneme.AlinanBosAdet);
        Assert.Null(deneme.NotMetni);
    }

    [Theory]
    [InlineData(DenemeDurumu.Acik)]
    [InlineData(DenemeDurumu.Basarisiz)]
    [InlineData(DenemeDurumu.IptalEdildi)]
    public void TeslimEt_YoldaDisiDeneme_ReddederVeMutasyonYok(DenemeDurumu durum)
    {
        var deneme = Olustur().DenemeAc(Simdi);
        if (durum == DenemeDurumu.Basarisiz || durum == DenemeDurumu.IptalEdildi)
        {
            deneme.DurumDegistir(DenemeDurumu.Yolda, Simdi.AddMinutes(1));
            deneme.DurumDegistir(durum, Simdi.AddMinutes(2));
        }

        var hata = Assert.Throws<InvalidOperationException>(
            () => deneme.TeslimEt(Simdi.AddMinutes(3), alinanBosAdet: 1, notMetni: null));
        Assert.Contains("DENEME_DURUM", hata.Message);
        Assert.Equal(durum, deneme.Durum);
        Assert.Null(deneme.AlinanBosAdet);
    }

    [Fact]
    public void TeslimEt_NegatifBos_ReddederVeDurumYoldaKalir()
    {
        var deneme = Olustur().DenemeAc(Simdi);
        deneme.DurumDegistir(DenemeDurumu.Yolda, Simdi.AddMinutes(1));

        var hata = Assert.Throws<ArgumentOutOfRangeException>(
            () => deneme.TeslimEt(Simdi.AddMinutes(2), alinanBosAdet: -1, notMetni: null));
        Assert.Contains("DENEME_KANIT", hata.Message);
        Assert.Equal(DenemeDurumu.Yolda, deneme.Durum);
        Assert.Null(deneme.AlinanBosAdet);
    }

    [Fact]
    public void DurumDegistir_GeriTarih_MutasyonsuzZamanHatasi()
    {
        var deneme = Olustur().DenemeAc(Simdi);

        var hata = Assert.Throws<ArgumentOutOfRangeException>(
            () => deneme.DurumDegistir(
                DenemeDurumu.Yolda, Simdi.AddMinutes(-1)));
        Assert.Contains("DENEME_ZAMAN", hata.Message);
        Assert.Equal(DenemeDurumu.Acik, deneme.Durum);
    }

    private static Teslimat Olustur() =>
        Teslimat.PlanlandiOlustur(
            Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), Simdi);
}
