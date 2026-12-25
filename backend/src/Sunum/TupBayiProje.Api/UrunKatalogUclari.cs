using Microsoft.EntityFrameworkCore;
using TupBayiProje.Moduller.Pricing.Altyapi;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using TupBayiProje.Moduller.TenantOperations.Domain;
using static TupBayiProje.Api.TenantUcYardimcilari;

namespace TupBayiProje.Api;

// TBP-270 / contracts openapi: listProducts ve getCurrentProductPrice.
// Urun tanimi Tenant Operations'in (SOT-OPS-004), fiyat Pricing'indir
// (SOT-PRI-001); uc katmani ikisini yalniz gosterim icin birlestirir.
internal static class UrunKatalogUclari
{
    private const int VarsayilanSayfaBoyutu = 50;
    private const int AzamiSayfaBoyutu = 100;

    public static void MapUrunKatalogUclari(this IEndpointRouteBuilder uclar)
    {
        var grup = uclar.MapGroup("/api/v1/urunler")
            .RequireAuthorization(OturumKimlikDogrulamaIsleyicisi.TenantOturumuPolitikasi);
        grup.MapGet("", UrunlerAsync);
        grup.MapGet("/{urunId:guid}/guncel-fiyat", GuncelFiyatAsync);
    }

    private static async Task<IResult> UrunlerAsync(
        HttpContext baglam,
        TenantBaglantiCozucusu cozucu,
        string? arama,
        int page = 1,
        int pageSize = VarsayilanSayfaBoyutu)
    {
        var aranan = arama?.Trim();
        if (page < 1 || pageSize is < 1 or > AzamiSayfaBoyutu ||
            (page - 1L) * pageSize > int.MaxValue ||
            aranan is { Length: 0 or > Urun.AdAzamiUzunlugu } ||
            aranan?.Any(char.IsControl) == true)
        {
            return HataYaniti.Dogrulama(baglam);
        }

        var tenantBaglami = OturumKimlikDogrulamaIsleyicisi.TenantBaglami(baglam);
        await using var kaynak = await TenantBaglantiAcAsync(tenantBaglami, cozucu, baglam.RequestAborted);
        await using var opsDb = OpsBaglami(kaynak.Baglanti, tenantBaglami);

        var isletmeId = await IsletmeIdAsync(opsDb, baglam.RequestAborted);
        var sorgu = opsDb.Urunler.AsNoTracking()
            .Where(urun => urun.IsletmeId == isletmeId && urun.PasiflestirmeZamani == null);
        if (aranan is not null)
        {
            // Kasiyer Turkce karakter ayirmadan yazar: I, İ, ı ve i ayni sayilir.
            // Joker karakterler kacislanir; arama metni desen olarak yorumlanmaz.
            var adDeseni = "%" + aranan
                .Replace('İ', 'i').Replace('I', 'i').Replace('ı', 'i')
                .Replace("\\", "\\\\", StringComparison.Ordinal)
                .Replace("%", "\\%", StringComparison.Ordinal)
                .Replace("_", "\\_", StringComparison.Ordinal) + "%";
            sorgu = sorgu.Where(urun =>
                urun.Barkod == aranan ||
                EF.Functions.ILike(
                    urun.Ad.Replace("İ", "i").Replace("I", "i").Replace("ı", "i"), adDeseni, "\\"));
        }

        var toplam = await sorgu.CountAsync(baglam.RequestAborted);
        var kayitlar = await sorgu
            .OrderBy(urun => urun.Ad)
            .ThenBy(urun => urun.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(baglam.RequestAborted);
        var fiyatlar = await new FiyatCozumlemeServisi().ListeFiyatlariAsync(
            kaynak.Baglanti, isletmeId, [.. kayitlar.Select(urun => urun.Id)], baglam.RequestAborted);

        baglam.Response.Headers.CacheControl = "no-store";
        return Results.Json(new
        {
            data = kayitlar.Select(urun => new
            {
                urunId = urun.Id,
                urun.Ad,
                turu = urun.Turu.ToString().ToUpperInvariant(),
                birim = urun.Birim.ToString().ToUpperInvariant(),
                urun.Barkod,
                urun.Ozellik,
                urun.GorselAnahtari,
                urun.TupTuruId,
                birimFiyat = fiyatlar.TryGetValue(urun.Id, out var tutar) ? ParaYanit(tutar) : null,
            }),
            pagination = Sayfalama(page, pageSize, toplam),
        });
    }

    private static async Task<IResult> GuncelFiyatAsync(
        HttpContext baglam, TenantBaglantiCozucusu cozucu, Guid urunId)
    {
        var tenantBaglami = OturumKimlikDogrulamaIsleyicisi.TenantBaglami(baglam);
        await using var kaynak = await TenantBaglantiAcAsync(tenantBaglami, cozucu, baglam.RequestAborted);
        await using var opsDb = OpsBaglami(kaynak.Baglanti, tenantBaglami);

        var isletmeId = await IsletmeIdAsync(opsDb, baglam.RequestAborted);
        if (!await opsDb.Urunler.AnyAsync(
            urun => urun.Id == urunId && urun.IsletmeId == isletmeId && urun.PasiflestirmeZamani == null,
            baglam.RequestAborted))
        {
            return HataYaniti.Bulunamadi(baglam);
        }

        var fiyatlar = await new FiyatCozumlemeServisi().ListeFiyatlariAsync(
            kaynak.Baglanti, isletmeId, [urunId], baglam.RequestAborted);
        if (!fiyatlar.TryGetValue(urunId, out var tutar))
        {
            return HataYaniti.Olustur(
                baglam, StatusCodes.Status404NotFound, "FIYAT_YOK", "Urunun guncel fiyati yok.");
        }

        baglam.Response.Headers.CacheControl = "no-store";
        return Results.Json(new { urunId, birimFiyat = ParaYanit(tutar) });
    }
}
