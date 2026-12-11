namespace TupBayiProje.Api;

// contracts/openapi.json Hata semasi: yalniz kararli kod, guvenli sabit mesaj ve TraceId header'iyla ayni traceId.
// Girdi degeri, istisna ayrintisi veya sir yansitilmaz.
internal static class HataYaniti
{
    public const string TraceIdBasligi = "TraceId";

    public static IResult Olustur(HttpContext baglam, int durumKodu, string kod, string mesaj) =>
        Results.Json(new { code = kod, message = mesaj, traceId = baglam.TraceIdentifier }, statusCode: durumKodu);

    public static IResult Dogrulama(HttpContext baglam) =>
        Olustur(baglam, StatusCodes.Status400BadRequest, "VALIDATION_FAILED", "Istek gecersiz.");

    public static IResult KimlikDogrulanamadi(HttpContext baglam) =>
        Olustur(baglam, StatusCodes.Status401Unauthorized, "UNAUTHENTICATED", "Kimlik dogrulanamadi.");

    public static IResult Yasak(HttpContext baglam) =>
        Olustur(baglam, StatusCodes.Status403Forbidden, "FORBIDDEN", "Bu islem icin yetkiniz yok.");

    public static IResult Bulunamadi(HttpContext baglam) =>
        Olustur(baglam, StatusCodes.Status404NotFound, "NOT_FOUND", "Kaynak bulunamadi.");

    public static IResult IcHata(HttpContext baglam) =>
        Olustur(baglam, StatusCodes.Status500InternalServerError, "INTERNAL_ERROR", "Beklenmeyen bir hata olustu.");
}
