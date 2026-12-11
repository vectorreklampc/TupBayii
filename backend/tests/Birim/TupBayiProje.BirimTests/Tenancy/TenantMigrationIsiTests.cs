using TupBayiProje.Moduller.Tenancy.Domain;
using Xunit;

namespace TupBayiProje.BirimTests.Tenancy;

// TBP-67 / SOT-PRV-001: migration isi provisioning ile ayni durum makinesini kullanir;
// hedef surum kanonik EF kimlik biciminde zorlanir, gecersiz gecisler state birakmadan
// MIG_IS_GECIS_GECERSIZ ile reddedilir.
public sealed class TenantMigrationIsiTests
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 11, 10, 0, 0, TimeSpan.Zero);
    private const string Hedef = "20261211000000_Taban";

    [Fact]
    public void KuyrugaAl_GecerliGirdi_KuyruktaIsUretir()
    {
        var tenantId = Guid.CreateVersion7();

        var isi = TenantMigrationIsi.KuyrugaAl(tenantId, Hedef, Simdi);

        Assert.Equal(tenantId, isi.TenantId);
        Assert.Equal(Hedef, isi.HedefSurumId);
        Assert.Equal(ProvisioningDurumu.Kuyrukta, isi.Durum);
        Assert.Equal(0, isi.DenemeSayisi);
        Assert.Null(isi.SonHataKodu);
        Assert.Equal(7, isi.Id.Version);
        Assert.Equal(Simdi, isi.OlusturmaZamani);
        Assert.Equal(Simdi, isi.GuncellemeZamani);
    }

    [Fact]
    public void KuyrugaAl_BosTenant_Reddeder()
    {
        Assert.Throws<ArgumentException>(() =>
            TenantMigrationIsi.KuyrugaAl(Guid.Empty, Hedef, Simdi));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Taban")]
    [InlineData("2026121100000X_Ad")]
    [InlineData("20261211000000_")]
    public void KuyrugaAl_GecersizHedefSurum_Reddeder(string? hedefSurumId)
    {
        Assert.ThrowsAny<ArgumentException>(() =>
            TenantMigrationIsi.KuyrugaAl(Guid.CreateVersion7(), hedefSurumId!, Simdi));
    }

    [Fact]
    public void TamAkis_KuyruktanTamamlanmaya_GecerliGecisler()
    {
        var isi = TenantMigrationIsi.KuyrugaAl(Guid.CreateVersion7(), Hedef, Simdi);

        isi.CalistirmayaAl(Simdi.AddMinutes(1));
        isi.Tamamla(Simdi.AddMinutes(2));

        Assert.Equal(ProvisioningDurumu.Tamamlandi, isi.Durum);
        Assert.Equal(Simdi.AddMinutes(2), isi.GuncellemeZamani);
    }

    [Fact]
    public void HataIleDusur_DenemeyiArtirirVeKoduKaydeder()
    {
        var isi = CalisiyorOlanIs();

        isi.HataIleDusur("MIG_UYGULAMA_HATASI", Simdi.AddMinutes(2));

        Assert.Equal(ProvisioningDurumu.Hatali, isi.Durum);
        Assert.Equal(1, isi.DenemeSayisi);
        Assert.Equal("MIG_UYGULAMA_HATASI", isi.SonHataKodu);
    }

    [Fact]
    public void TekrarKuyrugaAl_HataliIsi_KuyrugaDondurur()
    {
        var isi = CalisiyorOlanIs();
        isi.HataIleDusur("MIG_UYGULAMA_HATASI", Simdi.AddMinutes(2));

        isi.TekrarKuyrugaAl(Simdi.AddMinutes(3));

        Assert.Equal(ProvisioningDurumu.Kuyrukta, isi.Durum);
        Assert.Equal(1, isi.DenemeSayisi);
        Assert.Null(isi.SonHataKodu);
    }

    [Fact]
    public void BasarisizYap_CalisiyorVeHataliden_TerminalDurumaGoturur()
    {
        var isi = CalisiyorOlanIs();
        isi.HataIleDusur("MIG_UYGULAMA_HATASI", Simdi.AddMinutes(2));

        isi.BasarisizYap("MIG_SURUM_GERI", Simdi.AddMinutes(3));

        Assert.Equal(ProvisioningDurumu.Basarisiz, isi.Durum);
        Assert.Equal("MIG_SURUM_GERI", isi.SonHataKodu);
    }

    [Fact]
    public void IptalEt_KuyruktakiIsi_TerminalDurumaGoturur()
    {
        var isi = TenantMigrationIsi.KuyrugaAl(Guid.CreateVersion7(), Hedef, Simdi);

        isi.IptalEt(Simdi.AddMinutes(1));

        Assert.Equal(ProvisioningDurumu.IptalEdildi, isi.Durum);
    }

    [Theory]
    [InlineData(nameof(GecersizGecis.Tamamla))]
    [InlineData(nameof(GecersizGecis.Hata))]
    [InlineData(nameof(GecersizGecis.KuyrugaAl))]
    [InlineData(nameof(GecersizGecis.Basarisiz))]
    public void Kuyrukta_UygunsuzGecis_StateBirakmadanReddeder(string gecis)
    {
        var isi = TenantMigrationIsi.KuyrugaAl(Guid.CreateVersion7(), Hedef, Simdi);

        var hata = Assert.Throws<InvalidOperationException>(() => Uygula(isi, gecis));

        Assert.Contains(TenantMigrationIsi.HataKoduGecisGecersiz, hata.Message, StringComparison.Ordinal);
        Assert.Equal(ProvisioningDurumu.Kuyrukta, isi.Durum);
        Assert.Equal(0, isi.DenemeSayisi);
    }

    [Theory]
    [InlineData(nameof(GecersizGecis.Iptal))]
    [InlineData(nameof(GecersizGecis.KuyrugaAl))]
    public void Calisiyor_UygunsuzGecis_StateBirakmadanReddeder(string gecis)
    {
        var isi = CalisiyorOlanIs();

        var hata = Assert.Throws<InvalidOperationException>(() => Uygula(isi, gecis));

        Assert.Contains(TenantMigrationIsi.HataKoduGecisGecersiz, hata.Message, StringComparison.Ordinal);
        Assert.Equal(ProvisioningDurumu.Calisiyor, isi.Durum);
    }

    [Theory]
    [InlineData(nameof(GecersizGecis.Iptal))]
    [InlineData(nameof(GecersizGecis.Calistir))]
    [InlineData(nameof(GecersizGecis.Tamamla))]
    [InlineData(nameof(GecersizGecis.Hata))]
    public void Hatali_UygunsuzGecis_StateBirakmadanReddeder(string gecis)
    {
        var isi = CalisiyorOlanIs();
        isi.HataIleDusur("MIG_UYGULAMA_HATASI", Simdi.AddMinutes(2));

        var hata = Assert.Throws<InvalidOperationException>(() => Uygula(isi, gecis));

        Assert.Contains(TenantMigrationIsi.HataKoduGecisGecersiz, hata.Message, StringComparison.Ordinal);
        Assert.Equal(ProvisioningDurumu.Hatali, isi.Durum);
    }

    [Theory]
    [InlineData(ProvisioningDurumu.Tamamlandi)]
    [InlineData(ProvisioningDurumu.Basarisiz)]
    [InlineData(ProvisioningDurumu.IptalEdildi)]
    public void TerminalDurumlar_TumGecisleriReddeder(ProvisioningDurumu terminal)
    {
        var isi = TerminalDurumdakiIs(terminal);

        foreach (var gecis in Enum.GetNames<GecersizGecis>())
        {
            var hata = Assert.Throws<InvalidOperationException>(() => Uygula(isi, gecis));
            Assert.Contains(TenantMigrationIsi.HataKoduGecisGecersiz, hata.Message, StringComparison.Ordinal);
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
        var uzunKod = new string('X', TenantMigrationIsi.MaxHataKoduUzunlugu + 1);

        Assert.ThrowsAny<ArgumentException>(() => isi.HataIleDusur(uzunKod, Simdi));
        Assert.Equal(ProvisioningDurumu.Calisiyor, isi.Durum);
        Assert.Null(isi.SonHataKodu);
    }

    [Fact]
    public void BasarisizYap_UzunHataKodu_GecisOncesiReddeder()
    {
        var isi = CalisiyorOlanIs();
        var uzunKod = new string('X', TenantMigrationIsi.MaxHataKoduUzunlugu + 1);

        Assert.ThrowsAny<ArgumentException>(() => isi.BasarisizYap(uzunKod, Simdi));
        Assert.Equal(ProvisioningDurumu.Calisiyor, isi.Durum);
        Assert.Null(isi.SonHataKodu);
    }

    private enum GecersizGecis
    {
        Calistir,
        Tamamla,
        Hata,
        KuyrugaAl,
        Basarisiz,
        Iptal,
    }

    private static TenantMigrationIsi CalisiyorOlanIs()
    {
        var isi = TenantMigrationIsi.KuyrugaAl(Guid.CreateVersion7(), Hedef, Simdi);
        isi.CalistirmayaAl(Simdi.AddMinutes(1));
        return isi;
    }

    private static TenantMigrationIsi TerminalDurumdakiIs(ProvisioningDurumu terminal)
    {
        var isi = TenantMigrationIsi.KuyrugaAl(Guid.CreateVersion7(), Hedef, Simdi);
        switch (terminal)
        {
            case ProvisioningDurumu.Tamamlandi:
                isi.CalistirmayaAl(Simdi.AddMinutes(1));
                isi.Tamamla(Simdi.AddMinutes(2));
                break;
            case ProvisioningDurumu.Basarisiz:
                isi.CalistirmayaAl(Simdi.AddMinutes(1));
                isi.BasarisizYap("MIG_SURUM_GERI", Simdi.AddMinutes(2));
                break;
            case ProvisioningDurumu.IptalEdildi:
                isi.IptalEt(Simdi.AddMinutes(1));
                break;
        }

        return isi;
    }

    private static void Uygula(TenantMigrationIsi isi, string gecisAdi)
    {
        var simdi = Simdi.AddMinutes(5);
        switch (Enum.Parse<GecersizGecis>(gecisAdi))
        {
            case GecersizGecis.Calistir:
                isi.CalistirmayaAl(simdi);
                break;
            case GecersizGecis.Tamamla:
                isi.Tamamla(simdi);
                break;
            case GecersizGecis.Hata:
                isi.HataIleDusur("MIG_UYGULAMA_HATASI", simdi);
                break;
            case GecersizGecis.KuyrugaAl:
                isi.TekrarKuyrugaAl(simdi);
                break;
            case GecersizGecis.Basarisiz:
                isi.BasarisizYap("MIG_SURUM_GERI", simdi);
                break;
            case GecersizGecis.Iptal:
                isi.IptalEt(simdi);
                break;
        }
    }
}
