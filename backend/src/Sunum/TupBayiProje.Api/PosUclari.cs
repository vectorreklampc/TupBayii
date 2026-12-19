using Microsoft.EntityFrameworkCore;
using Npgsql;
using TupBayiProje.Moduller.Cylinders.Altyapi;
using TupBayiProje.Moduller.Inventory.Altyapi;
using TupBayiProje.Moduller.Inventory.Domain;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;
using static TupBayiProje.Api.TenantUcYardimcilari;

namespace TupBayiProje.Api;

// TBP-126 / contracts openapi: POS lookup yuzeyi. Satis sozlesmesi
// "cagiran lokasyon kimliklerini acik verir" der; bu uclar POS'un
// tupTuruId ve lokasyon cozumlemesini yapabilmesi icin gereken
// salt-okunur katalogu sunar (tup turleri Cylinders'in, lokasyonlar
// Inventory'nin sahibidir — uc katmani yalnizca okur).
internal static class PosUclari
{
    private const int VarsayilanSayfaBoyutu = 50;
    private const int AzamiSayfaBoyutu = 100;

    public static void MapPosUclari(this IEndpointRouteBuilder uclar)
    {
        var grup = uclar.MapGroup("/api/v1")
            .RequireAuthorization(OturumKimlikDogrulamaIsleyicisi.TenantOturumuPolitikasi);
        grup.MapGet("/tup-turleri", TupTurleriAsync);
        grup.MapGet("/stok-lokasyonlar", StokLokasyonlarAsync);
    }

    // listTupTurleri: satis urun kartlari icin tup turu katalogu.
    private static async Task<IResult> TupTurleriAsync(
        HttpContext baglam,
        TenantBaglantiCozucusu cozucu,
        int page = 1,
        int pageSize = VarsayilanSayfaBoyutu)
    {
        if (page < 1 || pageSize is < 1 or > AzamiSayfaBoyutu)
        {
            return HataYaniti.Dogrulama(baglam);
        }

        var tenantBaglami = OturumKimlikDogrulamaIsleyicisi.TenantBaglami(baglam);
        await using var kaynak = await TenantBaglantiAcAsync(tenantBaglami, cozucu, baglam.RequestAborted);
        await using var opsDb = OpsBaglami(kaynak.Baglanti, tenantBaglami);
        await using var db = CylindersBaglami(kaynak.Baglanti, tenantBaglami);

        var isletmeId = await IsletmeIdAsync(opsDb, baglam.RequestAborted);
        var sorgu = db.TupTurleri.AsNoTracking().Where(tur => tur.IsletmeId == isletmeId);
        var toplam = await sorgu.CountAsync(baglam.RequestAborted);
        var kayitlar = await sorgu
            .OrderBy(tur => tur.Ad)
            .ThenBy(tur => tur.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(baglam.RequestAborted);

        baglam.Response.Headers.CacheControl = "no-store";
        return Results.Json(new
        {
            data = kayitlar.Select(tur => new
            {
                tupTuruId = tur.Id,
                tur.Ad,
                tur.Marka,
                tur.KapasiteKg,
            }),
            pagination = Sayfalama(page, pageSize, toplam),
        });
    }

    // listStokLokasyonlar: POS arac (satis noktasi) ve musteri lokasyon
    // cozumlemesi; pasiflesmis lokasyonlar elenmez — karar UI'in.
    private static async Task<IResult> StokLokasyonlarAsync(
        HttpContext baglam,
        TenantBaglantiCozucusu cozucu,
        string? turu,
        int page = 1,
        int pageSize = VarsayilanSayfaBoyutu)
    {
        if (page < 1 || pageSize is < 1 or > AzamiSayfaBoyutu ||
            (turu is not null && !TuruCoz(turu, out _)))
        {
            return HataYaniti.Dogrulama(baglam);
        }

        var tenantBaglami = OturumKimlikDogrulamaIsleyicisi.TenantBaglami(baglam);
        await using var kaynak = await TenantBaglantiAcAsync(tenantBaglami, cozucu, baglam.RequestAborted);
        await using var opsDb = OpsBaglami(kaynak.Baglanti, tenantBaglami);
        await using var db = EnvanterBaglami(kaynak.Baglanti, tenantBaglami);

        var isletmeId = await IsletmeIdAsync(opsDb, baglam.RequestAborted);
        var sorgu = db.StokLokasyonlar.AsNoTracking()
            .Where(lokasyon => lokasyon.IsletmeId == isletmeId);
        if (turu is not null)
        {
            TuruCoz(turu, out var filtre);
            sorgu = sorgu.Where(lokasyon => lokasyon.Turu == filtre);
        }

        var toplam = await sorgu.CountAsync(baglam.RequestAborted);
        var kayitlar = await sorgu
            .OrderBy(lokasyon => lokasyon.Turu)
            .ThenBy(lokasyon => lokasyon.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(baglam.RequestAborted);

        baglam.Response.Headers.CacheControl = "no-store";
        return Results.Json(new
        {
            data = kayitlar.Select(lokasyon => new
            {
                stokLokasyonId = lokasyon.Id,
                turu = lokasyon.Turu.ToString().ToUpperInvariant(),
                lokasyon.DepoId,
                lokasyon.AracId,
                lokasyon.MusteriId,
            }),
            pagination = Sayfalama(page, pageSize, toplam),
        });
    }

    private static CylindersTenantVeritabaniBaglami CylindersBaglami(
        NpgsqlConnection baglanti, DogrulanmisTenantBaglami tenantBaglami) =>
        new(new DbContextOptionsBuilder<CylindersTenantVeritabaniBaglami>()
            .UseNpgsql(baglanti).Options, tenantBaglami);

    private static InventoryTenantVeritabaniBaglami EnvanterBaglami(
        NpgsqlConnection baglanti, DogrulanmisTenantBaglami tenantBaglami) =>
        new(new DbContextOptionsBuilder<InventoryTenantVeritabaniBaglami>()
            .UseNpgsql(baglanti).Options, tenantBaglami);

    private static bool TuruCoz(string deger, out LokasyonTuru turu) =>
        Enum.TryParse(deger, ignoreCase: true, out turu) && Enum.IsDefined(turu);
}
