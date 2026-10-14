using TupBayiProje.Moduller.Audit.Altyapi;
using TupBayiProje.Api;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using TupBayiProje.Moduller.Tenancy.Domain;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;
using TupBayiProje.Moduller.Tenancy.Uygulama;
using Xunit;

namespace TupBayiProje.EntegrasyonTests;

public sealed class TenantSecretAuditKapisiTests
{
    [Fact]
    public async Task IptalEdilebilirDisButceYoksaProviderVeAuditCagrilmaz()
    {
        var baglam = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var cagriSayisi = 0;
        var kapı = new TenantSecretAuditKapisi(
            _ =>
            {
                cagriSayisi++;
                return Task.FromResult(Metadata(baglam));
            },
            (_, _) =>
            {
                cagriSayisi++;
                return Task.FromResult(new TenantVeritabaniParolasi("parola"));
            },
            (_, _) =>
            {
                cagriSayisi++;
                return Task.FromResult(DenetimYazmaSonucu.Kalici);
            });

        var sonuc = await kapı.OkuVeYetkilendirAsync(baglam, CancellationToken.None);

        Assert.Equal(TenantSecretAuditSonucSinifi.Belirsiz, sonuc.Sinif);
        Assert.Null(sonuc.Parola);
        Assert.Equal(0, cagriSayisi);
    }

    [Fact]
    public async Task AuditBelirsizseParolaSalinmaz()
    {
        var baglam = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var metadata = Metadata(baglam);
        using var butce = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var kapı = new TenantSecretAuditKapisi(
            _ => Task.FromResult(metadata),
            (_, _) => Task.FromResult(new TenantVeritabaniParolasi("parola")),
            (_, _) => Task.FromResult(DenetimYazmaSonucu.BelirsizGuvenliHata));

        var sonuc = await kapı.OkuVeYetkilendirAsync(baglam, butce.Token);

        Assert.Equal(TenantSecretAuditSonucSinifi.Belirsiz, sonuc.Sinif);
        Assert.Null(sonuc.Parola);
    }

    [Fact]
    public async Task AuditTekrarKarariParolayiSalabilir()
    {
        var baglam = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var metadata = Metadata(baglam);
        using var butce = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var kapı = new TenantSecretAuditKapisi(
            _ => Task.FromResult(metadata),
            (_, _) => Task.FromResult(new TenantVeritabaniParolasi("parola")),
            (_, _) => Task.FromResult(DenetimYazmaSonucu.Tekrar));

        var sonuc = await kapı.OkuVeYetkilendirAsync(baglam, butce.Token);

        Assert.Equal(TenantSecretAuditSonucSinifi.Salindi, sonuc.Sinif);
        Assert.NotNull(sonuc.Parola);
    }

    [Theory]
    [InlineData(DenetimYazmaSonucu.Kalici)]
    [InlineData(DenetimYazmaSonucu.Tekrar)]
    public async Task AuditKarariDonmedenDisButceDolarsaParolaSalinmaz(DenetimYazmaSonucu auditSonucu)
    {
        var baglam = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var metadata = Metadata(baglam);
        using var butce = new CancellationTokenSource();
        var kapı = new TenantSecretAuditKapisi(
            _ => Task.FromResult(metadata),
            (_, _) => Task.FromResult(new TenantVeritabaniParolasi("parola")),
            (_, _) =>
            {
                butce.Cancel();
                return Task.FromResult(auditSonucu);
            });

        var sonuc = await kapı.OkuVeYetkilendirAsync(baglam, butce.Token);

        Assert.Equal(TenantSecretAuditSonucSinifi.Belirsiz, sonuc.Sinif);
        Assert.Null(sonuc.Parola);
    }

    [Fact]
    public async Task SecretReddedilirseAuditReddetmeKarariYazilirVeParolaSalinmaz()
    {
        var baglam = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var metadata = Metadata(baglam);
        using var butce = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        DenetimKarari? karar = null;
        var kapı = new TenantSecretAuditKapisi(
            _ => Task.FromResult(metadata),
            (_, _) => throw new OpenBaoOkumaHatasi(OpenBaoOkumaHataSinifi.SecretBulunamadi),
            (gelen, _) =>
            {
                karar = gelen;
                return Task.FromResult(DenetimYazmaSonucu.Kalici);
            });

        var sonuc = await kapı.OkuVeYetkilendirAsync(baglam, butce.Token);

        Assert.Equal(TenantSecretAuditSonucSinifi.Reddedildi, sonuc.Sinif);
        Assert.Null(sonuc.Parola);
        Assert.Equal("REDDEDILDI", karar?.Sonuc);
        Assert.Equal("SECRET_BULUNAMADI", karar?.GerekceKodu);
    }

    private static TenantVeritabaniMetadatasi Metadata(DogrulanmisTenantBaglami baglam) =>
        new(baglam.TenantId, "db", 5432, "db_a", "role_a", $"tenants/{baglam.TenantId:D}/db");
}
