using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using TupBayiProje.Moduller.Identity.Altyapi;
using TupBayiProje.Moduller.Identity.Sozlesmeler;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Api;

// contracts/openapi.json bearerAuth: opak belirtec ozetiyle Identity oturumu bulunur; tenant istemciden alinmaz.
// Gecersiz, iptal edilmis, suresi dolmus veya tenant kaydi olmayan oturum ayni genel 401 ile reddedilir.
internal sealed class OturumKimlikDogrulamaIsleyicisi(
    IOptionsMonitor<AuthenticationSchemeOptions> secenekler,
    ILoggerFactory logFabrikasi,
    UrlEncoder kodlayici,
    OturumServisi oturumServisi,
    OturumTenantBaglamiCozucusu tenantBaglamiCozucusu,
    OperatorOturumServisi operatorOturumServisi)
    : AuthenticationHandler<AuthenticationSchemeOptions>(secenekler, logFabrikasi, kodlayici)
{
    public const string Sema = "Bearer";

    // Token tipi claim'i TenantOturumu/OperatorOturumu politikalariyla 403 ureten sunucu tarafindan yazilir.
    public const string OturumTipiClaim = "oturum_tipi";
    public const string TenantOturumuPolitikasi = "TenantOturumu";
    public const string OperatorOturumuPolitikasi = "OperatorOturumu";

    public static DogrulanmisOturum Oturum(HttpContext baglam) =>
        baglam.Features.Get<DogrulanmisOturum>()
        ?? throw new InvalidOperationException("Dogrulanmis oturum yok; uc RequireAuthorization ile korunmali.");

    // Kimlik dogrulanmis istegin tek tenant authority kaynagi; cozulemeyen tenant hic set edilmez.
    public static DogrulanmisTenantBaglami TenantBaglami(HttpContext baglam) =>
        baglam.Features.Get<DogrulanmisTenantBaglami>()
        ?? throw new InvalidOperationException("Dogrulanmis tenant baglami yok; uc TenantOturumu politikalariyla korunmali.");

    // Control-plane uclarin tek operator authority kaynagi; operator token'i tenant feature'i uretmez.
    public static DogrulanmisOperator Operator(HttpContext baglam) =>
        baglam.Features.Get<DogrulanmisOperator>()
        ?? throw new InvalidOperationException("Dogrulanmis operator yok; uc OperatorOturumu politikalariyla korunmali.");

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!AuthenticationHeaderValue.TryParse(Request.Headers.Authorization, out var baslik)
            || !Sema.Equals(baslik.Scheme, StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrEmpty(baslik.Parameter))
        {
            return AuthenticateResult.NoResult();
        }

        var oturum = await oturumServisi.DogrulaAsync(baslik.Parameter, Context.RequestAborted);
        if (oturum is not null)
        {
            var tenantBaglami = await tenantBaglamiCozucusu.CozAsync(oturum, Context.RequestAborted);
            if (tenantBaglami is null)
            {
                return AuthenticateResult.Fail("Oturum dogrulanamadi.");
            }

            Context.Features.Set(oturum);
            Context.Features.Set(tenantBaglami);
            var kimlik = new ClaimsIdentity(
                [
                    new Claim(ClaimTypes.NameIdentifier, oturum.KullaniciId.ToString()),
                    new Claim(OturumTipiClaim, "tenant"),
                ],
                Sema);
            return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(kimlik), Sema));
        }

        // Tenant oturumu degilse control-plane operator oturumu olabilir; ikisi de degilse genel 401.
        var operatoru = await operatorOturumServisi.DogrulaAsync(baslik.Parameter, Context.RequestAborted);
        if (operatoru is null)
        {
            return AuthenticateResult.Fail("Oturum dogrulanamadi.");
        }

        Context.Features.Set(operatoru);
        var operatorKimligi = new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, operatoru.OperatorId.ToString()),
                new Claim(OturumTipiClaim, "operator"),
            ],
            Sema);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(operatorKimligi), Sema));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.Headers.WWWAuthenticate = Sema;
        return HataYaniti.KimlikDogrulanamadi(Context).ExecuteAsync(Context);
    }
}
