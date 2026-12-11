using System.Text.Json;
using TupBayiProje.Moduller.Identity.Altyapi;
using TupBayiProje.Moduller.Identity.Domain;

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
        grup.MapGet(string.Empty, OturumlariListeleAsync).RequireAuthorization(OturumKimlikDogrulamaIsleyicisi.TenantOturumuPolitikasi);
        grup.MapGet("/mevcut", MevcutOturum).RequireAuthorization(OturumKimlikDogrulamaIsleyicisi.TenantOturumuPolitikasi);
        grup.MapDelete("/mevcut", CikisAsync).RequireAuthorization(OturumKimlikDogrulamaIsleyicisi.TenantOturumuPolitikasi);
        grup.MapDelete("/{oturumId}", IptalAsync).RequireAuthorization(OturumKimlikDogrulamaIsleyicisi.TenantOturumuPolitikasi);
        grup.MapPost("/mevcut/parola", ParolaDegistirAsync).RequireAuthorization(OturumKimlikDogrulamaIsleyicisi.TenantOturumuPolitikasi);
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

    private const int VarsayilanSayfaBoyutu = 20;
    private const int AzamiSayfaBoyutu = 100;

    private static async Task<IResult> OturumlariListeleAsync(
        HttpContext baglam, OturumServisi oturumServisi, int page = 1, int pageSize = VarsayilanSayfaBoyutu)
    {
        if (page < 1 || pageSize is < 1 or > AzamiSayfaBoyutu)
        {
            return HataYaniti.Dogrulama(baglam);
        }

        var cagiran = OturumKimlikDogrulamaIsleyicisi.Oturum(baglam);
        var (kayitlar, toplam) = await oturumServisi.OturumlariListeleAsync(
            cagiran, page, pageSize, baglam.RequestAborted);
        baglam.Response.Headers.CacheControl = "no-store";
        return Results.Json(new
        {
            data = kayitlar.Select(o => new
            {
                oturumId = o.OturumId,
                baslangicZamaniUtc = o.BaslangicZamani,
                sonaErmeZamaniUtc = o.SonaErmeZamani,
                mevcutMu = o.MevcutMu,
            }),
            pagination = new
            {
                page,
                pageSize,
                totalItems = toplam,
                totalPages = (toplam + pageSize - 1) / pageSize,
            },
        });
    }

    // Giris ile ayni sinirli govde okuma: iki parola alani azami 512 karakter tutar, gerisi 400.
    private static async Task<IResult> ParolaDegistirAsync(HttpContext baglam, OturumServisi oturumServisi)
    {
        if (!baglam.Request.HasJsonContentType() || baglam.Request.ContentLength > AzamiGirisGovdesiBayti)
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

        ParolaDegistirmeIstegi? istek;
        try
        {
            istek = JsonSerializer.Deserialize<ParolaDegistirmeIstegi>(tampon.AsSpan(0, okunan), IstekSecenekleri);
        }
        catch (JsonException)
        {
            return HataYaniti.Dogrulama(baglam);
        }

        if (istek is null || istek.MevcutParola is not { Length: > 0 }
            || istek.YeniParola is not { } yeniParola
            || yeniParola.Length is < ParolaOzetleyici.AsgariParolaUzunlugu
                or > ParolaOzetleyici.AzamiParolaUzunlugu)
        {
            return HataYaniti.Dogrulama(baglam);
        }

        var cagiran = OturumKimlikDogrulamaIsleyicisi.Oturum(baglam);
        var zaman = await oturumServisi.ParolaDegistirAsync(
            cagiran, istek.MevcutParola, yeniParola, baglam.RequestAborted);
        if (zaman is null)
        {
            return HataYaniti.KimlikDogrulanamadi(baglam);
        }

        baglam.Response.Headers.CacheControl = "no-store";
        return Results.Json(new { degistirmeZamaniUtc = zaman.Value });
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

    private sealed record ParolaDegistirmeIstegi(string MevcutParola, string YeniParola);
}
