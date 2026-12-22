using TupBayiProje.Moduller.Cylinders.Altyapi;
using TupBayiProje.Moduller.Inventory.Altyapi;
using TupBayiProje.Moduller.Reporting.Altyapi;
using TupBayiProje.Moduller.Reporting.Sozlesmeler;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;
using static TupBayiProje.Api.TenantUcYardimcilari;

namespace TupBayiProje.Api;

// TBP-182 / contracts openapi: tup+arac stok raporu — Reporting'in
// cross-domain anlik kompozisyonu (SOT-REP-001; sozlesme 3.2-b).
// Uc katmani yalniz baglam/baglanti cozumler; lokasyon satirlari
// Inventory'nin ledger-turevli StokBakiye projection'indan, emanet
// ozeti Cylinders Aktif emanet kayitlarindan gelir. Damgalar sozlesme
// 4'e gore raporlanir; etiket/ad cozumu bu endpoint'te yapilmaz
// (POS listeleri tasir).
internal static class EnvanterRaporUclari
{
    public static void MapEnvanterRaporUclari(this IEndpointRouteBuilder uclar)
    {
        var grup = uclar.MapGroup("/api/v1")
            .RequireAuthorization(OturumKimlikDogrulamaIsleyicisi.TenantOturumuPolitikasi);
        grup.MapGet("/envanter-raporlari/tup-arac", TupAracAsync);
    }

    private static async Task<IResult> TupAracAsync(
        HttpContext baglam,
        TenantBaglantiCozucusu cozucu,
        TimeProvider zaman)
    {
        var tenantBaglami = OturumKimlikDogrulamaIsleyicisi.TenantBaglami(baglam);
        await using var kaynak = await TenantBaglantiAcAsync(tenantBaglami, cozucu, baglam.RequestAborted);
        await using var opsDb = OpsBaglami(kaynak.Baglanti, tenantBaglami);

        var isletmeId = await IsletmeIdAsync(opsDb, baglam.RequestAborted);
        var uretici = new TupAracStokRaporuUretici(
            zaman,
            new StokLokasyonDetayUyarlayici(tenantBaglami),
            new MusteriEmanetOzetUyarlayici(tenantBaglami));
        var rapor = await uretici.UretAsync(
            kaynak.Baglanti, isletmeId, baglam.RequestAborted);

        // Spec 4: tenant'ta stok projection izi hic uretilememisse bos
        // sonuc gibi sunulmaz — kararli RAPOR_KAYNAK_YOK.
        if (rapor.KaynakVersiyon is null)
        {
            return HataYaniti.Olustur(
                baglam, StatusCodes.Status404NotFound, "RAPOR_KAYNAK_YOK", "Rapor kaynagi bulunamadi.");
        }

        baglam.Response.Headers.CacheControl = "no-store";
        return Results.Json(new
        {
            uretilmeZamani = rapor.UretilmeZamani,
            kaynakVersiyon = rapor.KaynakVersiyon,
            lokasyonlar = rapor.Lokasyonlar.Select(satir => new
            {
                satir.LokasyonId,
                satir.LokasyonTuru,
                satir.DepoId,
                satir.AracId,
                satir.MusteriId,
                satir.TupTuruId,
                satir.DoluAdet,
                satir.BosAdet,
            }),
            emanetler = rapor.Emanetler.Select(satir => new
            {
                satir.MusteriId,
                satir.TupTuruId,
                satir.EmanetAdet,
                depozitoBirimTutari = ParaYanit(satir.DepozitoBirimTutari),
                depozitoToplam = ParaYanit(satir.DepozitoToplam),
            }),
        });
    }
}
