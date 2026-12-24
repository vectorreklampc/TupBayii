using System.Globalization;
using TupBayiProje.Moduller.Accounting.Altyapi;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;
using static TupBayiProje.Api.TenantUcYardimcilari;

namespace TupBayiProje.Api;

// TBP-183 / contracts openapi: cari ve finans raporlari — Accounting'in
// kendi projection'larindan okur (rapor sozlesmesi 3.1: domain-ici
// rapor sahip domain'de kalir). Uc katmani yalniz baglam, baglanti ve
// aralik dogrulamasi yapar; damgalar sozlesme 4'e gore raporlanir.
internal static class FinansRaporUclari
{
    // Aralik siniri sinirsiz projection taramasini ve sayfasiz
    // kocaman response'u engeller (satis raporuyla ayni).
    private const int AzamiAralikGun = 92;
    private const int VarsayilanSayfaBoyutu = 20;
    private const int AzamiSayfaBoyutu = 100;

    public static void MapFinansRaporUclari(this IEndpointRouteBuilder uclar)
    {
        var grup = uclar.MapGroup("/api/v1/finans-raporlari")
            .RequireAuthorization(OturumKimlikDogrulamaIsleyicisi.TenantOturumuPolitikasi);
        grup.MapGet("/kasa-gunluk", KasaGunlukAsync);
        grup.MapGet("/cari-bakiye", CariBakiyeAsync);
    }

    private static async Task<IResult> KasaGunlukAsync(
        HttpContext baglam,
        TenantBaglantiCozucusu cozucu,
        TimeProvider zaman,
        string? baslangic,
        string? bitis)
    {
        if (!GunCoz(baslangic, out var baslangicGun) ||
            !GunCoz(bitis, out var bitisGun) ||
            baslangicGun > bitisGun ||
            bitisGun.DayNumber - baslangicGun.DayNumber + 1 > AzamiAralikGun)
        {
            return HataYaniti.Dogrulama(baglam);
        }

        var tenantBaglami = OturumKimlikDogrulamaIsleyicisi.TenantBaglami(baglam);
        await using var kaynak = await TenantBaglantiAcAsync(tenantBaglami, cozucu, baglam.RequestAborted);
        await using var opsDb = OpsBaglami(kaynak.Baglanti, tenantBaglami);

        var isletmeId = await IsletmeIdAsync(opsDb, baglam.RequestAborted);
        var sonuc = await new FinansRaporUyarlayici(tenantBaglami).KasaGunlukListeAsync(
            kaynak.Baglanti, isletmeId, baslangicGun, bitisGun, baglam.RequestAborted);
        if (sonuc.KaynakVersiyon is null)
        {
            return KaynakYok(baglam);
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
                satir.KasaId,
                satir.KasaAdi,
                satir.IsGunu,
                nakitGiris = ParaYanit(satir.NakitGiris),
                nakitCikis = ParaYanit(satir.NakitCikis),
                kartNet = ParaYanit(satir.KartNet),
                bankaNet = ParaYanit(satir.BankaNet),
                sayimFarki = ParaYanit(satir.SayimFarki),
                satir.HareketSayisi,
                gunSonuDurumu = GunSonuDurumuAdi(satir.GunSonuDurumu),
                sayilanTutar = ParaYanitVeyaNull(satir.SayilanTutar),
                beklenenTutar = ParaYanitVeyaNull(satir.BeklenenTutar),
                fark = ParaYanitVeyaNull(satir.Fark),
            }),
        });
    }

    private static async Task<IResult> CariBakiyeAsync(
        HttpContext baglam,
        TenantBaglantiCozucusu cozucu,
        TimeProvider zaman,
        int page = 1,
        int pageSize = VarsayilanSayfaBoyutu)
    {
        if (page < 1 || pageSize is < 1 or > AzamiSayfaBoyutu ||
            (page - 1L) * pageSize > int.MaxValue)
        {
            return HataYaniti.Dogrulama(baglam);
        }

        var tenantBaglami = OturumKimlikDogrulamaIsleyicisi.TenantBaglami(baglam);
        await using var kaynak = await TenantBaglantiAcAsync(tenantBaglami, cozucu, baglam.RequestAborted);
        await using var opsDb = OpsBaglami(kaynak.Baglanti, tenantBaglami);

        // Vade tarihi UTC gune gore uretilir ve cari hareket listesi de
        // UTC gunle dilimler; ayni borc iki ucta ayni dilimde kalir.
        var simdi = zaman.GetUtcNow();
        var hesapGunu = DateOnly.FromDateTime(simdi.UtcDateTime);
        var isletmeId = await IsletmeIdAsync(opsDb, baglam.RequestAborted);
        var sonuc = await new FinansRaporUyarlayici(tenantBaglami).CariBakiyeListeAsync(
            kaynak.Baglanti, isletmeId, hesapGunu, page, pageSize, baglam.RequestAborted);
        if (sonuc.KaynakVersiyon is null)
        {
            return KaynakYok(baglam);
        }

        baglam.Response.Headers.CacheControl = "no-store";
        return Results.Json(new
        {
            uretilmeZamani = simdi,
            sonuc.KaynakVersiyon,
            hesapGunu,
            data = sonuc.Satirlar.Select(satir => new
            {
                satir.MusteriId,
                borcToplam = ParaYanit(satir.BorcToplam),
                alacakToplam = ParaYanit(satir.AlacakToplam),
                netBakiye = ParaYanit(satir.NetBakiye),
                acikBorc = new
                {
                    vadesiz = ParaYanit(satir.AcikBorc.Vadesiz),
                    vadesiGelmemis = ParaYanit(satir.AcikBorc.VadesiGelmemis),
                    gecikme1Ve30 = ParaYanit(satir.AcikBorc.Gecikme1Ve30),
                    gecikme31Ve60 = ParaYanit(satir.AcikBorc.Gecikme31Ve60),
                    gecikme61Ve90 = ParaYanit(satir.AcikBorc.Gecikme61Ve90),
                    gecikme90Uzeri = ParaYanit(satir.AcikBorc.Gecikme90Uzeri),
                },
            }),
            pagination = Sayfalama(page, pageSize, sonuc.ToplamSatir),
        });
    }

    // Sozlesme 4: projection hic uretilmemisse bos sonuc gibi sunulmaz.
    // Aralikta satir olmamasi hata degildir (bos liste doner).
    private static IResult KaynakYok(HttpContext baglam) => HataYaniti.Olustur(
        baglam, StatusCodes.Status404NotFound, "RAPOR_KAYNAK_YOK", "Rapor kaynagi bulunamadi.");

    private static bool GunCoz(string? metin, out DateOnly gun) => DateOnly.TryParseExact(
        metin, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out gun);

    private static object? ParaYanitVeyaNull(decimal? tutar) =>
        tutar is { } deger ? ParaYanit(deger) : null;

    private static string? GunSonuDurumuAdi(string? durum) => durum switch
    {
        null => null,
        "Acik" => "ACIK",
        "FarkOnayiBekliyor" => "FARK_ONAYI_BEKLIYOR",
        "Kapali" => "KAPALI",
        _ => throw new InvalidOperationException($"Bilinmeyen gun sonu durumu: {durum}"),
    };
}
