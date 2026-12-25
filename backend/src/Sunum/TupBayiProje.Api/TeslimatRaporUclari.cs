using TupBayiProje.Moduller.Delivery.Altyapi;
using TupBayiProje.Moduller.Fleet.Altyapi;
using TupBayiProje.Moduller.Orders.Altyapi;
using TupBayiProje.Moduller.Reporting.Altyapi;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;
using static TupBayiProje.Api.TenantUcYardimcilari;

namespace TupBayiProje.Api;

// TBP-184 / contracts openapi: teslimat ve kurye raporlari.
// /teslimat-raporlari/performans domain-ici rapordur: Delivery'nin
// rapor_teslimat_gun projection'indan okunur (sozlesme 3.1). /teslimat-
// raporlari/kurye-dispatch Reporting'in cross-domain anlik
// kompozisyonudur (sozlesme 3.2-b): gorev ozeti Orders'tan, basarisiz
// denemeler Delivery'den, arac kapasite/aktiflik Fleet'ten gelir; kaynak
// damgalari ayri raporlanir (sozlesme 4). Uc katmani yalniz
// baglam/baglanti/aralik dogrulamasi yapar.
internal static class TeslimatRaporUclari
{
    private const int PerformansAzamiGun = 92;

    // Kurye raporu projection'dan degil kaynak kayitlardan sayar.
    private const int KuryeAzamiGun = 31;

    public static void MapTeslimatRaporUclari(this IEndpointRouteBuilder uclar)
    {
        var grup = uclar.MapGroup("/api/v1")
            .RequireAuthorization(OturumKimlikDogrulamaIsleyicisi.TenantOturumuPolitikasi);
        grup.MapGet("/teslimat-raporlari/performans", PerformansAsync);
        grup.MapGet("/teslimat-raporlari/kurye-dispatch", KuryeDispatchAsync);
    }

    private static async Task<IResult> PerformansAsync(
        HttpContext baglam,
        TenantBaglantiCozucusu cozucu,
        TimeProvider zaman,
        string? baslangic,
        string? bitis)
    {
        if (!AralikCoz(baslangic, bitis, PerformansAzamiGun, out var baslangicGun, out var bitisGun))
        {
            return HataYaniti.Dogrulama(baglam);
        }

        var tenantBaglami = OturumKimlikDogrulamaIsleyicisi.TenantBaglami(baglam);
        await using var kaynak = await TenantBaglantiAcAsync(tenantBaglami, cozucu, baglam.RequestAborted);
        await using var opsDb = OpsBaglami(kaynak.Baglanti, tenantBaglami);

        var isletmeId = await IsletmeIdAsync(opsDb, baglam.RequestAborted);
        var sonuc = await new TeslimatPerformansRaporUyarlayici(tenantBaglami).GunlukListeAsync(
            kaynak.Baglanti, isletmeId, baslangicGun, bitisGun, baglam.RequestAborted);

        // Spec 4: projection hic uretilmemisse bos sonuc gibi sunulmaz —
        // kararli RAPOR_KAYNAK_YOK. Aralik icinde kapanis olmamasi hata
        // degildir (bos liste doner).
        if (sonuc.KaynakVersiyon is null)
        {
            return HataYaniti.Olustur(
                baglam, StatusCodes.Status404NotFound, "RAPOR_KAYNAK_YOK", "Rapor kaynagi bulunamadi.");
        }

        baglam.Response.Headers.CacheControl = "no-store";
        return Results.Json(new
        {
            uretilmeZamani = zaman.GetUtcNow(),
            sonuc.KaynakVersiyon,
            baslangic = baslangicGun,
            bitis = bitisGun,
            satirlar = sonuc.Satirlar.Select(satir => new
            {
                isGunu = satir.IsGunu,
                satir.TeslimEdilenAdet,
                satir.BasarisizAdet,
                satir.AlinanBosToplam,
            }),
            nedenler = sonuc.Nedenler.Select(satir => new
            {
                isGunu = satir.IsGunu,
                satir.NedenKodu,
                satir.Adet,
            }),
        });
    }

    private static async Task<IResult> KuryeDispatchAsync(
        HttpContext baglam,
        TenantBaglantiCozucusu cozucu,
        TimeProvider zaman,
        string? baslangic,
        string? bitis)
    {
        if (!AralikCoz(baslangic, bitis, KuryeAzamiGun, out var baslangicGun, out var bitisGun))
        {
            return HataYaniti.Dogrulama(baglam);
        }

        var tenantBaglami = OturumKimlikDogrulamaIsleyicisi.TenantBaglami(baglam);
        await using var kaynak = await TenantBaglantiAcAsync(tenantBaglami, cozucu, baglam.RequestAborted);
        await using var opsDb = OpsBaglami(kaynak.Baglanti, tenantBaglami);

        var isletmeId = await IsletmeIdAsync(opsDb, baglam.RequestAborted);
        var uretici = new KuryeDispatchRaporuUretici(
            zaman,
            new DispatchGorevOzetUyarlayici(tenantBaglami),
            new TeslimatPerformansRaporUyarlayici(tenantBaglami),
            new AracRaporUyarlayici(tenantBaglami));
        var rapor = await uretici.UretAsync(
            kaynak.Baglanti, isletmeId, baslangicGun, bitisGun, baglam.RequestAborted);

        // Spec 4: gorev ve arac kaynaklarinin ikisi de hic uretilmemisse
        // bos sonuc gibi sunulmaz — kararli RAPOR_KAYNAK_YOK.
        if (rapor.SiparisKaynakVersiyonu is null && rapor.FiloKaynakVersiyonu is null)
        {
            return HataYaniti.Olustur(
                baglam, StatusCodes.Status404NotFound, "RAPOR_KAYNAK_YOK", "Rapor kaynagi bulunamadi.");
        }

        baglam.Response.Headers.CacheControl = "no-store";
        return Results.Json(new
        {
            uretilmeZamani = rapor.UretilmeZamani,
            kaynakVersiyonlari = new
            {
                dispatch = rapor.SiparisKaynakVersiyonu,
                filo = rapor.FiloKaynakVersiyonu,
                teslimat = rapor.TeslimatKaynakVersiyonu,
            },
            rapor.Baslangic,
            rapor.Bitis,
            rapor.BekleyenGorevAdedi,
            kuryeler = rapor.Kuryeler.Select(satir => new
            {
                satir.KuryeId,
                satir.AtanmisAdet,
                satir.TamamlananAdet,
                satir.IptalAdet,
                satir.BasarisizAdet,
                satir.BasarisizDenemeAdet,
            }),
            araclar = rapor.Araclar.Select(satir => new
            {
                satir.AracId,
                satir.Plaka,
                satir.KapasiteKg,
                satir.AktifMi,
                satir.AktifGorevAdedi,
                satir.AktifGerekliKapasiteKg,
            }),
        });
    }

    private static bool AralikCoz(
        string? baslangic, string? bitis, int azamiGun, out DateOnly ilk, out DateOnly son)
    {
        son = default;
        return GunCoz(baslangic, out ilk) && GunCoz(bitis, out son) &&
            ilk <= son && son.DayNumber - ilk.DayNumber < azamiGun;
    }
}
