using System.Security.Cryptography.X509Certificates;
using TupBayiProje.Moduller.Audit.Altyapi;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Api;

// TBP-60 ic cagiran siniri. Dis endpoint yoktur; TBP-62 fiziksel tenant DB baglantisini ayrica kurar.
internal sealed class TenantSecretOkumaYolu(
    TenantVeritabaniMetadataSaglayicisi metadata,
    DenetimYazici audit,
    ITenantVeritabaniSecretSaglayicisi secret)
{
    internal Task<TenantSecretAuditSonucu> OkuAsync(
        DogrulanmisTenantBaglami tenantBaglami, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(tenantBaglami);
        // Her mantiksal okuma kendi baglamini ve karar kimligini tasir; scoped facade yalniz bu karari yonlendirir.
        var kapi = new TenantSecretAuditKapisi(
            iptal => metadata.OkuAsync(tenantBaglami, iptal),
            secret.OkuAsync,
            audit.YazAsync);
        return kapi.OkuVeYetkilendirAsync(tenantBaglami, cancellationToken);
    }
}

// TBP-62: TenantBaglantiCozucusu icin parola sinirinin denetimli karsiligi. Audit karari
// kalici olmadan veya kapinin yetkilendirme reddi durumunda parola salinmaz; cozucu
// fail-closed kalir. Kararsiz (Belirsiz) sonuc da erisilebilir parola degildir.
internal sealed class DenetimliTenantVeritabaniParolaOkuyucu(TenantSecretOkumaYolu yol) : ITenantVeritabaniParolaOkuyucu
{
    public async Task<TenantVeritabaniParolasi> OkuAsync(
        DogrulanmisTenantBaglami tenantBaglami, CancellationToken cancellationToken = default)
    {
        var sonuc = await yol.OkuAsync(tenantBaglami, cancellationToken).ConfigureAwait(false);
        if (sonuc.Sinif != TenantSecretAuditSonucSinifi.Salindi || sonuc.Parola is null)
            throw new InvalidOperationException("TENANT_BAGLANTI_REDDEDILDI");

        return sonuc.Parola;
    }
}

internal static class TenantSecretOkumaYoluKaydi
{
    internal static IServiceCollection AddTenantSecretOkumaYolu(
        this IServiceCollection servisler, IConfiguration yapilandirma)
    {
        servisler.AddSingleton(_ => new TenantVeritabaniMetadataSaglayicisi(
            GerekliAyar(yapilandirma.GetConnectionString("TenancyRuntime"), "TenancyRuntime"),
            [GerekliAyar(yapilandirma["TenantSecret:AllowedTarget"], "AllowedTarget")]));
        servisler.AddSingleton(_ => new DenetimYazici(
            GerekliAyar(yapilandirma.GetConnectionString("AuditRuntime"), "AuditRuntime")));
        servisler.AddSingleton<ITenantVeritabaniSecretSaglayicisi>(saglayici =>
        {
            using var ca = SertifikaYukle(GerekliAyar(yapilandirma["TenantSecret:CaPath"], "CaPath"));
            return OpenBaoTenantVeritabaniSecretSaglayicisiFabrikasi.Olustur(
                new Uri("https://openbao:8200/"),
                ca,
                GerekliAyar(yapilandirma["TenantSecret:RoleIdPath"], "RoleIdPath"),
                GerekliAyar(yapilandirma["TenantSecret:WrappedIdPath"], "WrappedIdPath"));
        });
        servisler.AddSingleton(_ => new TenantVeritabaniDataSourceOnbellegi(
            new TenantVeritabaniDataSourceOnbellegiSecenekleri(
                yapilandirma.GetValue("TenantDataSourceCache:Capacity", 100),
                yapilandirma.GetValue("TenantDataSourceCache:MaxLifetime", TimeSpan.FromHours(1)),
                yapilandirma.GetValue("TenantDataSourceCache:IdleLifetime", TimeSpan.FromMinutes(10)),
                yapilandirma.GetValue("TenantDataSourceCache:SweepInterval", TimeSpan.FromMinutes(1)),
                yapilandirma.GetValue("TenantDataSourceCache:ConnectionValidationTimeout", TimeSpan.FromSeconds(5)))));
        servisler.AddScoped<ITenantVeritabaniParolaOkuyucu, DenetimliTenantVeritabaniParolaOkuyucu>();
        servisler.AddScoped(saglayici => new TenantBaglantiCozucusu(
            saglayici.GetRequiredService<TenantVeritabaniMetadataSaglayicisi>(),
            saglayici.GetRequiredService<ITenantVeritabaniParolaOkuyucu>(),
            saglayici.GetRequiredService<TenantVeritabaniDataSourceOnbellegi>(),
            yapilandirma.GetValue("TenantDataSourceCache:MaxPoolSize", 10)));
        servisler.AddScoped<TenantSecretOkumaYolu>();
        servisler.AddScoped<TenantVeritabaniBootstrapper>();
        servisler.AddScoped<TenantProvisioningServisi>();
        servisler.AddScoped<TenantProvisioningIsleyici>();
        servisler.AddScoped<TenantMigrationIsleyici>();
        servisler.AddScoped<TenantMigrationSurumTarayici>();
        servisler.AddScoped(saglayici => new TenantMigrationToplayici(
            saglayici.GetRequiredService<MasterVeritabaniBaglami>(),
            saglayici.GetRequiredService<TenantMigrationIsleyici>(),
            TimeProvider.System,
            new TenantMigrationToplayiciSecenekleri(
                yapilandirma.GetValue("TenantMigrationQueue:BatchSize", 5),
                yapilandirma.GetValue("TenantMigrationQueue:InterJobDelay", TimeSpan.FromMilliseconds(250)),
                yapilandirma.GetValue("TenantMigrationQueue:MaxAttempts", 3),
                yapilandirma.GetValue("TenantMigrationQueue:LeaseTimeout", TimeSpan.FromMinutes(5)))));
        return servisler;
    }

    private static string GerekliAyar(string? deger, string ad) =>
        !string.IsNullOrWhiteSpace(deger) ? deger : throw new InvalidOperationException($"Tenant secret {ad} ayari eksik.");

    private static X509Certificate2 SertifikaYukle(string yol)
    {
        try
        {
            var sertifika = X509CertificateLoader.LoadCertificateFromFile(yol);
            if (!sertifika.Extensions.OfType<X509BasicConstraintsExtension>().Any(kisit => kisit.CertificateAuthority))
            {
                sertifika.Dispose();
                throw new InvalidOperationException("OpenBao CA sertifikasi kullanilamaz.");
            }

            return sertifika;
        }
        catch (Exception hata) when (hata is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException)
        { throw new InvalidOperationException("OpenBao CA sertifikasi kullanilamaz."); }
    }
}
