using TupBayiProje.Moduller.Sales.Altyapi;
using TupBayiProje.Moduller.Sales.Sozlesmeler;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;
using static TupBayiProje.Api.TenantUcYardimcilari;

namespace TupBayiProje.Api;

// TBP-181 / contracts openapi: gunluk satis raporu — Sales'in kendi
// rapor_satis_gun projection'indan okur (SOT-REP-001; sozlesme 3.1
// domain-ici rapor sahip domain'de kalir). Uc katmani yalniz
// baglam/baglanti/aralik dogrulamasi yapar; damgalar sozlesme 4'e gore
// raporlanir.
internal static class SatisRaporUclari
{
    // Aralik siniri: arka planda sinirsiz projection taramasini ve
    // sayfa-less kocaman response'u engeller.
    private const int AzamiAralikGun = 92;

    public static void MapSatisRaporUclari(this IEndpointRouteBuilder uclar)
    {
        var grup = uclar.MapGroup("/api/v1")
            .RequireAuthorization(OturumKimlikDogrulamaIsleyicisi.TenantOturumuPolitikasi);
        grup.MapGet("/satis-raporlari/gunluk", GunlukListeAsync);
    }

    private static async Task<IResult> GunlukListeAsync(
        HttpContext baglam,
        TenantBaglantiCozucusu cozucu,
        TimeProvider zaman,
        string? baslangic,
        string? bitis)
    {
        if (!DateOnly.TryParse(baslangic, out var baslangicGun) ||
            !DateOnly.TryParse(bitis, out var bitisGun) ||
            baslangicGun > bitisGun ||
            bitisGun.DayNumber - baslangicGun.DayNumber + 1 > AzamiAralikGun)
        {
            return HataYaniti.Dogrulama(baglam);
        }

        var tenantBaglami = OturumKimlikDogrulamaIsleyicisi.TenantBaglami(baglam);
        await using var kaynak = await TenantBaglantiAcAsync(tenantBaglami, cozucu, baglam.RequestAborted);
        await using var opsDb = OpsBaglami(kaynak.Baglanti, tenantBaglami);

        var isletmeId = await IsletmeIdAsync(opsDb, baglam.RequestAborted);
        var sonuc = await new SatisRaporUyarlayici(tenantBaglami).GunlukListeAsync(
            kaynak.Baglanti, isletmeId, baslangicGun, bitisGun, baglam.RequestAborted);

        // Spec 4: projection kaynagi hic uretilememisse bos sonuc gibi
        // sunulmaz — kararli RAPOR_KAYNAK_YOK. Aralik icinde satir
        // olmamasi hata degildir (bos liste doner).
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
                satir.TamamlananAdet,
                tamamlananTutar = ParaYanit(satir.TamamlananTutar),
                nakitTutar = ParaYanit(satir.NakitTutar),
                kartTutar = ParaYanit(satir.KartTutar),
                bankaTutar = ParaYanit(satir.BankaTutar),
                cariTutar = ParaYanit(satir.CariTutar),
                satir.IptalAdet,
                iptalTutar = ParaYanit(satir.IptalTutar),
                satir.TersAdet,
                tersTutar = ParaYanit(satir.TersTutar),
            }),
        });
    }
}
