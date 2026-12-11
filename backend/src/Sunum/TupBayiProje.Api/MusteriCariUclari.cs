using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TupBayiProje.Moduller.Accounting.Altyapi;
using TupBayiProje.Moduller.Accounting.Domain;
using TupBayiProje.Moduller.Customers.Altyapi;
using TupBayiProje.Moduller.Customers.Domain;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;
using TupBayiProje.Moduller.TenantOperations.Altyapi;

namespace TupBayiProje.Api;

// TBP-102 / SOT sozlesme 4-5 + contracts/openapi.json: musteri/cari query ve
// command yuzeyi. Tum uclar TenantOturumu politikasi ister (operator -> 403);
// tenant DB DogrulanmisTenantBaglami'ndan cozulur (INV-TEN). Para tutarlari
// ParaTutari contract'idir: {tutar: "123.45" metin, paraBirimi: "TRY"} — tek
// desteklenen para birimi TRY'dir.
internal static class MusteriCariUclari
{
    internal const int AzamiGovdeBayti = 8 * 1024;

    private const int VarsayilanSayfaBoyutu = 20;
    private const int AzamiSayfaBoyutu = 100;
    private const int IdempotencyAnahtariAzamiUzunlugu = 64;
    private const string TekParaBirimi = "TRY";

    // Zorunlu, null olmayan, tekrarsiz alanlar; bilinmeyen alan 400.
    private static readonly JsonSerializerOptions IstekSecenekleri = new(JsonSerializerDefaults.Web)
    {
        AllowDuplicateProperties = false,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow,
    };

    public static void MapMusteriCariUclari(this IEndpointRouteBuilder uclar)
    {
        var grup = uclar.MapGroup("/api/v1/musteriler")
            .RequireAuthorization(OturumKimlikDogrulamaIsleyicisi.TenantOturumuPolitikasi);

        grup.MapGet(string.Empty, TelefonlaAraAsync);
        grup.MapPost(string.Empty, OlusturAsync);
        grup.MapGet("/{musteriId:guid}", DetayAsync);
        grup.MapPatch("/{musteriId:guid}", GuncelleAsync);
        grup.MapPost("/{musteriId:guid}/pasiflestirme", PasiflestirAsync);

        grup.MapGet("/{musteriId:guid}/adresler", AdresleriListeleAsync);
        grup.MapPost("/{musteriId:guid}/adresler", AdresEkleAsync);
        grup.MapDelete("/{musteriId:guid}/adresler/{adresId:guid}", AdresPasiflestirAsync);

        grup.MapGet("/{musteriId:guid}/cari-ozet", CariOzetAsync);
        grup.MapGet("/{musteriId:guid}/cari-hareketler", CariHareketleriListeleAsync);
        grup.MapPost("/{musteriId:guid}/cari-hareketler", CariHareketEkleAsync);
        grup.MapPost("/{musteriId:guid}/cari-hareketler/{hareketId:guid}/ters-kayit", TersKayitAsync);
        grup.MapPut("/{musteriId:guid}/kredi-sarti", KrediSartiKurAsync);
    }

    // ---------------- musteri ----------------

    // searchCustomersByPhone: telefon kanonik rakamlara normalize edilip birebir
    // karsilastirilir (TBP-98 duplicate policy'nin arama tarafi).
    private static async Task<IResult> TelefonlaAraAsync(
        HttpContext baglam,
        TenantBaglantiCozucusu cozucu,
        string? telefon,
        int page = 1,
        int pageSize = VarsayilanSayfaBoyutu)
    {
        if (page < 1 || pageSize is < 1 or > AzamiSayfaBoyutu || telefon is null ||
            !TelefonKanoniklestir(telefon, out var kanonik))
        {
            return HataYaniti.Dogrulama(baglam);
        }

        var tenantBaglami = OturumKimlikDogrulamaIsleyicisi.TenantBaglami(baglam);
        await using var kaynak = await TenantBaglantiAcAsync(tenantBaglami, cozucu, baglam.RequestAborted);
        await using var db = CustomersBaglami(kaynak.Baglanti, tenantBaglami);

        var sorgu = db.Musteriler.AsNoTracking()
            .Where(m => m.PasiflestirmeZamani == null && m.Telefon == kanonik);
        var toplam = await sorgu.CountAsync(baglam.RequestAborted);
        var kayitlar = await sorgu
            .OrderBy(m => m.Ad)
            .ThenBy(m => m.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(baglam.RequestAborted);

        baglam.Response.Headers.CacheControl = "no-store";
        return Results.Json(new
        {
            data = kayitlar.Select(MusteriYanit),
            pagination = Sayfalama(page, pageSize, toplam),
        });
    }

    private static async Task<IResult> OlusturAsync(
        HttpContext baglam, TenantBaglantiCozucusu cozucu, TimeProvider saat)
    {
        if (await IstekGovdesiOkuAsync(baglam) is not { } govde ||
            !GovdeyiCoz<MusteriOlusturmaIstegi>(govde, out var istek) ||
            istek.ad is not { } ad || istek.telefon is not { } telefon ||
            !TuruCoz(istek.turu, out MusteriTuru turu))
        {
            return HataYaniti.Dogrulama(baglam);
        }

        var tenantBaglami = OturumKimlikDogrulamaIsleyicisi.TenantBaglami(baglam);
        await using var kaynak = await TenantBaglantiAcAsync(tenantBaglami, cozucu, baglam.RequestAborted);
        await using var opsDb = OpsBaglami(kaynak.Baglanti, tenantBaglami);
        await using var db = CustomersBaglami(kaynak.Baglanti, tenantBaglami);

        var isletmeId = await opsDb.Isletmeler
            .Select(i => i.Id)
            .SingleAsync(baglam.RequestAborted);

        Musteri musteri;
        try
        {
            musteri = Musteri.Olustur(
                isletmeId, turu, ad, telefon, istek.vergiNumarasi, saat.GetUtcNow());
        }
        catch (ArgumentException)
        {
            return HataYaniti.Dogrulama(baglam);
        }

        db.Musteriler.Add(musteri);
        try
        {
            await db.SaveChangesAsync(baglam.RequestAborted);
        }
        catch (DbUpdateException ex) when (TekilIhlaliMi(ex, "ux_musteri_isletme_telefon"))
        {
            return HataYaniti.Olustur(
                baglam, StatusCodes.Status409Conflict, "MUSTERI_TELEFON_TEKRAR",
                "Bu telefon numarasiyla aktif bir musteri kaydi zaten var.");
        }

        return Results.Json(MusteriYanit(musteri), statusCode: StatusCodes.Status201Created);
    }

    private static async Task<IResult> DetayAsync(
        HttpContext baglam, TenantBaglantiCozucusu cozucu, Guid musteriId)
    {
        var tenantBaglami = OturumKimlikDogrulamaIsleyicisi.TenantBaglami(baglam);
        await using var kaynak = await TenantBaglantiAcAsync(tenantBaglami, cozucu, baglam.RequestAborted);
        await using var db = CustomersBaglami(kaynak.Baglanti, tenantBaglami);

        var musteri = await db.Musteriler
            .SingleOrDefaultAsync(m => m.Id == musteriId, baglam.RequestAborted);
        if (musteri is null)
        {
            return HataYaniti.Bulunamadi(baglam);
        }

        baglam.Response.Headers.CacheControl = "no-store";
        return Results.Json(MusteriYanit(musteri));
    }

    // updateCustomer: version beklenen degerle karsilastirilir; eslesmezse
    // 409 CONCURRENCY_CONFLICT. EF concurrency token'i ayni anda commit eden
    // iki yazmayi da yakalar (optimistic concurrency, INV standardi 9).
    private static async Task<IResult> GuncelleAsync(
        HttpContext baglam, TenantBaglantiCozucusu cozucu, TimeProvider saat, Guid musteriId)
    {
        if (await IstekGovdesiOkuAsync(baglam) is not { } govde ||
            !GovdeyiCoz<MusteriGuncellemeIstegi>(govde, out var istek) ||
            istek.version is not { } beklenenVersiyon ||
            (istek.turu is null && istek.ad is null &&
             istek.telefon is null && istek.vergiNumarasi is null) ||
            (istek.turu is not null && !TuruCoz(istek.turu, out MusteriTuru _)))
        {
            return HataYaniti.Dogrulama(baglam);
        }

        var tenantBaglami = OturumKimlikDogrulamaIsleyicisi.TenantBaglami(baglam);
        await using var kaynak = await TenantBaglantiAcAsync(tenantBaglami, cozucu, baglam.RequestAborted);
        await using var db = CustomersBaglami(kaynak.Baglanti, tenantBaglami);

        var musteri = await db.Musteriler
            .SingleOrDefaultAsync(m => m.Id == musteriId, baglam.RequestAborted);
        if (musteri is null)
        {
            return HataYaniti.Bulunamadi(baglam);
        }

        if (musteri.Versiyon != beklenenVersiyon)
        {
            return HataYaniti.Olustur(
                baglam, StatusCodes.Status409Conflict, "CONCURRENCY_CONFLICT",
                "Kayit baska bir istekle degistirilmis; guncel versiyonu okuyup tekrar deneyin.");
        }

        try
        {
            musteri.Guncelle(
                istek.turu is not null ? ParseTuru(istek.turu) : musteri.Turu,
                istek.ad ?? musteri.Ad,
                istek.telefon ?? musteri.Telefon,
                istek.vergiNumarasi ?? musteri.VergiNumarasi,
                saat.GetUtcNow());
        }
        catch (ArgumentException)
        {
            return HataYaniti.Dogrulama(baglam);
        }

        try
        {
            await db.SaveChangesAsync(baglam.RequestAborted);
        }
        catch (DbUpdateConcurrencyException)
        {
            return HataYaniti.Olustur(
                baglam, StatusCodes.Status409Conflict, "CONCURRENCY_CONFLICT",
                "Kayit baska bir istekle degistirilmis; guncel versiyonu okuyup tekrar deneyin.");
        }
        catch (DbUpdateException ex) when (TekilIhlaliMi(ex, "ux_musteri_isletme_telefon"))
        {
            return HataYaniti.Olustur(
                baglam, StatusCodes.Status409Conflict, "MUSTERI_TELEFON_TEKRAR",
                "Bu telefon numarasiyla aktif bir musteri kaydi zaten var.");
        }

        return Results.Json(MusteriYanit(musteri));
    }

    private static async Task<IResult> PasiflestirAsync(
        HttpContext baglam, TenantBaglantiCozucusu cozucu, TimeProvider saat, Guid musteriId)
    {
        if (await IstekGovdesiOkuAsync(baglam) is not { } govde ||
            !GovdeyiCoz<MusteriPasiflestirmeIstegi>(govde, out var istek) ||
            istek.version is not { } beklenenVersiyon)
        {
            return HataYaniti.Dogrulama(baglam);
        }

        var tenantBaglami = OturumKimlikDogrulamaIsleyicisi.TenantBaglami(baglam);
        await using var kaynak = await TenantBaglantiAcAsync(tenantBaglami, cozucu, baglam.RequestAborted);
        await using var db = CustomersBaglami(kaynak.Baglanti, tenantBaglami);

        var musteri = await db.Musteriler
            .SingleOrDefaultAsync(m => m.Id == musteriId, baglam.RequestAborted);
        if (musteri is null)
        {
            return HataYaniti.Bulunamadi(baglam);
        }

        // Uygulanmis pasiflestirmenin retry'i eski version tasir -> 409.
        if (musteri.Versiyon != beklenenVersiyon)
        {
            return HataYaniti.Olustur(
                baglam, StatusCodes.Status409Conflict, "CONCURRENCY_CONFLICT",
                "Kayit baska bir istekle degistirilmis; guncel versiyonu okuyup tekrar deneyin.");
        }

        musteri.Pasiflestir(saat.GetUtcNow());
        try
        {
            await db.SaveChangesAsync(baglam.RequestAborted);
        }
        catch (DbUpdateConcurrencyException)
        {
            return HataYaniti.Olustur(
                baglam, StatusCodes.Status409Conflict, "CONCURRENCY_CONFLICT",
                "Kayit baska bir istekle degistirilmis; guncel versiyonu okuyup tekrar deneyin.");
        }

        return Results.Json(MusteriYanit(musteri));
    }

    // ---------------- adres ----------------

    private static async Task<IResult> AdresleriListeleAsync(
        HttpContext baglam, TenantBaglantiCozucusu cozucu, Guid musteriId)
    {
        var tenantBaglami = OturumKimlikDogrulamaIsleyicisi.TenantBaglami(baglam);
        await using var kaynak = await TenantBaglantiAcAsync(tenantBaglami, cozucu, baglam.RequestAborted);
        await using var db = CustomersBaglami(kaynak.Baglanti, tenantBaglami);

        if (!await MusteriVarMiAsync(db, musteriId, baglam.RequestAborted))
        {
            return HataYaniti.Bulunamadi(baglam);
        }

        var adresler = await db.MusteriAdresleri.AsNoTracking()
            .Where(a => a.MusteriId == musteriId && a.PasiflestirmeZamani == null)
            .OrderByDescending(a => a.BirincilMi)
            .ThenBy(a => a.OlusturmaZamani)
            .ToListAsync(baglam.RequestAborted);

        baglam.Response.Headers.CacheControl = "no-store";
        return Results.Json(new { data = adresler.Select(AdresYanit) });
    }

    private static async Task<IResult> AdresEkleAsync(
        HttpContext baglam, TenantBaglantiCozucusu cozucu, TimeProvider saat, Guid musteriId)
    {
        if (await IstekGovdesiOkuAsync(baglam) is not { } govde ||
            !GovdeyiCoz<AdresOlusturmaIstegi>(govde, out var istek) ||
            istek.baslik is not { } baslik || istek.adresSatiri is not { } adresSatiri)
        {
            return HataYaniti.Dogrulama(baglam);
        }

        var tenantBaglami = OturumKimlikDogrulamaIsleyicisi.TenantBaglami(baglam);
        await using var kaynak = await TenantBaglantiAcAsync(tenantBaglami, cozucu, baglam.RequestAborted);
        await using var db = CustomersBaglami(kaynak.Baglanti, tenantBaglami);

        var musteri = await AktifMusteriAsync(db, musteriId, baglam.RequestAborted);
        if (musteri is null)
        {
            return HataYaniti.Bulunamadi(baglam);
        }

        MusteriAdresi adres;
        try
        {
            adres = MusteriAdresi.Olustur(
                musteri.IsletmeId, musteriId, baslik, istek.mahalle, adresSatiri,
                istek.ilce, istek.il, istek.teslimatNotu, istek.birincilMi ?? false, saat.GetUtcNow());
        }
        catch (ArgumentException)
        {
            return HataYaniti.Dogrulama(baglam);
        }

        // Yeni birincil geliyorsa mevcut aktif birincil ayni transaction icinde
        // indirilir; kismi tekil indeks iki aktif birincile izin vermez.
        await using var transaction = await db.Database
            .BeginTransactionAsync(baglam.RequestAborted);

        if (adres.BirincilMi)
        {
            var oncekiler = await db.MusteriAdresleri
                .Where(a => a.MusteriId == musteriId && a.PasiflestirmeZamani == null && a.BirincilMi)
                .ToListAsync(baglam.RequestAborted);
            foreach (var onceki in oncekiler)
            {
                onceki.Guncelle(
                    onceki.Baslik, onceki.Mahalle, onceki.AdresSatiri, onceki.Ilce,
                    onceki.Il, onceki.TeslimatNotu, birincilMi: false, saat.GetUtcNow());
            }

            await db.SaveChangesAsync(baglam.RequestAborted);
        }

        db.MusteriAdresleri.Add(adres);
        await db.SaveChangesAsync(baglam.RequestAborted);
        await transaction.CommitAsync(baglam.RequestAborted);

        return Results.Json(AdresYanit(adres), statusCode: StatusCodes.Status201Created);
    }

    private static async Task<IResult> AdresPasiflestirAsync(
        HttpContext baglam, TenantBaglantiCozucusu cozucu, TimeProvider saat,
        Guid musteriId, Guid adresId)
    {
        var tenantBaglami = OturumKimlikDogrulamaIsleyicisi.TenantBaglami(baglam);
        await using var kaynak = await TenantBaglantiAcAsync(tenantBaglami, cozucu, baglam.RequestAborted);
        await using var db = CustomersBaglami(kaynak.Baglanti, tenantBaglami);

        var adres = await db.MusteriAdresleri
            .SingleOrDefaultAsync(a => a.Id == adresId && a.MusteriId == musteriId, baglam.RequestAborted);
        if (adres is null)
        {
            return HataYaniti.Bulunamadi(baglam);
        }

        // Idempotent: zaten pasif adres icin de 204.
        adres.Pasiflestir(saat.GetUtcNow());
        await db.SaveChangesAsync(baglam.RequestAborted);
        return Results.NoContent();
    }

    // ---------------- cari ----------------

    private static async Task<IResult> CariOzetAsync(
        HttpContext baglam, TenantBaglantiCozucusu cozucu, Guid musteriId)
    {
        var tenantBaglami = OturumKimlikDogrulamaIsleyicisi.TenantBaglami(baglam);
        await using var kaynak = await TenantBaglantiAcAsync(tenantBaglami, cozucu, baglam.RequestAborted);
        await using var db = CustomersBaglami(kaynak.Baglanti, tenantBaglami);
        await using var cariDb = CariBaglami(kaynak.Baglanti, tenantBaglami);

        if (!await MusteriVarMiAsync(db, musteriId, baglam.RequestAborted))
        {
            return HataYaniti.Bulunamadi(baglam);
        }

        var bakiye = await AcikBakiyeAsync(cariDb, musteriId, baglam.RequestAborted);
        var sart = await cariDb.MusteriKrediSartlari.AsNoTracking()
            .SingleOrDefaultAsync(s => s.MusteriId == musteriId, baglam.RequestAborted);

        var krediDurumu = sart?.KrediDurumunuDegerlendir(bakiye) ?? KrediDurumu.LimitTanimliDegil;
        baglam.Response.Headers.CacheControl = "no-store";
        return Results.Json(new
        {
            musteriId,
            acikBakiye = ParaYanit(bakiye),
            krediLimiti = sart?.KrediLimiti is { } limit ? ParaYanit(limit) : null,
            vadeGunu = sart?.VadeGunu,
            krediDurumu = KrediDurumuAdi(krediDurumu),
        });
    }

    private static async Task<IResult> CariHareketleriListeleAsync(
        HttpContext baglam, TenantBaglantiCozucusu cozucu, TimeProvider saat,
        Guid musteriId, int page = 1, int pageSize = VarsayilanSayfaBoyutu)
    {
        if (page < 1 || pageSize is < 1 or > AzamiSayfaBoyutu)
        {
            return HataYaniti.Dogrulama(baglam);
        }

        var tenantBaglami = OturumKimlikDogrulamaIsleyicisi.TenantBaglami(baglam);
        await using var kaynak = await TenantBaglantiAcAsync(tenantBaglami, cozucu, baglam.RequestAborted);
        await using var db = CustomersBaglami(kaynak.Baglanti, tenantBaglami);
        await using var cariDb = CariBaglami(kaynak.Baglanti, tenantBaglami);

        if (!await MusteriVarMiAsync(db, musteriId, baglam.RequestAborted))
        {
            return HataYaniti.Bulunamadi(baglam);
        }

        var sorgu = cariDb.CariHareketler.AsNoTracking().Where(h => h.MusteriId == musteriId);
        var toplam = await sorgu.CountAsync(baglam.RequestAborted);
        var kayitlar = await sorgu
            .OrderByDescending(h => h.KayitZamani)
            .ThenByDescending(h => h.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(baglam.RequestAborted);

        var bugun = DateOnly.FromDateTime(saat.GetUtcNow().UtcDateTime);
        baglam.Response.Headers.CacheControl = "no-store";
        return Results.Json(new
        {
            data = kayitlar.Select(h => HareketYanit(h, bugun)),
            pagination = Sayfalama(page, pageSize, toplam),
        });
    }

    private static async Task<IResult> CariHareketEkleAsync(
        HttpContext baglam, TenantBaglantiCozucusu cozucu, TimeProvider saat, Guid musteriId)
    {
        if (!IdempotencyAnahtariOku(baglam, out var anahtar) ||
            await IstekGovdesiOkuAsync(baglam) is not { } govde ||
            !GovdeyiCoz<CariHareketIstegi>(govde, out var istek) ||
            !ParaCoz(istek.tutar, out var tutar) ||
            !TuruCoz(istek.turu, out CariHareketTuru turu))
        {
            return HataYaniti.Dogrulama(baglam);
        }

        var tenantBaglami = OturumKimlikDogrulamaIsleyicisi.TenantBaglami(baglam);
        await using var kaynak = await TenantBaglantiAcAsync(tenantBaglami, cozucu, baglam.RequestAborted);
        await using var db = CustomersBaglami(kaynak.Baglanti, tenantBaglami);
        await using var opsDb = OpsBaglami(kaynak.Baglanti, tenantBaglami);
        await using var cariDb = CariBaglami(kaynak.Baglanti, tenantBaglami);

        var musteri = await AktifMusteriAsync(db, musteriId, baglam.RequestAborted);
        if (musteri is null)
        {
            return HataYaniti.Bulunamadi(baglam);
        }

        var simdi = saat.GetUtcNow();
        var sart = await cariDb.MusteriKrediSartlari
            .SingleOrDefaultAsync(s => s.MusteriId == musteriId, baglam.RequestAborted);

        CariHareket hareket;
        try
        {
            hareket = CariHareket.Olustur(
                musteri.IsletmeId, musteriId, turu, tutar, istek.belgeNo, istek.aciklama,
                anahtar, simdi, turu == CariHareketTuru.Borc ? sart?.VadeTarihiHesapla(simdi) : null);
        }
        catch (ArgumentException)
        {
            return HataYaniti.Dogrulama(baglam);
        }

        bool AyniKayitMi(CariHareket h) =>
            h.MusteriId == hareket.MusteriId && h.Turu == hareket.Turu &&
            h.Tutar == hareket.Tutar && h.BelgeNo == hareket.BelgeNo &&
            h.Aciklama == hareket.Aciklama;

        // Posting'ler musteri bazinda serilestirilir: idempotency kontrolu ve
        // bakiye/limit degerlendirmesi ile kayit arasinda yarisi engeller
        // (INV-FIN-003). Anahtarin mevcut kaydi, kredi kontrolunden once
        // ele alinir — ayni istegin retry'i limit dolunca asim sayilmaz.
        await using var transaction = await cariDb.Database.BeginTransactionAsync(baglam.RequestAborted);
        await cariDb.Database.ExecuteSqlAsync(
            $"SELECT pg_advisory_xact_lock(20261214, hashtext({musteriId.ToString()}))",
            baglam.RequestAborted);

        var onceki = await OncekiHareketAsync(cariDb, anahtar, baglam.RequestAborted);
        if (onceki is not null)
        {
            return IdempotentSonuc(baglam, onceki, saat, AyniKayitMi);
        }

        // Borc posting'i limit asimina neden oluyorsa ve isletme politikasi
        // yonetici onayi zorluyorsa kayit reddedilir (SOT-ACC-001 + TBP-90).
        if (turu == CariHareketTuru.Borc && sart?.KrediLimiti is not null)
        {
            var yeniBakiye = await AcikBakiyeAsync(cariDb, musteriId, baglam.RequestAborted) + tutar;
            if (sart.KrediDurumunuDegerlendir(yeniBakiye) == KrediDurumu.LimitAsiminda)
            {
                var politika = await opsDb.IsletmeOperasyonAyarlari.AsNoTracking()
                    .Select(a => a.KrediLimitAsimiYoneticiOnayiZorunlu)
                    .SingleOrDefaultAsync(baglam.RequestAborted);
                if (politika)
                {
                    return HataYaniti.Olustur(
                        baglam, StatusCodes.Status409Conflict, "KREDI_LIMIT_ASIMI",
                        "Islem musterinin kredi limitini asiyor; yonetici onayi gerekli.");
                }
            }
        }

        cariDb.CariHareketler.Add(hareket);
        try
        {
            await cariDb.SaveChangesAsync(baglam.RequestAborted);
        }
        catch (DbUpdateException ex) when (TekilIhlaliMi(ex, "ux_cari_idempotency"))
        {
            await transaction.RollbackAsync(baglam.RequestAborted);
            return IdempotentSonuc(
                baglam, await OncekiHareketAsync(cariDb, anahtar, baglam.RequestAborted),
                saat, AyniKayitMi);
        }

        await transaction.CommitAsync(baglam.RequestAborted);
        return Results.Json(
            HareketYanit(hareket, DateOnly.FromDateTime(simdi.UtcDateTime)),
            statusCode: StatusCodes.Status201Created);
    }

    private static async Task<IResult> TersKayitAsync(
        HttpContext baglam, TenantBaglantiCozucusu cozucu, TimeProvider saat,
        Guid musteriId, Guid hareketId)
    {
        if (!IdempotencyAnahtariOku(baglam, out var anahtar))
        {
            return HataYaniti.Dogrulama(baglam);
        }

        var tenantBaglami = OturumKimlikDogrulamaIsleyicisi.TenantBaglami(baglam);
        await using var kaynak = await TenantBaglantiAcAsync(tenantBaglami, cozucu, baglam.RequestAborted);
        await using var db = CustomersBaglami(kaynak.Baglanti, tenantBaglami);
        await using var cariDb = CariBaglami(kaynak.Baglanti, tenantBaglami);

        if (!await MusteriVarMiAsync(db, musteriId, baglam.RequestAborted))
        {
            return HataYaniti.Bulunamadi(baglam);
        }

        var orijinal = await cariDb.CariHareketler
            .SingleOrDefaultAsync(h => h.Id == hareketId && h.MusteriId == musteriId, baglam.RequestAborted);
        if (orijinal is null)
        {
            return HataYaniti.Bulunamadi(baglam);
        }

        CariHareket ters;
        try
        {
            ters = CariHareket.TersKayitOlustur(orijinal, anahtar, saat.GetUtcNow());
        }
        catch (InvalidOperationException)
        {
            return HataYaniti.Olustur(
                baglam, StatusCodes.Status409Conflict, "CARI_TERS_KAYIT_TERSLENEMEZ",
                "Bir ters kayit tekrar terslenemez.");
        }
        catch (ArgumentException)
        {
            return HataYaniti.Dogrulama(baglam);
        }

        cariDb.CariHareketler.Add(ters);
        try
        {
            await cariDb.SaveChangesAsync(baglam.RequestAborted);
        }
        catch (DbUpdateException ex) when (TekilIhlaliMi(ex, "ux_cari_ters_tek"))
        {
            return HataYaniti.Olustur(
                baglam, StatusCodes.Status409Conflict, "CARI_ZATEN_TERSLENDI",
                "Bu cari hareket icin zaten bir ters kayit yazilmis.");
        }
        catch (DbUpdateException ex) when (TekilIhlaliMi(ex, "ux_cari_idempotency"))
        {
            return IdempotentSonuc(
                baglam, await OncekiHareketAsync(cariDb, anahtar, baglam.RequestAborted),
                saat, h => h.TersKayitId == orijinal.Id);
        }

        return Results.Json(
            HareketYanit(ters, DateOnly.FromDateTime(saat.GetUtcNow().UtcDateTime)),
            statusCode: StatusCodes.Status201Created);
    }

    private static async Task<IResult> KrediSartiKurAsync(
        HttpContext baglam, TenantBaglantiCozucusu cozucu, TimeProvider saat, Guid musteriId)
    {
        if (await IstekGovdesiOkuAsync(baglam) is not { } govde ||
            !GovdeyiCoz<KrediSartiIstegi>(govde, out var istek) ||
            (istek.krediLimiti is not null && !ParaCoz(istek.krediLimiti, out _)))
        {
            return HataYaniti.Dogrulama(baglam);
        }

        var tenantBaglami = OturumKimlikDogrulamaIsleyicisi.TenantBaglami(baglam);
        await using var kaynak = await TenantBaglantiAcAsync(tenantBaglami, cozucu, baglam.RequestAborted);
        await using var db = CustomersBaglami(kaynak.Baglanti, tenantBaglami);
        await using var cariDb = CariBaglami(kaynak.Baglanti, tenantBaglami);

        var musteri = await AktifMusteriAsync(db, musteriId, baglam.RequestAborted);
        if (musteri is null)
        {
            return HataYaniti.Bulunamadi(baglam);
        }

        var simdi = saat.GetUtcNow();
        var sart = await cariDb.MusteriKrediSartlari
            .SingleOrDefaultAsync(s => s.MusteriId == musteriId, baglam.RequestAborted);
        try
        {
            if (sart is null)
            {
                sart = MusteriKrediSarti.Olustur(
                    musteri.IsletmeId, musteriId,
                    istek.krediLimiti is null ? null : ParaDeger(istek.krediLimiti),
                    istek.vadeGunu, simdi);
                cariDb.MusteriKrediSartlari.Add(sart);
            }
            else
            {
                sart.Guncelle(
                    istek.krediLimiti is null ? null : ParaDeger(istek.krediLimiti),
                    istek.vadeGunu, simdi);
            }
        }
        catch (ArgumentException)
        {
            return HataYaniti.Dogrulama(baglam);
        }

        await cariDb.SaveChangesAsync(baglam.RequestAborted);
        return Results.Json(new
        {
            sart.MusteriId,
            krediLimiti = sart.KrediLimiti is { } l ? ParaYanit(l) : null,
            sart.VadeGunu,
        });
    }

    // ---------------- yardimcilar ----------------

    // Oturum token'indan gelen dogrulanmis baglamla tenant veritabanina baglanir;
    // kiralama ve baglanti request sonunda birlikte iade edilir.
    private static async Task<TenantKaynak> TenantBaglantiAcAsync(
        DogrulanmisTenantBaglami tenantBaglami,
        TenantBaglantiCozucusu cozucu,
        CancellationToken iptal)
    {
        var kiralama = await cozucu.CozAsync(tenantBaglami, iptal);
        try
        {
            var baglanti = await kiralama.OpenConnectionAsync(iptal);
            return new TenantKaynak(kiralama, baglanti);
        }
        catch
        {
            await kiralama.DisposeAsync();
            throw;
        }
    }

    private static CustomersTenantVeritabaniBaglami CustomersBaglami(
        NpgsqlConnection baglanti, DogrulanmisTenantBaglami tenantBaglami) =>
        new(new DbContextOptionsBuilder<CustomersTenantVeritabaniBaglami>()
            .UseNpgsql(baglanti).Options, tenantBaglami);

    private static TenantOperationsTenantVeritabaniBaglami OpsBaglami(
        NpgsqlConnection baglanti, DogrulanmisTenantBaglami tenantBaglami) =>
        new(new DbContextOptionsBuilder<TenantOperationsTenantVeritabaniBaglami>()
            .UseNpgsql(baglanti).Options, tenantBaglami);

    private static AccountingTenantVeritabaniBaglami CariBaglami(
        NpgsqlConnection baglanti, DogrulanmisTenantBaglami tenantBaglami) =>
        new(new DbContextOptionsBuilder<AccountingTenantVeritabaniBaglami>()
            .UseNpgsql(baglanti).Options, tenantBaglami);

    private static async Task<Musteri?> AktifMusteriAsync(
        CustomersTenantVeritabaniBaglami db, Guid musteriId, CancellationToken iptal) =>
        await db.Musteriler
            .SingleOrDefaultAsync(m => m.Id == musteriId && m.PasiflestirmeZamani == null, iptal);

    private static async Task<bool> MusteriVarMiAsync(
        CustomersTenantVeritabaniBaglami db, Guid musteriId, CancellationToken iptal) =>
        await db.Musteriler.AnyAsync(m => m.Id == musteriId, iptal);

    private static async Task<decimal> AcikBakiyeAsync(
        AccountingTenantVeritabaniBaglami db, Guid musteriId, CancellationToken iptal) =>
        await db.CariHareketler
            .Where(h => h.MusteriId == musteriId)
            .SumAsync(
                h => h.Turu == CariHareketTuru.Borc ? h.Tutar : -h.Tutar, iptal);

    private static async Task<byte[]?> IstekGovdesiOkuAsync(HttpContext baglam)
    {
        if (!baglam.Request.HasJsonContentType() || baglam.Request.ContentLength > AzamiGovdeBayti)
        {
            return null;
        }

        var tampon = new byte[AzamiGovdeBayti + 1];
        var okunan = await baglam.Request.Body.ReadAtLeastAsync(
            tampon, tampon.Length, throwOnEndOfStream: false, baglam.RequestAborted);
        return okunan > AzamiGovdeBayti ? null : tampon.AsSpan(0, okunan).ToArray();
    }

    private static bool GovdeyiCoz<T>(byte[] govde, out T istek) where T : class
    {
        try
        {
            istek = JsonSerializer.Deserialize<T>(govde, IstekSecenekleri)!;
            return istek is not null;
        }
        catch (JsonException)
        {
            istek = null!;
            return false;
        }
        catch (NotSupportedException)
        {
            istek = null!;
            return false;
        }
    }

    private static bool IdempotencyAnahtariOku(HttpContext baglam, out string anahtar)
    {
        anahtar = baglam.Request.Headers["Idempotency-Key"].ToString().Trim();
        return anahtar.Length is >= 1 and <= IdempotencyAnahtariAzamiUzunlugu;
    }

    private static Task<CariHareket?> OncekiHareketAsync(
        AccountingTenantVeritabaniBaglami cariDb, string anahtar, CancellationToken iptal) =>
        cariDb.CariHareketler
            .Where(h => h.IdempotencyAnahtari == anahtar)
            .OrderBy(h => h.KayitZamani)
            .FirstOrDefaultAsync(iptal);

    // Ayni key ile yeniden deneme: ayni mantiksal kayit tek sonuctur (200);
    // ayni key ile farkli payload kararli conflict'tir (409 IDEMPOTENCY_CONFLICT).
    private static IResult IdempotentSonuc(
        HttpContext baglam,
        CariHareket? onceki,
        TimeProvider saat,
        Func<CariHareket, bool> ayniKayitMi)
    {
        if (onceki is not null && ayniKayitMi(onceki))
        {
            var bugun = DateOnly.FromDateTime(saat.GetUtcNow().UtcDateTime);
            return Results.Json(HareketYanit(onceki, bugun));
        }

        return HataYaniti.Olustur(
            baglam, StatusCodes.Status409Conflict, "IDEMPOTENCY_CONFLICT",
            "Ayni idempotency anahtari farkli bir istekle kullanilmis.");
    }

    private static bool TekilIhlaliMi(DbUpdateException ex, string kisitAdi) =>
        ex.InnerException is PostgresException pg &&
        pg.SqlState == PostgresErrorCodes.UniqueViolation &&
        pg.ConstraintName == kisitAdi;

    // Domain kuraliyla ayni kanoniklestirme: yalniz rakamlar kalir.
    private static bool TelefonKanoniklestir(string telefon, out string kanonik)
    {
        kanonik = new string(telefon.Where(char.IsAsciiDigit).ToArray());
        return kanonik.Length is >= Musteri.TelefonAsgariUzunlugu
            and <= Musteri.TelefonAzamiUzunlugu;
    }

    private static bool ParaCoz(ParaTutari? para, out decimal tutar)
    {
        tutar = 0;
        return para?.paraBirimi == TekParaBirimi &&
            decimal.TryParse(para.tutar, NumberStyles.Number, CultureInfo.InvariantCulture, out tutar);
    }

    private static decimal ParaDeger(ParaTutari para) =>
        decimal.Parse(para.tutar!, NumberStyles.Number, CultureInfo.InvariantCulture);

    private static bool TuruCoz(string? deger, out MusteriTuru turu) =>
        Enum.TryParse(deger, ignoreCase: true, out turu) && Enum.IsDefined(turu);

    private static bool TuruCoz(string? deger, out CariHareketTuru turu) =>
        Enum.TryParse(deger, ignoreCase: true, out turu) && Enum.IsDefined(turu);

    private static MusteriTuru ParseTuru(string deger) =>
        Enum.Parse<MusteriTuru>(deger, ignoreCase: true);

    private static string KrediDurumuAdi(KrediDurumu durum) => durum switch
    {
        KrediDurumu.LimitDahilinde => "LIMIT_DAHILINDE",
        KrediDurumu.LimitAsiminda => "LIMIT_ASIMINDA",
        _ => "LIMIT_TANIMLI_DEGIL",
    };

    private static string VadeAsimDilimiAdi(VadeAsimDilimi dilim) => dilim switch
    {
        VadeAsimDilimi.Gecikme1Ve30 => "GECIKME_1_30",
        VadeAsimDilimi.Gecikme31Ve60 => "GECIKME_31_60",
        VadeAsimDilimi.Gecikme61Ve90 => "GECIKME_61_90",
        VadeAsimDilimi.Gecikme90Uzeri => "GECIKME_90_UZERI",
        _ => "VADESI_GELMEMIS",
    };

    private static object Sayfalama(int page, int pageSize, int toplam) => new
    {
        page,
        pageSize,
        totalItems = toplam,
        totalPages = (toplam + pageSize - 1) / pageSize,
    };

    private static object ParaYanit(decimal tutar) => new
    {
        tutar = tutar.ToString("0.00", CultureInfo.InvariantCulture),
        paraBirimi = TekParaBirimi,
    };

    private static object MusteriYanit(Musteri m) => new
    {
        musteriId = m.Id,
        turu = m.Turu.ToString().ToUpperInvariant(),
        ad = m.Ad,
        telefon = m.Telefon,
        vergiNumarasi = m.VergiNumarasi,
        aktifMi = m.AktifMi,
        version = m.Versiyon,
    };

    private static object AdresYanit(MusteriAdresi a) => new
    {
        adresId = a.Id,
        musteriId = a.MusteriId,
        baslik = a.Baslik,
        mahalle = a.Mahalle,
        adresSatiri = a.AdresSatiri,
        ilce = a.Ilce,
        il = a.Il,
        teslimatNotu = a.TeslimatNotu,
        birincilMi = a.BirincilMi,
    };

    private static object HareketYanit(CariHareket h, DateOnly bugun) => new
    {
        hareketId = h.Id,
        musteriId = h.MusteriId,
        turu = h.Turu.ToString().ToUpperInvariant(),
        tutar = ParaYanit(h.Tutar),
        belgeNo = h.BelgeNo,
        aciklama = h.Aciklama,
        vadeTarihi = h.VadeTarihi,
        vadeAsimDilimi = h.VadeTarihi is { } vade ? VadeAsimDilimiAdi(VadeAsimi.Dilim(vade, bugun)) : null,
        tersKayitId = h.TersKayitId,
        kayitZamaniUtc = h.KayitZamani,
    };

    private sealed class TenantKaynak(
        TenantVeritabaniDataSourceKiralama kiralama, NpgsqlConnection baglanti) : IAsyncDisposable
    {
        public NpgsqlConnection Baglanti { get; } = baglanti;

        public async ValueTask DisposeAsync()
        {
            await Baglanti.DisposeAsync();
            await kiralama.DisposeAsync();
        }
    }

    // Contract'taki required/optional ayrimi: default'suz ctor parametreleri
    // RespectRequiredConstructorParameters altinda JSON'da zorunlu tutulur.
    private sealed record MusteriOlusturmaIstegi(
        string? turu, string? ad, string? telefon, string? vergiNumarasi = null);

    private sealed record MusteriGuncellemeIstegi(
        int? version, string? turu = null, string? ad = null,
        string? telefon = null, string? vergiNumarasi = null);

    private sealed record MusteriPasiflestirmeIstegi(int? version);

    private sealed record AdresOlusturmaIstegi(
        string? baslik, string? adresSatiri, string? mahalle = null,
        string? ilce = null, string? il = null, string? teslimatNotu = null,
        bool? birincilMi = null);

    private sealed record ParaTutari(string? tutar, string? paraBirimi);

    private sealed record CariHareketIstegi(
        string? turu, ParaTutari? tutar, string? belgeNo = null, string? aciklama = null);

    private sealed record KrediSartiIstegi(ParaTutari? krediLimiti, int? vadeGunu);
}
