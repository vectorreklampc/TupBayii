using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using TupBayiProje.Moduller.Identity.Altyapi;

namespace TupBayiProje.Api;

// contracts/openapi.json bearerAuth: opak belirtec ozetiyle Identity oturumu bulunur; tenant istemciden alinmaz.
// Gecersiz, iptal edilmis, suresi dolmus veya tenant kaydi olmayan oturum ayni genel 401 ile reddedilir.
internal sealed class OturumKimlikDogrulamaIsleyicisi(
    IOptionsMonitor<AuthenticationSchemeOptions> secenekler,
    ILoggerFactory logFabrikasi,
    UrlEncoder kodlayici,
    OturumServisi oturumServisi)
    : AuthenticationHandler<AuthenticationSchemeOptions>(secenekler, logFabrikasi, kodlayici)
{
    public const string Sema = "Bearer";

    public static DogrulanmisOturum Oturum(HttpContext baglam) =>
        baglam.Features.Get<DogrulanmisOturum>()
        ?? throw new InvalidOperationException("Dogrulanmis oturum yok; uc RequireAuthorization ile korunmali.");

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!AuthenticationHeaderValue.TryParse(Request.Headers.Authorization, out var baslik)
            || !Sema.Equals(baslik.Scheme, StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrEmpty(baslik.Parameter))
        {
            return AuthenticateResult.NoResult();
        }

        var oturum = await oturumServisi.DogrulaAsync(baslik.Parameter, Context.RequestAborted);
        if (oturum is null)
        {
            return AuthenticateResult.Fail("Oturum dogrulanamadi.");
        }

        Context.Features.Set(oturum);
        var kimlik = new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, oturum.KullaniciId.ToString())],
            Sema);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(kimlik), Sema));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.Headers.WWWAuthenticate = Sema;
        return HataYaniti.KimlikDogrulanamadi(Context).ExecuteAsync(Context);
    }
}
