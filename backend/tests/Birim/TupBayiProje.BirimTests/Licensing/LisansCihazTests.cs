using TupBayiProje.Moduller.Licensing.Domain;
using Xunit;

namespace TupBayiProje.BirimTests.Licensing;

// TBP-166 SM-LIC-001 + SM-DEV-001: lisans ve cihaz makineleri yalniz tanimli
// gecisleri uygular; GeriAlindi terminaldir.
public sealed class LisansCihazTests
{
    private static Abonelik YeniAbonelik() => Abonelik.Baslat(
        Guid.CreateVersion7(), 14, 30, 7, 3, Simdi);

    private static readonly DateTimeOffset Simdi = new(2026, 12, 21, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Lisans_YasamDongusu_BeklemedeAktifAskidaAktifGeriAlindi()
    {
        var lisans = Lisans.Olustur(YeniAbonelik(), Simdi);
        Assert.Equal(LisansDurumu.Beklemede, lisans.Durum);

        lisans.Aktiflestir(Simdi);
        Assert.Equal(LisansDurumu.Aktif, lisans.Durum);

        lisans.AskiyaAl(Simdi);
        Assert.Equal(LisansDurumu.Askida, lisans.Durum);

        lisans.Aktiflestir(Simdi);
        Assert.Equal(LisansDurumu.Aktif, lisans.Durum);

        lisans.GeriAl(Simdi);
        Assert.Equal(LisansDurumu.GeriAlindi, lisans.Durum);
    }

    [Fact]
    public void Lisans_GeriAlindiTerminal_AktiflestirReddedilir()
    {
        var lisans = Lisans.Olustur(YeniAbonelik(), Simdi);
        lisans.GeriAl(Simdi); // Beklemede -> GeriAlindi (LIC-T04)

        var hata = Assert.Throws<InvalidOperationException>(() => lisans.Aktiflestir(Simdi));
        Assert.Contains(Lisans.HataKoduGecisGecersiz, hata.Message);
        Assert.Equal(LisansDurumu.GeriAlindi, lisans.Durum);
    }

    [Fact]
    public void Lisans_Beklemede_AskiyaAlinamaz()
    {
        var lisans = Lisans.Olustur(YeniAbonelik(), Simdi);

        var hata = Assert.Throws<InvalidOperationException>(() => lisans.AskiyaAl(Simdi));
        Assert.Contains(Lisans.HataKoduGecisGecersiz, hata.Message);
    }

    [Fact]
    public void Cihaz_YasamDongusu_KayitliAktifAskidaAktif()
    {
        var cihaz = Cihaz.Kaydet(Lisans.Olustur(YeniAbonelik(), Simdi), "kasa-1", Simdi);
        Assert.Equal(CihazDurumu.Kayitli, cihaz.Durum);

        cihaz.Aktiflestir(Simdi);
        Assert.Equal(CihazDurumu.Aktif, cihaz.Durum);
        Assert.Equal(Simdi, cihaz.AktivasyonZamani);

        cihaz.AskiyaAl(Simdi);
        Assert.Equal(CihazDurumu.Askida, cihaz.Durum);

        cihaz.Aktiflestir(Simdi);
        Assert.Equal(CihazDurumu.Aktif, cihaz.Durum);
    }

    [Fact]
    public void Cihaz_GeriAlindiTerminal_TekrarAktiveEdilemez()
    {
        var cihaz = Cihaz.Kaydet(Lisans.Olustur(YeniAbonelik(), Simdi), "kurye-telefon", Simdi);
        cihaz.Aktiflestir(Simdi);
        cihaz.GeriAl(Simdi.AddHours(1));

        var hata = Assert.Throws<InvalidOperationException>(() => cihaz.Aktiflestir(Simdi.AddHours(2)));
        Assert.Contains(Cihaz.HataKoduGecisGecersiz, hata.Message);
        Assert.Equal(CihazDurumu.GeriAlindi, cihaz.Durum);
        Assert.Equal(Simdi.AddHours(1), cihaz.GeriAlmaZamani);
    }

    [Fact]
    public void Cihaz_Kayitli_AskiyaAlinamaz()
    {
        var cihaz = Cihaz.Kaydet(Lisans.Olustur(YeniAbonelik(), Simdi), "kasa-2", Simdi);

        var hata = Assert.Throws<InvalidOperationException>(() => cihaz.AskiyaAl(Simdi));
        Assert.Contains(Cihaz.HataKoduGecisGecersiz, hata.Message);
    }
}
