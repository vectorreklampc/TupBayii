using TupBayiProje.Moduller.Tenancy.Domain;
using Xunit;

namespace TupBayiProje.BirimTests.Tenancy;

// TBP-61 / SM-TEN-001: provisioning is makinesi yalniz tanimli gecisleri uygular;
// tanimlanmamis gecis state degistirmeden kararli PRV_GECIS_GECERSIZ hatasi uretir.
public sealed class TenantProvisioningIsiTests
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 10, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void KuyrugaAl_YeniIs_KuyruktaBaslarVeUuidV7Tasir()
    {
        var tenantId = Guid.CreateVersion7();

        var isi = TenantProvisioningIsi.KuyrugaAl(tenantId, Simdi);

        Assert.Equal(7, isi.Id.Version);
        Assert.Equal(tenantId, isi.TenantId);
        Assert.Equal(ProvisioningDurumu.Kuyrukta, isi.Durum);
        Assert.Equal(0, isi.DenemeSayisi);
        Assert.Null(isi.SonHataKodu);
        Assert.Equal(Simdi, isi.OlusturmaZamani);
        Assert.Equal(Simdi, isi.GuncellemeZamani);
    }

    [Fact]
    public void KuyrugaAl_BosTenant_Reddeder()
    {
        Assert.Throws<ArgumentException>(() => TenantProvisioningIsi.KuyrugaAl(Guid.Empty, Simdi));
    }

    [Fact]
    public void CalistirmayaAl_KuyruktakiIsi_CalisiyorYapar()
    {
        var isi = TenantProvisioningIsi.KuyrugaAl(Guid.CreateVersion7(), Simdi);

        isi.CalistirmayaAl(Simdi.AddMinutes(1));

        Assert.Equal(ProvisioningDurumu.Calisiyor, isi.Durum);
        Assert.Equal(Simdi.AddMinutes(1), isi.GuncellemeZamani);
    }

    [Fact]
    public void Tamamla_CalisanIsi_TerminalDurumaGoturur()
    {
        var isi = CalisiyorOlanIs();

        isi.Tamamla(Simdi.AddMinutes(2));

        Assert.Equal(ProvisioningDurumu.Tamamlandi, isi.Durum);
    }

    [Fact]
    public void HataIleDusur_DenemeyiSayarVeHataKodunuTutar()
    {
        var isi = CalisiyorOlanIs();

        isi.HataIleDusur("PRV_DB_BAGLANTI", Simdi.AddMinutes(2));

        Assert.Equal(ProvisioningDurumu.Hatali, isi.Durum);
        Assert.Equal(1, isi.DenemeSayisi);
        Assert.Equal("PRV_DB_BAGLANTI", isi.SonHataKodu);
    }

    [Fact]
    public void TekrarKuyrugaAl_HataliIsi_KuyrugaDondurur()
    {
        var isi = CalisiyorOlanIs();
        isi.HataIleDusur("PRV_DB_BAGLANTI", Simdi.AddMinutes(2));

        isi.TekrarKuyrugaAl(Simdi.AddMinutes(3));

        Assert.Equal(ProvisioningDurumu.Kuyrukta, isi.Durum);
        Assert.Equal(1, isi.DenemeSayisi);
    }

    [Fact]
    public void HataliKuyrukDongusu_DenemeSayisiniBirikimliTutar()
    {
        var isi = CalisiyorOlanIs();
        isi.HataIleDusur("PRV_DB_BAGLANTI", Simdi.AddMinutes(2));
        isi.TekrarKuyrugaAl(Simdi.AddMinutes(3));
        isi.CalistirmayaAl(Simdi.AddMinutes(4));

        isi.HataIleDusur("PRV_DB_BAGLANTI", Simdi.AddMinutes(5));

        Assert.Equal(ProvisioningDurumu.Hatali, isi.Durum);
        Assert.Equal(2, isi.DenemeSayisi);
    }

    [Fact]
    public void BasarisizYap_HataliIsi_TerminalDurumaGoturur()
    {
        var isi = CalisiyorOlanIs();
        isi.HataIleDusur("PRV_DB_BAGLANTI", Simdi.AddMinutes(2));

        isi.BasarisizYap("PRV_DENEME_LIMITI", Simdi.AddMinutes(3));

        Assert.Equal(ProvisioningDurumu.Basarisiz, isi.Durum);
        Assert.Equal("PRV_DENEME_LIMITI", isi.SonHataKodu);
    }

    [Fact]
    public void IptalEt_KuyruktakiIsi_TerminalDurumaGoturur()
    {
        var isi = TenantProvisioningIsi.KuyrugaAl(Guid.CreateVersion7(), Simdi);

        isi.IptalEt(Simdi.AddMinutes(1));

        Assert.Equal(ProvisioningDurumu.IptalEdildi, isi.Durum);
    }

    [Theory]
    [InlineData(nameof(InvalidTransition.Tamamla))]
    [InlineData(nameof(InvalidTransition.Hata))]
    [InlineData(nameof(InvalidTransition.KuyrugaAl))]
    [InlineData(nameof(InvalidTransition.Basarisiz))]
    public void Kuyrukta_UygunsuzGecis_StateBirakmadanReddeder(string gecis)
    {
        var isi = TenantProvisioningIsi.KuyrugaAl(Guid.CreateVersion7(), Simdi);

        var hata = Assert.Throws<InvalidOperationException>(() => Uygula(isi, gecis));

        Assert.Contains(TenantProvisioningIsi.HataKoduGecisGecersiz, hata.Message, StringComparison.Ordinal);
        Assert.Equal(ProvisioningDurumu.Kuyrukta, isi.Durum);
        Assert.Equal(0, isi.DenemeSayisi);
    }

    [Theory]
    [InlineData(nameof(InvalidTransition.Iptal))]
    [InlineData(nameof(InvalidTransition.KuyrugaAl))]
    public void Calisiyor_UygunsuzGecis_StateBirakmadanReddeder(string gecis)
    {
        var isi = CalisiyorOlanIs();

        var hata = Assert.Throws<InvalidOperationException>(() => Uygula(isi, gecis));

        Assert.Contains(TenantProvisioningIsi.HataKoduGecisGecersiz, hata.Message, StringComparison.Ordinal);
        Assert.Equal(ProvisioningDurumu.Calisiyor, isi.Durum);
    }

    [Theory]
    [InlineData(nameof(InvalidTransition.Iptal))]
    [InlineData(nameof(InvalidTransition.Calistir))]
    [InlineData(nameof(InvalidTransition.Tamamla))]
    [InlineData(nameof(InvalidTransition.Hata))]
    public void Hatali_UygunsuzGecis_StateBirakmadanReddeder(string gecis)
    {
        var isi = CalisiyorOlanIs();
        isi.HataIleDusur("PRV_DB_BAGLANTI", Simdi.AddMinutes(2));

        var hata = Assert.Throws<InvalidOperationException>(() => Uygula(isi, gecis));

        Assert.Contains(TenantProvisioningIsi.HataKoduGecisGecersiz, hata.Message, StringComparison.Ordinal);
        Assert.Equal(ProvisioningDurumu.Hatali, isi.Durum);
    }

    [Theory]
    [InlineData(ProvisioningDurumu.Tamamlandi)]
    [InlineData(ProvisioningDurumu.Basarisiz)]
    [InlineData(ProvisioningDurumu.IptalEdildi)]
    public void TerminalDurumlar_TumGecisleriReddeder(ProvisioningDurumu terminal)
    {
        var isi = TerminalDurumdakiIs(terminal);

        foreach (var gecis in Enum.GetValues<InvalidTransition>())
        {
            var hata = Assert.Throws<InvalidOperationException>(() => Uygula(isi, gecis));
            Assert.Contains(TenantProvisioningIsi.HataKoduGecisGecersiz, hata.Message, StringComparison.Ordinal);
        }

        Assert.Equal(terminal, isi.Durum);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void HataIleDusur_BosHataKodu_Reddeder(string? hataKodu)
    {
        var isi = CalisiyorOlanIs();

        Assert.ThrowsAny<ArgumentException>(() => isi.HataIleDusur(hataKodu!, Simdi));
        Assert.Equal(ProvisioningDurumu.Calisiyor, isi.Durum);
    }

    [Fact]
    public void HataIleDusur_UzunHataKodu_GecisOncesiReddeder()
    {
        var isi = CalisiyorOlanIs();
        var uzunKod = new string('X', TenantProvisioningIsi.MaxHataKoduUzunlugu + 1);

        Assert.ThrowsAny<ArgumentException>(() => isi.HataIleDusur(uzunKod, Simdi));
        Assert.Equal(ProvisioningDurumu.Calisiyor, isi.Durum);
        Assert.Null(isi.SonHataKodu);
    }

    [Fact]
    public void BasarisizYap_UzunHataKodu_GecisOncesiReddeder()
    {
        var isi = CalisiyorOlanIs();
        var uzunKod = new string('X', TenantProvisioningIsi.MaxHataKoduUzunlugu + 1);

        Assert.ThrowsAny<ArgumentException>(() => isi.BasarisizYap(uzunKod, Simdi));
        Assert.Equal(ProvisioningDurumu.Calisiyor, isi.Durum);
        Assert.Null(isi.SonHataKodu);
    }

    private enum InvalidTransition
    {
        Calistir,
        Tamamla,
        Hata,
        KuyrugaAl,
        Basarisiz,
        Iptal,
    }

    private static TenantProvisioningIsi CalisiyorOlanIs()
    {
        var isi = TenantProvisioningIsi.KuyrugaAl(Guid.CreateVersion7(), Simdi);
        isi.CalistirmayaAl(Simdi.AddMinutes(1));
        return isi;
    }

    private static TenantProvisioningIsi TerminalDurumdakiIs(ProvisioningDurumu terminal)
    {
        var isi = TenantProvisioningIsi.KuyrugaAl(Guid.CreateVersion7(), Simdi);
        switch (terminal)
        {
            case ProvisioningDurumu.Tamamlandi:
                isi.CalistirmayaAl(Simdi.AddMinutes(1));
                isi.Tamamla(Simdi.AddMinutes(2));
                break;
            case ProvisioningDurumu.Basarisiz:
                isi.CalistirmayaAl(Simdi.AddMinutes(1));
                isi.BasarisizYap("PRV_DENEME_LIMITI", Simdi.AddMinutes(2));
                break;
            case ProvisioningDurumu.IptalEdildi:
                isi.IptalEt(Simdi.AddMinutes(1));
                break;
        }

        return isi;
    }

    private static void Uygula(TenantProvisioningIsi isi, string gecis)
    {
        switch (Enum.Parse<InvalidTransition>(gecis))
        {
            case InvalidTransition.Calistir:
                isi.CalistirmayaAl(Simdi);
                break;
            case InvalidTransition.Tamamla:
                isi.Tamamla(Simdi);
                break;
            case InvalidTransition.Hata:
                isi.HataIleDusur("PRV_TEST", Simdi);
                break;
            case InvalidTransition.KuyrugaAl:
                isi.TekrarKuyrugaAl(Simdi);
                break;
            case InvalidTransition.Basarisiz:
                isi.BasarisizYap("PRV_TEST", Simdi);
                break;
            case InvalidTransition.Iptal:
                isi.IptalEt(Simdi);
                break;
        }
    }

    private static void Uygula(TenantProvisioningIsi isi, InvalidTransition gecis) => Uygula(isi, gecis.ToString());
}
