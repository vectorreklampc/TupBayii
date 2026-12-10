using TupBayiProje.Moduller.Audit.Altyapi;
using TupBayiProje.Api;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using TupBayiProje.Moduller.Tenancy.Domain;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;
using TupBayiProje.Moduller.Tenancy.Uygulama;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography;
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

    [Fact]
    public async Task EksikAppRoleKimligiKaliciRetDenetimineGider()
    {
        var baglam = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        using var butce = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        using var anahtar = RSA.Create(2048);
        var istek = new CertificateRequest("CN=openbao", anahtar, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var ca = istek.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddMinutes(5));
        using var saglayici = new OpenBaoTenantVeritabaniSecretSaglayicisi(
            new Uri("https://openbao:8200/"), ca,
            Path.Combine(Path.GetTempPath(), $"tbp60-yok-{Guid.NewGuid():N}", "role-id"),
            Path.Combine(Path.GetTempPath(), $"tbp60-yok-{Guid.NewGuid():N}", "wrapped"));
        DenetimKarari? karar = null;
        var kapi = new TenantSecretAuditKapisi(
            _ => Task.FromResult(Metadata(baglam)),
            (metadata, iptal) => saglayici.OkuAsync(metadata, iptal),
            (gelen, _) =>
            {
                karar = gelen;
                return Task.FromResult(DenetimYazmaSonucu.Kalici);
            });

        var sonuc = await kapi.OkuVeYetkilendirAsync(baglam, butce.Token);

        Assert.Equal(TenantSecretAuditSonucSinifi.Reddedildi, sonuc.Sinif);
        Assert.Null(sonuc.Parola);
        Assert.Equal("REDDEDILDI", karar?.Sonuc);
        Assert.Equal("SECRET_SAGLAYICI_ERISILEMIYOR", karar?.GerekceKodu);
    }

    [Theory]
    [InlineData("https://yanlis:8200/")]
    [InlineData("https://openbao:8200/")]
    public async Task GecersizOpenBaoAdresiVeyaCaWrappedTeslimiTuketmedenRetDenetimineGider(string adres)
    {
        var klasor = Path.Combine(Path.GetTempPath(), $"tbp60-adres-{Guid.NewGuid():N}");
        Directory.CreateDirectory(klasor);
        try
        {
            var roleYolu = Path.Combine(klasor, "role-id");
            var wrappedYolu = Path.Combine(klasor, "wrapped");
            await File.WriteAllTextAsync(roleYolu, "sentetik-role");
            await File.WriteAllTextAsync(wrappedYolu, "sentetik-wrapped");
            using var anahtar = RSA.Create(2048);
            var istek = new CertificateRequest("CN=openbao", anahtar, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            using var ca = istek.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddMinutes(5));
            using var saglayici = new OpenBaoTenantVeritabaniSecretSaglayicisi(
                new Uri(adres), ca, roleYolu, wrappedYolu);
            var baglam = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
            using var butce = new CancellationTokenSource(TimeSpan.FromMinutes(1));
            DenetimKarari? karar = null;
            var kapi = new TenantSecretAuditKapisi(
                _ => Task.FromResult(Metadata(baglam)),
                (metadata, iptal) => saglayici.OkuAsync(metadata, iptal),
                (gelen, _) =>
                {
                    karar = gelen;
                    return Task.FromResult(DenetimYazmaSonucu.Kalici);
                });

            var sonuc = await kapi.OkuVeYetkilendirAsync(baglam, butce.Token);

            Assert.Equal(TenantSecretAuditSonucSinifi.Reddedildi, sonuc.Sinif);
            Assert.Equal("SECRET_SAGLAYICI_ERISILEMIYOR", karar?.GerekceKodu);
            Assert.True(File.Exists(wrappedYolu));
            Assert.Null(sonuc.Parola);
        }
        finally
        {
            Directory.Delete(klasor, recursive: true);
        }
    }

    private static TenantVeritabaniMetadatasi Metadata(DogrulanmisTenantBaglami baglam) =>
        new(baglam.TenantId, "db", 5432, "db_a", "role_a", $"tenants/{baglam.TenantId:D}/db");
}
