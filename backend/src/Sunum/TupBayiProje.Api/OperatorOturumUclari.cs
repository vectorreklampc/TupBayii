using System.Text.Json;
using TupBayiProje.Moduller.Identity.Altyapi;

namespace TupBayiProje.Api;

// TBP-77 contracts/openapi.json: operatorLogin, getCurrentOperatorSession, operatorLogout.
// Control-plane yuzeyi: OperatorOturumu politikasi operator token'i ister; tenant token'i 403 alir.
internal static class OperatorOturumUclari
{
    private static readonly JsonSerializerOptions IstekSecenekleri = new(JsonSerializerDefaults.Web)
    {
        AllowDuplicateProperties = false,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow,
    };

    public static void MapOperatorOturumUclari(this IEndpointRouteBuilder uclar)
    {
        var grup = uclar.MapGroup("/api/v1/operator-oturumlar");
        grup.MapPost(string.Empty, GirisAsync).AllowAnonymous().RequireRateLimiting(GirisHizSiniri.Politika);
        grup.MapGet("/mevcut", MevcutOturum).RequireAuthorization(OturumKimlikDogrulamaIsleyicisi.OperatorOturumuPolitikasi);
        grup.MapDelete("/mevcut", CikisAsync).RequireAuthorization(OturumKimlikDogrulamaIsleyicisi.OperatorOturumuPolitikasi);
    }

    private static async Task<IResult> GirisAsync(HttpContext baglam, OperatorOturumServisi oturumServisi)
    {
        if (!baglam.Request.HasJsonContentType()
            || baglam.Request.ContentLength > OturumUclari.AzamiGirisGovdesiBayti)
        {
            return HataYaniti.Dogrulama(baglam);
        }

        var tampon = new byte[OturumUclari.AzamiGirisGovdesiBayti + 1];
        var okunan = await baglam.Request.Body.ReadAtLeastAsync(
            tampon, tampon.Length, throwOnEndOfStream: false, baglam.RequestAborted);
        if (okunan > OturumUclari.AzamiGirisGovdesiBayti)
        {
            return HataYaniti.Dogrulama(baglam);
        }

        OperatorGirisIstegi? istek;
        try
        {
            istek = JsonSerializer.Deserialize<OperatorGirisIstegi>(tampon.AsSpan(0, okunan), IstekSecenekleri);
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

    private static IResult MevcutOturum(HttpContext baglam)
    {
        var oturum = OturumKimlikDogrulamaIsleyicisi.Operator(baglam);
        baglam.Response.Headers.CacheControl = "no-store";
        return Results.Json(new
        {
            oturumId = oturum.OturumId,
            operatorId = oturum.OperatorId,
            sonaErmeZamaniUtc = oturum.SonaErmeZamani,
        });
    }

    private static async Task<IResult> CikisAsync(HttpContext baglam, OperatorOturumServisi oturumServisi)
    {
        var cagiran = OturumKimlikDogrulamaIsleyicisi.Operator(baglam);
        var zaman = await oturumServisi.SonlandirAsync(cagiran, cagiran.OturumId, baglam.RequestAborted);
        if (zaman is null)
        {
            return HataYaniti.KimlikDogrulanamadi(baglam);
        }

        return Results.Json(new { oturumId = cagiran.OturumId, sonlandirmaZamaniUtc = zaman.Value });
    }

    private sealed record OperatorGirisIstegi(string KullaniciAdi, string Parola);
}
