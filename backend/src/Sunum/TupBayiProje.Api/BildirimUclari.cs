using Microsoft.EntityFrameworkCore;
using Npgsql;
using TupBayiProje.Moduller.Notifications.Altyapi;
using TupBayiProje.Moduller.Notifications.Domain;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;
using static TupBayiProje.Api.TenantUcYardimcilari;

namespace TupBayiProje.Api;

// TBP-185 (2/2) / SOT-NOT-001: bildirim listeleme ve kullanici aksiyon
// uclari. Liste ve aksiyon kapsami DogrulanmisTenantBaglami'nin tek
// isletmesidir; client bildirim/tenant kimligi beyani yetki kaynagi
// degildir. Bildirim uzerinden kaynak domain state'i degismez —
// aksiyon yalniz kullanici_durumu yazar (sozlesme 5.2).
internal static class BildirimUclari
{
    private const int VarsayilanSayfaBoyutu = 20;
    private const int AzamiSayfaBoyutu = 100;

    public static void MapBildirimUclari(this IEndpointRouteBuilder uclar)
    {
        var grup = uclar.MapGroup("/api/v1/bildirimler")
            .RequireAuthorization(OturumKimlikDogrulamaIsleyicisi.TenantOturumuPolitikasi);
        grup.MapGet(string.Empty, ListeleAsync);
        grup.MapPost("/{bildirimId:guid}/okundu", OkunduAsync);
        grup.MapPost("/{bildirimId:guid}/aksiyon", AksiyonAsync);
    }

    private static async Task<IResult> ListeleAsync(
        HttpContext baglam,
        TenantBaglantiCozucusu cozucu,
        TimeProvider saat,
        bool? okunmadi,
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
        await using var db = BildirimBaglami(kaynak.Baglanti, tenantBaglami);

        var isletmeId = await IsletmeIdAsync(opsDb, baglam.RequestAborted);
        var sorgu = db.Bildirimler.AsNoTracking().Where(b => b.IsletmeId == isletmeId);
        if (okunmadi is true)
        {
            sorgu = sorgu.Where(b => b.KullaniciDurumu == BildirimKullaniciDurumu.Okunmadi);
        }

        var toplam = await sorgu.CountAsync(baglam.RequestAborted);
        var kayitlar = await sorgu
            .OrderByDescending(b => b.OlusturmaZamani)
            .ThenByDescending(b => b.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(baglam.RequestAborted);

        baglam.Response.Headers.CacheControl = "no-store";
        return Results.Json(new
        {
            data = kayitlar.Select(BildirimYanit),
            pagination = Sayfalama(page, pageSize, toplam),
            uretilmeZamani = saat.GetUtcNow(),
        });
    }

    private static async Task<IResult> OkunduAsync(
        HttpContext baglam, TenantBaglantiCozucusu cozucu, TimeProvider saat, Guid bildirimId) =>
        await AksiyonUygulaAsync(baglam, cozucu, saat, bildirimId, bildirim => bildirim.OkunduIsaretle(saat.GetUtcNow()));

    private static async Task<IResult> AksiyonAsync(
        HttpContext baglam, TenantBaglantiCozucusu cozucu, TimeProvider saat, Guid bildirimId) =>
        await AksiyonUygulaAsync(baglam, cozucu, saat, bildirimId, bildirim => bildirim.AksiyonAl(saat.GetUtcNow()));

    private static async Task<IResult> AksiyonUygulaAsync(
        HttpContext baglam,
        TenantBaglantiCozucusu cozucu,
        TimeProvider saat,
        Guid bildirimId,
        Action<Bildirim> aksiyon)
    {
        var tenantBaglami = OturumKimlikDogrulamaIsleyicisi.TenantBaglami(baglam);
        await using var kaynak = await TenantBaglantiAcAsync(tenantBaglami, cozucu, baglam.RequestAborted);
        await using var opsDb = OpsBaglami(kaynak.Baglanti, tenantBaglami);
        await using var db = BildirimBaglami(kaynak.Baglanti, tenantBaglami);

        var isletmeId = await IsletmeIdAsync(opsDb, baglam.RequestAborted);
        var bildirim = await db.Bildirimler
            .Include(b => b.Gecmis)
            .SingleOrDefaultAsync(b => b.Id == bildirimId && b.IsletmeId == isletmeId, baglam.RequestAborted);
        if (bildirim is null)
        {
            return HataYaniti.Bulunamadi(baglam);
        }

        try
        {
            aksiyon(bildirim);
            await db.SaveChangesAsync(baglam.RequestAborted);
        }
        catch (InvalidOperationException hata) when (hata.Message.StartsWith(
            Bildirim.HataKoduDurumGecersiz, StringComparison.Ordinal))
        {
            return HataYaniti.Olustur(
                baglam,
                StatusCodes.Status409Conflict,
                Bildirim.HataKoduDurumGecersiz,
                "Bildirim bu durumda bu isleme izin vermez.");
        }
        catch (DbUpdateConcurrencyException)
        {
            // Eszamanli istek gecisi once yazdi: terminal kullanici
            // durumu geri alinamaz; kararsiz 409 dondurulur.
            return HataYaniti.Olustur(
                baglam,
                StatusCodes.Status409Conflict,
                Bildirim.HataKoduDurumGecersiz,
                "Bildirim bu durumda bu isleme izin vermez.");
        }
        return Results.Json(BildirimYanit(bildirim));
    }

    private static NotificationsTenantVeritabaniBaglami BildirimBaglami(
        NpgsqlConnection baglanti, DogrulanmisTenantBaglami tenantBaglami) =>
        new(new DbContextOptionsBuilder<NotificationsTenantVeritabaniBaglami>()
            .UseNpgsql(baglanti).Options, tenantBaglami);

    private static object BildirimYanit(Bildirim bildirim) => new
    {
        bildirimId = bildirim.Id,
        olayAdi = bildirim.OlayAdi,
        baslik = bildirim.Baslik,
        govde = bildirim.Govde,
        hedef = bildirim.Hedef,
        durum = bildirim.Durum.ToString(),
        kullaniciDurumu = bildirim.KullaniciDurumu.ToString(),
        olusturmaZamani = bildirim.OlusturmaZamani,
        guncellemeZamani = bildirim.GuncellemeZamani,
    };
}
