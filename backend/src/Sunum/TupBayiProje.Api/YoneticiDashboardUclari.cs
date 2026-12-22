using TupBayiProje.Moduller.Accounting.Altyapi;
using TupBayiProje.Moduller.Delivery.Altyapi;
using TupBayiProje.Moduller.Inventory.Altyapi;
using TupBayiProje.Moduller.Reporting.Altyapi;
using TupBayiProje.Moduller.Reporting.Sozlesmeler;
using TupBayiProje.Moduller.Sales.Altyapi;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;
using static TupBayiProje.Api.TenantUcYardimcilari;

namespace TupBayiProje.Api;

// TBP-180 / contracts openapi: yonetici dashboard'u — Reporting'in
// cross-domain anlik kompozisyonu (SOT-REP-001). Uc katmani yalniz
// baglam/baglanti cozumler; kart verisi sahip domain query
// contract'larindan gelir, damgalar sozlesme 4'e gore raporlanir.
internal static class YoneticiDashboardUclari
{
    public static void MapYoneticiDashboardUclari(this IEndpointRouteBuilder uclar)
    {
        var grup = uclar.MapGroup("/api/v1")
            .RequireAuthorization(OturumKimlikDogrulamaIsleyicisi.TenantOturumuPolitikasi);
        grup.MapGet("/yonetici-dashboard", GetirAsync);
    }

    // getYoneticiDashboard: gun sunucu tarafinda UTC olarak uretilir —
    // isletme saat-dilimi tanimi olmadigindan gun siniri deterministik
    // UTC'dir (spec deferred karar).
    private static async Task<IResult> GetirAsync(
        HttpContext baglam,
        TenantBaglantiCozucusu cozucu,
        TimeProvider zaman)
    {
        var tenantBaglami = OturumKimlikDogrulamaIsleyicisi.TenantBaglami(baglam);
        await using var kaynak = await TenantBaglantiAcAsync(tenantBaglami, cozucu, baglam.RequestAborted);
        await using var opsDb = OpsBaglami(kaynak.Baglanti, tenantBaglami);

        var isletmeId = await IsletmeIdAsync(opsDb, baglam.RequestAborted);
        var gun = DateOnly.FromDateTime(zaman.GetUtcNow().UtcDateTime);

        var uretici = new YoneticiDashboardUretici(
            zaman,
            new SatisGunOzetUyarlayici(tenantBaglami),
            new StokOzetUyarlayici(tenantBaglami),
            new FinansOzetUyarlayici(tenantBaglami),
            new TeslimatGunOzetUyarlayici(tenantBaglami));

        YoneticiDashboard dashboard = await uretici.DashboardUretAsync(
            kaynak.Baglanti, isletmeId, gun, baglam.RequestAborted);

        baglam.Response.Headers.CacheControl = "no-store";
        return Results.Json(new
        {
            uretilmeZamani = dashboard.UretilmeZamani,
            gun = dashboard.Gun,
            satis = new
            {
                dashboard.Satis.TamamlananAdet,
                tamamlananTutar = ParaYanit(dashboard.Satis.TamamlananTutar),
                dashboard.Satis.IptalAdet,
                dashboard.Satis.UretilmeZamani,
            },
            stok = new
            {
                dashboard.Stok.DoluAdet,
                dashboard.Stok.BosAdet,
                dashboard.Stok.UretilmeZamani,
            },
            finans = new
            {
                dashboard.Finans.SonIsGunu,
                nakitGiris = ParaYanit(dashboard.Finans.NakitGiris),
                nakitCikis = ParaYanit(dashboard.Finans.NakitCikis),
                kartToplam = ParaYanit(dashboard.Finans.KartToplam),
                bankaToplam = ParaYanit(dashboard.Finans.BankaToplam),
                dashboard.Finans.KasaGunSatirSayisi,
                cariNetBakiye = ParaYanit(dashboard.Finans.CariNetBakiye),
                dashboard.Finans.CariMusteriSayisi,
                dashboard.Finans.UretilmeZamani,
                kaynakVersiyon = dashboard.Finans.KaynakVersiyon,
            },
            teslimat = new
            {
                dashboard.Teslimat.BekleyenAdet,
                dashboard.Teslimat.YuklenenAdet,
                dashboard.Teslimat.YoldaAdet,
                dashboard.Teslimat.TeslimEdilenAdet,
                dashboard.Teslimat.BasarisizAdet,
                dashboard.Teslimat.UretilmeZamani,
            },
        });
    }
}
