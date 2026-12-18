using TupBayiProje.Moduller.Inventory.Domain;
using Xunit;

namespace TupBayiProje.BirimTests.Inventory;

// TBP-110 / SOT-INV-004: sayim tutanaginin kapali durum makinesi ve
// kalem kurallari. Fark varsa yonetici onayina gider; farksiz sayim
// dogrudan Uygulandi'ya gecer.
public sealed class StokSayimTests
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 18, 11, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Olustur_GecerliDegerlerle_AcikTutanakKurar()
    {
        var isletmeId = Guid.CreateVersion7();
        var lokasyonId = Guid.CreateVersion7();

        var sayim = StokSayim.Olustur(isletmeId, lokasyonId, "  Yil sonu sayimi  ", Simdi);

        Assert.NotEqual(Guid.Empty, sayim.Id);
        Assert.Equal(isletmeId, sayim.IsletmeId);
        Assert.Equal(lokasyonId, sayim.LokasyonId);
        Assert.Equal(SayimDurumu.Acik, sayim.Durum);
        Assert.Equal("Yil sonu sayimi", sayim.Gerekce);
        Assert.Equal(Simdi.ToUniversalTime(), sayim.OlusturmaZamani);
        Assert.Null(sayim.GondermeZamani);
        Assert.Null(sayim.OnayZamani);
        Assert.Null(sayim.UygulamaZamani);
        Assert.Null(sayim.IptalZamani);
        Assert.Empty(sayim.Kalemler);
    }

    [Fact]
    public void Olustur_BosKimlikleriReddeder()
    {
        Assert.Throws<ArgumentException>(
            () => StokSayim.Olustur(Guid.Empty, Guid.CreateVersion7(), null, Simdi));
        Assert.Throws<ArgumentException>(
            () => StokSayim.Olustur(Guid.CreateVersion7(), Guid.Empty, null, Simdi));
    }

    [Fact]
    public void Olustur_BicimsizGerekceyiReddeder()
    {
        var isletmeId = Guid.CreateVersion7();
        var lokasyonId = Guid.CreateVersion7();

        Assert.Throws<ArgumentException>(
            () => StokSayim.Olustur(isletmeId, lokasyonId, "   ", Simdi));
        Assert.Throws<ArgumentException>(
            () => StokSayim.Olustur(
                isletmeId, lokasyonId, new string('a', StokSayim.GerekceAzamiUzunlugu + 1), Simdi));
    }

    [Fact]
    public void KalemEkle_FarkiVeSatirlariKurar()
    {
        var sayim = SayimOlustur();
        var turuId = Guid.CreateVersion7();

        var kalem = sayim.KalemEkle(turuId, StokDurumu.Dolu, 98, 100);
        var ikinci = sayim.KalemEkle(turuId, StokDurumu.Bos, 42, 40);

        Assert.Equal(sayim.Id, kalem.SayimId);
        Assert.Equal(sayim.IsletmeId, kalem.IsletmeId);
        Assert.Equal(-2, kalem.Fark);
        Assert.Equal(2, ikinci.Fark);
        Assert.Equal(2, sayim.Kalemler.Count);
    }

    [Fact]
    public void KalemEkle_AyniTuruVeDurumIcinIkinciSatiriReddeder()
    {
        var sayim = SayimOlustur();
        var turuId = Guid.CreateVersion7();
        sayim.KalemEkle(turuId, StokDurumu.Dolu, 98, 100);

        Assert.Throws<InvalidOperationException>(
            () => sayim.KalemEkle(turuId, StokDurumu.Dolu, 99, 100));
        // Ayni turun farkli durumu ayri satirdir.
        sayim.KalemEkle(turuId, StokDurumu.Bos, 42, 40);
    }

    [Fact]
    public void KalemEkle_GecersizDegerleriReddeder()
    {
        var sayim = SayimOlustur();
        var turuId = Guid.CreateVersion7();

        Assert.Throws<ArgumentException>(
            () => sayim.KalemEkle(Guid.Empty, StokDurumu.Dolu, 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => sayim.KalemEkle(turuId, (StokDurumu)99, 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => sayim.KalemEkle(turuId, StokDurumu.Dolu, -1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => sayim.KalemEkle(turuId, StokDurumu.Dolu, 1, -1));
    }

    [Fact]
    public void OnayaGonder_FarkliSayimiOnayBekliyoraTasir()
    {
        var sayim = FarkliSayimOlustur();

        sayim.OnayaGonder(Simdi.AddMinutes(5), gerekceZorunlu: false);

        Assert.Equal(SayimDurumu.OnayBekliyor, sayim.Durum);
        Assert.Equal(Simdi.AddMinutes(5).ToUniversalTime(), sayim.GondermeZamani);
        Assert.Null(sayim.OnayZamani);
        Assert.Null(sayim.UygulamaZamani);
    }

    [Fact]
    public void OnayaGonder_FarksizSayimiDogrudanUygulandiYapar()
    {
        var sayim = SayimOlustur();
        sayim.KalemEkle(Guid.CreateVersion7(), StokDurumu.Dolu, 100, 100);

        sayim.OnayaGonder(Simdi.AddMinutes(5), gerekceZorunlu: true);

        Assert.Equal(SayimDurumu.Uygulandi, sayim.Durum);
        Assert.NotNull(sayim.GondermeZamani);
        Assert.Equal(sayim.GondermeZamani, sayim.UygulamaZamani);
        Assert.Null(sayim.OnayZamani);
    }

    [Fact]
    public void OnayaGonder_GerekceZorunluFarkliSayimdaGerekcesizReddeder()
    {
        var sayim = SayimOlustur();
        sayim.KalemEkle(Guid.CreateVersion7(), StokDurumu.Dolu, 98, 100);

        Assert.Throws<InvalidOperationException>(
            () => sayim.OnayaGonder(Simdi, gerekceZorunlu: true));
        Assert.Equal(SayimDurumu.Acik, sayim.Durum);
        // Zorunlu degilse ayni sayim gonderilebilir.
        sayim.OnayaGonder(Simdi, gerekceZorunlu: false);
        Assert.Equal(SayimDurumu.OnayBekliyor, sayim.Durum);
    }

    [Fact]
    public void OnayaGonder_BosVeyaAcikOlmayanSayimiReddeder()
    {
        var sayim = SayimOlustur();
        Assert.Throws<InvalidOperationException>(
            () => sayim.OnayaGonder(Simdi, gerekceZorunlu: false));

        var ikinci = FarkliSayimOlustur();
        ikinci.OnayaGonder(Simdi, gerekceZorunlu: false);
        Assert.Throws<InvalidOperationException>(
            () => ikinci.OnayaGonder(Simdi, gerekceZorunlu: false));
    }

    [Fact]
    public void Onayla_YalnizOnayBekleyeniOnaylar()
    {
        var sayim = FarkliSayimOlustur();
        Assert.Throws<InvalidOperationException>(() => sayim.Onayla(Simdi));

        sayim.OnayaGonder(Simdi, gerekceZorunlu: false);
        sayim.Onayla(Simdi.AddMinutes(10));

        Assert.Equal(SayimDurumu.Onaylandi, sayim.Durum);
        Assert.Equal(Simdi.AddMinutes(10).ToUniversalTime(), sayim.OnayZamani);
        Assert.Throws<InvalidOperationException>(() => sayim.Onayla(Simdi));
    }

    [Fact]
    public void UygulamaTamamlandi_YalnizOnayliSayimiKapatir()
    {
        var sayim = FarkliSayimOlustur();
        Assert.Throws<InvalidOperationException>(() => sayim.UygulamaTamamlandi(Simdi));

        sayim.OnayaGonder(Simdi, gerekceZorunlu: false);
        Assert.Throws<InvalidOperationException>(() => sayim.UygulamaTamamlandi(Simdi));

        sayim.Onayla(Simdi.AddMinutes(10));
        sayim.UygulamaTamamlandi(Simdi.AddMinutes(20));

        Assert.Equal(SayimDurumu.Uygulandi, sayim.Durum);
        Assert.Equal(Simdi.AddMinutes(20).ToUniversalTime(), sayim.UygulamaZamani);
    }

    [Fact]
    public void IptalEt_TerminalDisiDurumlariIptalEder()
    {
        var acik = SayimOlustur();
        acik.IptalEt(Simdi);
        Assert.Equal(SayimDurumu.Iptal, acik.Durum);
        Assert.NotNull(acik.IptalZamani);

        var bekleyen = FarkliSayimOlustur();
        bekleyen.OnayaGonder(Simdi, gerekceZorunlu: false);
        bekleyen.IptalEt(Simdi);
        Assert.Equal(SayimDurumu.Iptal, bekleyen.Durum);

        var onayli = FarkliSayimOlustur();
        onayli.OnayaGonder(Simdi, gerekceZorunlu: false);
        onayli.Onayla(Simdi);
        onayli.IptalEt(Simdi);
        Assert.Equal(SayimDurumu.Iptal, onayli.Durum);
    }

    [Fact]
    public void IptalEt_TerminalDurumlariReddeder()
    {
        var iptal = SayimOlustur();
        iptal.IptalEt(Simdi);
        Assert.Throws<InvalidOperationException>(() => iptal.IptalEt(Simdi));

        var uygulanmis = SayimOlustur();
        uygulanmis.KalemEkle(Guid.CreateVersion7(), StokDurumu.Dolu, 100, 100);
        uygulanmis.OnayaGonder(Simdi, gerekceZorunlu: false);
        Assert.Throws<InvalidOperationException>(() => uygulanmis.IptalEt(Simdi));
    }

    [Fact]
    public void KalemEkle_AcikOlmayanSayimdaReddeder()
    {
        var sayim = FarkliSayimOlustur();
        sayim.OnayaGonder(Simdi, gerekceZorunlu: false);

        Assert.Throws<InvalidOperationException>(
            () => sayim.KalemEkle(Guid.CreateVersion7(), StokDurumu.Bos, 1, 1));
    }

    private static StokSayim SayimOlustur() =>
        StokSayim.Olustur(Guid.CreateVersion7(), Guid.CreateVersion7(), null, Simdi);

    private static StokSayim FarkliSayimOlustur(string gerekce = "Fiziksel sayim farki")
    {
        var sayim = StokSayim.Olustur(
            Guid.CreateVersion7(), Guid.CreateVersion7(), gerekce, Simdi);
        sayim.KalemEkle(Guid.CreateVersion7(), StokDurumu.Dolu, 98, 100);
        return sayim;
    }
}
