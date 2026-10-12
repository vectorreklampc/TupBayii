using System.Text.Json;
using TupBayiProje.Moduller.Identity.Altyapi;

namespace TupBayiProje.Api;

// TBP-249 contracts/openapi.json: login, getCurrentSession, logout, revokeSession.
internal static class OturumUclari
{
    // Anonim giris govdesi: kullanici adi + azami parola icin genis pay; asan govde ayristirilmadan 400 olur.
    internal const int AzamiGirisGovdesiBayti = 4 * 1024;

    // OturumAcmaIstegi: additionalProperties false; zorunlu, null olmayan, tekrarsiz alanlar.
    private static readonly JsonSerializerOptions IstekSecenekleri = new(JsonSerializerDefaults.Web)
    {
        AllowDuplicateProperties = false,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow,
    };

    public static void MapOturumUclari(this IEndpointRouteBuilder uclar)
    {
        var grup = uclar.MapGroup("/api/v1/oturumlar");
        grup.MapPost(string.Empty, GirisAsync).AllowAnonymous().RequireRateLimiting(GirisHizSiniri.Politika);
        grup.MapGet("/mevcut", MevcutOturum).RequireAuthorization();
        grup.MapDelete("/mevcut", CikisAsync).RequireAuthorization();
        grup.MapDelete("/{oturumId}", IptalAsync).RequireAuthorization();
    }

    private static async Task<IResult> GirisAsync(HttpContext baglam, OturumServisi oturumServisi)
    {
        if (!baglam.Request.HasJsonContentType())
        {
            return HataYaniti.Dogrulama(baglam);
        }

        // Sunucu limiti (413) yerine sozlesmedeki 400; Content-Length yok/yalan olsa da en fazla sinir+1 bayt okunur.
        if (baglam.Request.ContentLength > AzamiGirisGovdesiBayti)
        {
            return HataYaniti.Dogrulama(baglam);
        }

        var tampon = new byte[AzamiGirisGovdesiBayti + 1];
        var okunan = await baglam.Request.Body.ReadAtLeastAsync(
            tampon, tampon.Length, throwOnEndOfStream: false, baglam.RequestAborted);
        if (okunan > AzamiGirisGovdesiBayti)
        {
            return HataYaniti.Dogrulama(baglam);
        }

        OturumAcmaIstegi? istek;
        try
        {
            istek = JsonSerializer.Deserialize<OturumAcmaIstegi>(tampon.AsSpan(0, okunan), IstekSecenekleri);
        }
        catch (JsonException)
        {
            return HataYaniti.Dogrulama(baglam);
        }

        if (istek is null || istek.KullaniciAdi.Length == 0 || istek.Parola.Length == 0)
        {
            return HataYaniti.Dogrulama(baglam);
        }

        var oturum = await oturumServisi.GirisYapAsync(istek.KullaniciAdi, istek.Parola, baglam.RequestAborted);
        if (oturum is null)
        {
            return HataYaniti.KimlikDogrulanamadi(baglam);
        }

        baglam.Response.Headers.CacheControl = "no-store";
        return Results.Json(
            new
            {
                oturumId = oturum.OturumId,
                accessToken = oturum.Belirtec,
                tokenType = OturumKimlikDogrulamaIsleyicisi.Sema,
                sonaErmeZamaniUtc = oturum.SonaErmeZamani,
            },
            statusCode: StatusCodes.Status201Created);
    }

    // Salt-okunur: bearer isleyicisi oturumu (iptal, sure, tenant kaydi) zaten dogruladi. Tenant kimligi ve
    // belirtec yanita konmaz; istemci kayitli oturumunu yalniz bu yanitla gecerli sayar.
    private static IResult MevcutOturum(HttpContext baglam)
    {
        var oturum = OturumKimlikDogrulamaIsleyicisi.Oturum(baglam);
        baglam.Response.Headers.CacheControl = "no-store";
        return Results.Json(new
        {
            oturumId = oturum.OturumId,
            kullaniciId = oturum.KullaniciId,
            sonaErmeZamaniUtc = oturum.SonaErmeZamani,
        });
    }

    // Kimlik dogrulandiktan sonra kendi oturumu her zaman bulunur; null yalniz es zamanli iptal yarisinda olur.
    private static async Task<IResult> CikisAsync(HttpContext baglam, OturumServisi oturumServisi)
    {
        var cagiran = OturumKimlikDogrulamaIsleyicisi.Oturum(baglam);
        var zaman = await oturumServisi.SonlandirAsync(cagiran, cagiran.OturumId, baglam.RequestAborted);
        return zaman is null ? HataYaniti.KimlikDogrulanamadi(baglam) : SonlandirmaSonucu(cagiran.OturumId, zaman.Value);
    }

    private static async Task<IResult> IptalAsync(HttpContext baglam, string oturumId, OturumServisi oturumServisi)
    {
        if (!Guid.TryParse(oturumId, out var kimlik) || kimlik == Guid.Empty)
        {
            return HataYaniti.Dogrulama(baglam);
        }

        var zaman = await oturumServisi.SonlandirAsync(
            OturumKimlikDogrulamaIsleyicisi.Oturum(baglam), kimlik, baglam.RequestAborted);
        return zaman is null ? HataYaniti.Bulunamadi(baglam) : SonlandirmaSonucu(kimlik, zaman.Value);
    }

    private static IResult SonlandirmaSonucu(Guid oturumId, DateTimeOffset zaman) =>
        Results.Json(new { oturumId, sonlandirmaZamaniUtc = zaman });

    private sealed record OturumAcmaIstegi(string KullaniciAdi, string Parola);
}
