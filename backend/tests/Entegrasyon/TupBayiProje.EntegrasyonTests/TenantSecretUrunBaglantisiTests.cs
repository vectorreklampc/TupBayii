using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using TupBayiProje.Api;
using Xunit;

namespace TupBayiProje.EntegrasyonTests;

public sealed class TenantSecretUrunBaglantisiTests
{
    [Fact]
    public void EksikPilotKonfigurasyonu_OturumHostunuBozmazAmaIcOkumaServisiniReddeder()
    {
        using var api = new PilotApiFabrikasi();
        using var istemci = api.CreateClient();
        using var kapsam = api.Services.CreateScope();

        Assert.Throws<InvalidOperationException>(() => kapsam.ServiceProvider.GetRequiredService<TenantSecretOkumaYolu>());
        Assert.DoesNotContain(api.Services.GetServices<EndpointDataSource>()
            .SelectMany(kaynak => kaynak.Endpoints).OfType<RouteEndpoint>(),
            uclar => uclar.RoutePattern.RawText?.Contains("secret", StringComparison.OrdinalIgnoreCase) == true);
    }

    [Fact]
    public void BootstrapKimligiTenancyVeyaAuditYerineKullanilamaz()
    {
        const string hassas = "sentinel-parola";
        using var tenancyYanlis = new PilotApiFabrikasi(
            $"Host=localhost;Database=synthetic;Username=bootstrap;Password={hassas}",
            "Host=localhost;Database=synthetic;Username=audit_runtime;Password=sentetik");
        using var auditYanlis = new PilotApiFabrikasi(
            "Host=localhost;Database=synthetic;Username=tenancy_runtime;Password=sentetik",
            $"Host=localhost;Database=synthetic;Username=bootstrap;Password={hassas}");

        foreach (var api in new[] { tenancyYanlis, auditYanlis })
        {
            using var istemci = api.CreateClient();
            using var kapsam = api.Services.CreateScope();
            var hata = Assert.ThrowsAny<ArgumentException>(() => kapsam.ServiceProvider.GetRequiredService<TenantSecretOkumaYolu>());
            Assert.DoesNotContain(hassas, hata.ToString(), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void GecerliCaPem_IcOkumaGrafiniCozebilir()
    {
        var klasor = Path.Combine(Path.GetTempPath(), $"tbp60-api-{Guid.NewGuid():N}");
        Directory.CreateDirectory(klasor);
        var caYolu = Path.Combine(klasor, "ca.pem");
        try
        {
            using var anahtar = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var istek = new CertificateRequest("CN=tbp60-test-ca", anahtar, HashAlgorithmName.SHA256);
            istek.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, true, 0, true));
            using var sertifika = istek.CreateSelfSigned(
                DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddHours(1));
            File.WriteAllText(caYolu, sertifika.ExportCertificatePem());

            using var api = new PilotApiFabrikasi(
                "Host=localhost;Database=synthetic;Username=tenancy_runtime;Password=sentetik",
                "Host=localhost;Database=synthetic;Username=audit_runtime;Password=sentetik",
                caYolu,
                Path.Combine(klasor, "role-id"),
                Path.Combine(klasor, "wrapped-id"));
            using var kapsam = api.Services.CreateScope();

            var yol = kapsam.ServiceProvider.GetRequiredService<TenantSecretOkumaYolu>();
            Assert.NotNull(yol);
        }
        finally
        {
            Directory.Delete(klasor, recursive: true);
        }
    }

    private sealed class PilotApiFabrikasi(
        string? tenancyDizesi = null,
        string? auditDizesi = null,
        string? caYolu = null,
        string? roleIdYolu = null,
        string? wrappedIdYolu = null)
        : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("ConnectionStrings:Master", "Host=localhost;Database=synthetic;Username=oturum;Password=sentetik");
            if (tenancyDizesi is not null) builder.UseSetting("ConnectionStrings:TenancyRuntime", tenancyDizesi);
            if (auditDizesi is not null) builder.UseSetting("ConnectionStrings:AuditRuntime", auditDizesi);
            builder.UseSetting("TenantSecret:AllowedTarget", "pg-tenant-01.test.invalid:5432");
            if (caYolu is not null) builder.UseSetting("TenantSecret:CaPath", caYolu);
            if (roleIdYolu is not null) builder.UseSetting("TenantSecret:RoleIdPath", roleIdYolu);
            if (wrappedIdYolu is not null) builder.UseSetting("TenantSecret:WrappedIdPath", wrappedIdYolu);
        }
    }
}
