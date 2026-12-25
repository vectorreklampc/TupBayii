using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TupBayiProje.Moduller.Accounting.Altyapi;
using TupBayiProje.Moduller.Cylinders.Altyapi;
using TupBayiProje.Moduller.Inventory.Altyapi;
using TupBayiProje.Moduller.Sales.Altyapi;
using TupBayiProje.Moduller.Sales.Domain;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;
using TupBayiProje.Moduller.TenantOperations.Altyapi;
using static TupBayiProje.Api.TenantUcYardimcilari;

namespace TupBayiProje.Api;

// TBP-126 / contracts/openapi.json satislar yollari: POS yazma yuzeyi.
// Tum uclar TenantOturumu politikasi ister; tenant DB
// DogrulanmisTenantBaglami'ndan cozulur (INV-TEN). SatisServisi'nin conn+tx
// sahip-cagri modeli korunur — uclar yalniz baglam cozumleme, girdi
// dogrulama ve hata kodu eslemesi yapar; business kural servistedir.
internal static class SatisUclari
{
    internal const int AzamiGovdeBayti = 16 * 1024;

    private const int VarsayilanSayfaBoyutu = 20;
    private const int AzamiSayfaBoyutu = 100;

    private static readonly Regex KararliKod = new(@"^[A-Z][A-Z0-9_]*", RegexOptions.Compiled);

    public static void MapSatisUclari(this IEndpointRouteBuilder uclar)
    {
        var grup = uclar.MapGroup("/api/v1/satislar")
            .RequireAuthorization(OturumKimlikDogrulamaIsleyicisi.TenantOturumuPolitikasi);

        grup.MapGet(string.Empty, ListeleAsync);
        grup.MapPost(string.Empty, OlusturAsync);
        grup.MapGet("/{satisId:guid}", DetayAsync);
        grup.MapPost("/{satisId:guid}/tamamla", TaslagiTamamlaAsync);
        grup.MapPost("/{satisId:guid}/iptal", IptalAsync);
        grup.MapPost("/{satisId:guid}/ters", TersAsync);
    }

    // listSales: taslak devam ettirme ve gun sonu kontrol listesi.
    private static async Task<IResult> ListeleAsync(
        HttpContext baglam,
        TenantBaglantiCozucusu cozucu,
        string? durum,
        int page = 1,
        int pageSize = VarsayilanSayfaBoyutu)
    {
        if (page < 1 || pageSize is < 1 or > AzamiSayfaBoyutu ||
            (page - 1L) * pageSize > int.MaxValue ||
            (durum is not null && !DurumCoz(durum, out _)))
        {
            return HataYaniti.Dogrulama(baglam);
        }

        var tenantBaglami = OturumKimlikDogrulamaIsleyicisi.TenantBaglami(baglam);
        await using var kaynak = await TenantBaglantiAcAsync(tenantBaglami, cozucu, baglam.RequestAborted);
        await using var opsDb = OpsBaglami(kaynak.Baglanti, tenantBaglami);
        await using var db = SatisBaglami(kaynak.Baglanti, tenantBaglami);

        var isletmeId = await IsletmeIdAsync(opsDb, baglam.RequestAborted);
        var sorgu = db.Satislar.AsNoTracking()
            .Include(satis => satis.Kalemler)
            .Include(satis => satis.Odemeler)
            .Where(satis => satis.IsletmeId == isletmeId);
        if (durum is not null)
        {
            DurumCoz(durum, out SatisDurumu filtre);
            sorgu = sorgu.Where(satis => satis.Durum == filtre);
        }

        var toplam = await sorgu.CountAsync(baglam.RequestAborted);
        var kayitlar = await sorgu
            .OrderByDescending(satis => satis.OlusturmaZamani)
            .ThenByDescending(satis => satis.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(baglam.RequestAborted);

        baglam.Response.Headers.CacheControl = "no-store";
        return Results.Json(new
        {
            data = kayitlar.Select(SatisYanit),
            pagination = Sayfalama(page, pageSize, toplam),
        });
    }

    // completeSale: taslak=true -> yalniz Taslak kaydi; aksi halde tek
    // atomik islemde Tamamlandi (sozlesme 2.3).
    private static async Task<IResult> OlusturAsync(
        HttpContext baglam, TenantBaglantiCozucusu cozucu, TimeProvider saat)
    {
        if (!IdempotencyAnahtariOku(baglam, out var anahtar) ||
            await IstekGovdesiOkuAsync(baglam, AzamiGovdeBayti) is not { } govde ||
            !GovdeyiCoz<SatisYazmaIstegi>(govde, out var istek) ||
            !GirdileriCoz(istek, out var kalemler, out var odemeler) ||
            !IndirimCoz(istek, out var indirimTutari) ||
            (istek.taslak != true &&
             (!LokasyonlarGecerliMi(istek.aracLokasyonId, istek.musteriLokasyonId) || odemeler.Count == 0 ||
              (odemeler.Any(o => o.Turu != OdemeTuru.Cari) &&
               (istek.kasaId is null || istek.subeId is null)))))
        {
            return HataYaniti.Dogrulama(baglam);
        }

        var tenantBaglami = OturumKimlikDogrulamaIsleyicisi.TenantBaglami(baglam);
        await using var kaynak = await TenantBaglantiAcAsync(tenantBaglami, cozucu, baglam.RequestAborted);
        await using var opsDb = OpsBaglami(kaynak.Baglanti, tenantBaglami);
        await using var db = SatisBaglami(kaynak.Baglanti, tenantBaglami);

        var isletmeId = await IsletmeIdAsync(opsDb, baglam.RequestAborted);
        var servis = ServisOlustur(db, tenantBaglami);
        try
        {
            var satis = istek.taslak == true
                ? await servis.TaslakOlusturAsync(
                    isletmeId, istek.musteriId, kalemler, odemeler, anahtar,
                    saat.GetUtcNow(), indirimTutari, istek.indirimGerekcesi,
                    istek.fiyatOnayKullaniciId, baglam.RequestAborted)
                : await servis.TamamlaAsync(
                    isletmeId, istek.musteriId, kalemler, odemeler,
                    istek.aracLokasyonId!.Value, istek.musteriLokasyonId!.Value, anahtar,
                    saat.GetUtcNow(), indirimTutari, istek.indirimGerekcesi,
                    istek.fiyatOnayKullaniciId, istek.kasaId, istek.subeId,
                    baglam.RequestAborted);
            return Results.Json(SatisYanit(satis), statusCode: StatusCodes.Status201Created);
        }
        catch (DbUpdateException hata) when (SayisalSinirAsimiMi(hata))
        {
            return SayisalSinirYaniti(baglam);
        }
        catch (Exception hata) when (SatisHatasi(hata, out var kod, out var durumKodu))
        {
            return HataYaniti.Olustur(baglam, durumKodu, kod, IstemciMesaji(kod));
        }
    }

    // getSale
    private static async Task<IResult> DetayAsync(
        HttpContext baglam, TenantBaglantiCozucusu cozucu, Guid satisId)
    {
        var tenantBaglami = OturumKimlikDogrulamaIsleyicisi.TenantBaglami(baglam);
        await using var kaynak = await TenantBaglantiAcAsync(tenantBaglami, cozucu, baglam.RequestAborted);
        await using var opsDb = OpsBaglami(kaynak.Baglanti, tenantBaglami);
        await using var db = SatisBaglami(kaynak.Baglanti, tenantBaglami);

        var isletmeId = await IsletmeIdAsync(opsDb, baglam.RequestAborted);
        var satis = await db.Satislar.AsNoTracking()
            .Include(satis => satis.Kalemler)
            .Include(satis => satis.Odemeler)
            .SingleOrDefaultAsync(
                satis => satis.Id == satisId && satis.IsletmeId == isletmeId,
                baglam.RequestAborted);
        if (satis is null)
        {
            return HataYaniti.Bulunamadi(baglam);
        }

        baglam.Response.Headers.CacheControl = "no-store";
        return Results.Json(SatisYanit(satis));
    }

    // completeDraftSale: kayitli taslagin orchestration'i.
    private static async Task<IResult> TaslagiTamamlaAsync(
        HttpContext baglam, TenantBaglantiCozucusu cozucu, TimeProvider saat, Guid satisId)
    {
        if (!IdempotencyAnahtariOku(baglam, out _) ||
            await IstekGovdesiOkuAsync(baglam, AzamiGovdeBayti) is not { } govde ||
            !GovdeyiCoz<SatisTaslakTamamlamaIstegi>(govde, out var istek) ||
            !LokasyonlarGecerliMi(istek.aracLokasyonId, istek.musteriLokasyonId) ||
            istek.fiyatOnayKullaniciId == Guid.Empty ||
            !IndirimCoz(istek, out var indirimTutari))
        {
            return HataYaniti.Dogrulama(baglam);
        }

        var tenantBaglami = OturumKimlikDogrulamaIsleyicisi.TenantBaglami(baglam);
        await using var kaynak = await TenantBaglantiAcAsync(tenantBaglami, cozucu, baglam.RequestAborted);
        await using var db = SatisBaglami(kaynak.Baglanti, tenantBaglami);

        var servis = ServisOlustur(db, tenantBaglami);
        try
        {
            var satis = await servis.TaslagiTamamlaAsync(
                satisId, istek.aracLokasyonId!.Value, istek.musteriLokasyonId!.Value,
                saat.GetUtcNow(), indirimTutari, istek.indirimGerekcesi,
                istek.fiyatOnayKullaniciId, istek.kasaId, istek.subeId,
                baglam.RequestAborted);
            return Results.Json(SatisYanit(satis));
        }
        catch (DbUpdateException hata) when (SayisalSinirAsimiMi(hata))
        {
            return SayisalSinirYaniti(baglam);
        }
        catch (Exception hata) when (SatisHatasi(hata, out var kod, out var durumKodu))
        {
            return HataYaniti.Olustur(baglam, durumKodu, kod, IstemciMesaji(kod));
        }
    }

    // cancelSale: Tamamlandi etkileri ters kayitlarla geri alinir; Iptal
    // replay'i ayni kaydi dondurur. Govde istege baglidir.
    private static async Task<IResult> IptalAsync(
        HttpContext baglam, TenantBaglantiCozucusu cozucu, TimeProvider saat, Guid satisId)
    {
        if (!IdempotencyAnahtariOku(baglam, out _) || !await OpsiyonelGovdeAsync(baglam))
        {
            return HataYaniti.Dogrulama(baglam);
        }

        var tenantBaglami = OturumKimlikDogrulamaIsleyicisi.TenantBaglami(baglam);
        await using var kaynak = await TenantBaglantiAcAsync(tenantBaglami, cozucu, baglam.RequestAborted);
        await using var db = SatisBaglami(kaynak.Baglanti, tenantBaglami);

        var servis = ServisOlustur(db, tenantBaglami);
        try
        {
            var satis = await servis.IptalEtAsync(satisId, saat.GetUtcNow(), baglam.RequestAborted);
            return Results.Json(SatisYanit(satis));
        }
        catch (Exception hata) when (SatisHatasi(hata, out var kod, out var durumKodu))
        {
            return HataYaniti.Olustur(baglam, durumKodu, kod, IstemciMesaji(kod));
        }
    }

    // reverseSale: reversal belgesi; 'satis-ters:{id}' dogal anahtari
    // sunucuda turetilir (tekrar cagri replay).
    private static async Task<IResult> TersAsync(
        HttpContext baglam, TenantBaglantiCozucusu cozucu, TimeProvider saat, Guid satisId)
    {
        if (!IdempotencyAnahtariOku(baglam, out _))
        {
            return HataYaniti.Dogrulama(baglam);
        }

        SatisTersIstegi? istek = null;
        if (baglam.Request.ContentLength is > 0 &&
            (await IstekGovdesiOkuAsync(baglam, AzamiGovdeBayti) is not { } govde ||
             !GovdeyiCoz<SatisTersIstegi>(govde, out istek)))
        {
            return HataYaniti.Dogrulama(baglam);
        }

        var tenantBaglami = OturumKimlikDogrulamaIsleyicisi.TenantBaglami(baglam);
        await using var kaynak = await TenantBaglantiAcAsync(tenantBaglami, cozucu, baglam.RequestAborted);
        await using var opsDb = OpsBaglami(kaynak.Baglanti, tenantBaglami);
        await using var db = SatisBaglami(kaynak.Baglanti, tenantBaglami);

        var isletmeId = await IsletmeIdAsync(opsDb, baglam.RequestAborted);
        var servis = ServisOlustur(db, tenantBaglami);
        try
        {
            var satis = await servis.TersSatisOlusturAsync(
                isletmeId, satisId, saat.GetUtcNow(), istek?.fiyatOnayKullaniciId,
                baglam.RequestAborted);
            return Results.Json(SatisYanit(satis), statusCode: StatusCodes.Status201Created);
        }
        catch (Exception hata) when (SatisHatasi(hata, out var kod, out var durumKodu))
        {
            return HataYaniti.Olustur(baglam, durumKodu, kod, IstemciMesaji(kod));
        }
    }

    // ---------------- yardimcilar ----------------

    private static SalesTenantVeritabaniBaglami SatisBaglami(
        NpgsqlConnection baglanti, DogrulanmisTenantBaglami tenantBaglami) =>
        new(new DbContextOptionsBuilder<SalesTenantVeritabaniBaglami>()
            .UseNpgsql(baglanti).Options, tenantBaglami);

    private static SatisServisi ServisOlustur(
        SalesTenantVeritabaniBaglami db, DogrulanmisTenantBaglami tenantBaglami) =>
        new(db,
            new StokHareketSozlesmeUyarlayici(tenantBaglami),
            new BelgeNumaraSozlesmeUyarlayici(),
            new CariSatisPostingSozlesmeUyarlayici(tenantBaglami),
            new MusteriEmanetSozlesmeUyarlayici(tenantBaglami),
            new DegisimPolitikasiSozlesmeUyarlayici(tenantBaglami),
            new KasaHareketSozlesmeUyarlayici(tenantBaglami));

    private static async Task<bool> OpsiyonelGovdeAsync(HttpContext baglam) =>
        baglam.Request.ContentLength is null or 0 ||
        await IstekGovdesiOkuAsync(baglam, AzamiGovdeBayti) is { } govde &&
        GovdeyiCoz<SatisIptalIstegi>(govde, out _);

    private static bool DurumCoz(string deger, out SatisDurumu durum) =>
        Enum.TryParse(deger, ignoreCase: true, out durum) && Enum.IsDefined(durum);

    private static bool GirdileriCoz(
        SatisYazmaIstegi istek,
        out List<SatisServisi.SatisKalemiGirdisi> kalemler,
        out List<SatisServisi.SatisOdemeGirdisi> odemeler)
    {
        kalemler = [];
        odemeler = [];
        if (istek.musteriId == Guid.Empty || istek.fiyatOnayKullaniciId == Guid.Empty ||
            istek.kalemler is not { Count: >= 1 } girilenler)
        {
            return false;
        }

        // Tutar isareti ve kimlik alanlari burada denetlenir: domain'in ayni
        // kurallari kodsuz ArgumentException atar ve SatisHatasi kodsuz
        // hatayi ic hata sayar.
        foreach (var kalem in girilenler)
        {
            if (kalem is null ||
                kalem.tupTuruId is not { } tupTuruId || tupTuruId == Guid.Empty ||
                kalem.miktar is not >= 1 ||
                !ParaCoz(kalem.birimFiyat, out var birimFiyat) || birimFiyat < 0 ||
                kalem.bosIadeMiktari is < 0 || kalem.bosIadeMiktari > kalem.miktar ||
                kalem.iadeTupTuruId is { } iadeTupTuruId &&
                    (iadeTupTuruId == Guid.Empty || kalem.bosIadeMiktari is null or 0) ||
                kalem.listeBirimFiyati is not null &&
                    (!ParaCoz(kalem.listeBirimFiyati, out var liste) || liste < 0) ||
                kalem.depozitoBirimTutari is not null &&
                    (!ParaCoz(kalem.depozitoBirimTutari, out var depozito) || depozito < 0))
            {
                return false;
            }

            kalemler.Add(new SatisServisi.SatisKalemiGirdisi(
                tupTuruId,
                kalem.miktar.Value,
                birimFiyat,
                kalem.bosIadeMiktari ?? 0,
                kalem.depozitoBirimTutari is { } d ? ParaDeger(d) : 0m,
                kalem.iadeTupTuruId,
                kalem.listeBirimFiyati is { } l ? ParaDeger(l) : null));
        }

        if (istek.odemeler is not null)
        {
            foreach (var odeme in istek.odemeler)
            {
                if (odeme is null ||
                    !Enum.TryParse(odeme.odemeTuru, ignoreCase: true, out OdemeTuru turu) ||
                    !Enum.IsDefined(turu) ||
                    !ParaCoz(odeme.tutar, out var tutar) || tutar <= 0)
                {
                    return false;
                }

                odemeler.Add(new SatisServisi.SatisOdemeGirdisi(turu, tutar));
            }
        }

        return true;
    }

    // Stok teslimi iki ayri lokasyon ister. Taslak lokasyonu kullanmadigi
    // icin orada denetlenmez.
    private static bool LokasyonlarGecerliMi(Guid? aracLokasyonId, Guid? musteriLokasyonId) =>
        aracLokasyonId is { } arac && musteriLokasyonId is { } musteri &&
        arac != Guid.Empty && musteri != Guid.Empty && arac != musteri;

    private static bool IndirimCoz(SatisYazmaIstegi istek, out decimal indirimTutari)
    {
        indirimTutari = 0;
        if (istek.indirimTutari is null)
        {
            return true;
        }

        return ParaCoz(istek.indirimTutari, out indirimTutari) &&
            IndirimGecerliMi(indirimTutari, istek.indirimGerekcesi);
    }

    private static bool IndirimCoz(SatisTaslakTamamlamaIstegi istek, out decimal? indirimTutari)
    {
        indirimTutari = null;
        if (istek.indirimTutari is null)
        {
            return true;
        }

        var ok = ParaCoz(istek.indirimTutari, out var tutar) &&
            IndirimGecerliMi(tutar, istek.indirimGerekcesi);
        indirimTutari = ok ? tutar : null;
        return ok;
    }

    // Satis.IndirimYaz kurali: pozitif indirim gerekce ister, sifir indirim
    // gerekceyi yok sayar. Sozlesme bunu yalniz completeSale'de yazar.
    private static bool IndirimGecerliMi(decimal tutar, string? gerekce) =>
        tutar == 0 ||
        (tutar > 0 && gerekce?.Trim().Length is >= 1 and <= Satis.IndirimGerekcesiAzamiUzunlugu);

    // Servis/domain katmaninin kararli "KOD: mesaj" on ekli hatalarini
    // HTTP durumuna esler; kodu olmayan hatalar 500'e duser.
    private static bool SatisHatasi(Exception hata, out string kod, out int durumKodu)
    {
        var mesaj = hata switch
        {
            InvalidOperationException or ArgumentException => hata.Message,
            DbUpdateException { InnerException: PostgresException { SqlState: "P0001" } pg } =>
                pg.MessageText,
            DbUpdateException
            {
                InnerException: PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation } fk
            } => ReferansHatasi(fk.ConstraintName),
            _ => null,
        };
        if (mesaj is null || !KodCoz(mesaj, out kod))
        {
            if (hata is DbUpdateException { InnerException: PostgresException { SqlState: "23514" } ck } &&
                ck.ConstraintName == "ck_bakiye_miktar")
            {
                kod = "STOK_YETERSIZ";
                durumKodu = StatusCodes.Status422UnprocessableEntity;
                return true;
            }

            kod = string.Empty;
            durumKodu = 0;
            return false;
        }

        durumKodu = kod switch
        {
            "SATIS_YOK" => StatusCodes.Status404NotFound,
            "SATIS_DURUM" or "SATIS_IDEMPOTENCY_CONFLICT" or "KREDI_LIMIT_ASIMI" =>
                StatusCodes.Status409Conflict,
            _ => StatusCodes.Status422UnprocessableEntity,
        };
        return true;
    }

    // Yalniz istemcinin govdede verdigi kimliklerin referanslari istemci
    // hatasidir; baska bir FK ihlali ic hatadir ve 500 kalir.
    private static string? ReferansHatasi(string? kisitAdi) => kisitAdi switch
    {
        "fk_skalem_iade_tup_turu" => "SATIS_DEGISIM: iade tup turu bulunamadi.",
        "fk_skalem_tup_turu" => "SATIS_KALEM: tup turu bulunamadi.",
        "fk_satis_musteri" => "SATIS_CARI: musteri bulunamadi.",
        _ => null,
    };

    private static bool KodCoz(string mesaj, out string kod)
    {
        kod = string.Empty;
        var ayir = mesaj.IndexOf(':');
        if (ayir <= 0)
        {
            return false;
        }

        var aday = mesaj[..ayir];
        if (!KararliKod.IsMatch(aday) || aday != KararliKod.Match(aday).Value)
        {
            return false;
        }

        kod = aday;
        return true;
    }

    private static string IstemciMesaji(string kod) => kod switch
    {
        "SATIS_YOK" => "Satis kaydi bulunamadi.",
        "SATIS_DURUM" => "Satis bu durumda bu isleme izin vermiyor.",
        "SATIS_IDEMPOTENCY_CONFLICT" => "Ayni idempotency anahtari farkli bir istekle kullanilmis.",
        "KREDI_LIMIT_ASIMI" => "Musteri kredi limiti asiliyor.",
        "STOK_YETERSIZ" => "Yeterli stok bakiyesi yok.",
        "CARI_TERS" => "Terslenecek cari kayit bulunamadi.",
        "SATIS_KASA" => "Tahsilat iceren satis icin kasa context'i zorunludur.",
        "KASA_YOK" => "Kasa kaydi bulunamadi.",
        "KASA_UYGUNSUZ" => "Kasa pasif veya sube ile uyumsuz.",
        _ => "Is kurali islemi reddetti.",
    };

    private static object SatisYanit(Satis satis) => new
    {
        satisId = satis.Id,
        satis.BelgeNo,
        durum = satis.Durum.ToString().ToUpperInvariant(),
        satis.MusteriId,
        genelToplam = ParaYanit(satis.GenelToplam),
        indirimTutari = ParaYanit(satis.IndirimTutari),
        satis.IndirimGerekcesi,
        satis.FiyatOnayKullaniciId,
        satis.TersSatisId,
        kalemler = satis.Kalemler.OrderBy(k => k.Sira).Select(KalemYanit).ToArray(),
        odemeler = satis.Odemeler.OrderBy(o => o.Sira).Select(OdemeYanit).ToArray(),
        olusturmaZamaniUtc = satis.OlusturmaZamani,
        tamamlanmaZamaniUtc = satis.TamamlanmaZamani,
        iptalZamaniUtc = satis.IptalZamani,
        tersZamaniUtc = satis.TersZamani,
    };

    private static object KalemYanit(SatisKalemi kalem) => new
    {
        kalem.Sira,
        kalem.TupTuruId,
        kalem.Miktar,
        kalem.BosIadeMiktari,
        kalem.IadeTupTuruId,
        birimFiyat = ParaYanit(kalem.BirimFiyat),
        listeBirimFiyati = kalem.ListeBirimFiyati is { } l ? ParaYanit(l) : null,
        tutar = ParaYanit(kalem.Tutar),
        depozitoBirimTutari = ParaYanit(kalem.DepozitoBirimTutari),
        depozitoTutari = ParaYanit(kalem.DepozitoTutari),
        kalem.IadeMarka,
        kalem.IadeKapasiteKg,
        degisimSonucu = kalem.DegisimSonucu switch
        {
            DegisimIzinSonucu.ImplicitIzin => "IMPLICIT_IZIN",
            DegisimIzinSonucu.KabulIzin => "KABUL_IZIN",
            _ => null,
        },
    };

    private static object OdemeYanit(SatisOdeme odeme) => new
    {
        odeme.Sira,
        odemeTuru = odeme.Turu.ToString().ToUpperInvariant(),
        tutar = ParaYanit(odeme.Tutar),
    };

    // Contract'taki required/optional ayrimi: default'suz ctor parametreleri
    // RespectRequiredConstructorParameters altinda JSON'da zorunlu tutulur.
    private sealed record SatisYazmaIstegi(
        bool? taslak,
        Guid? musteriId,
        Guid? aracLokasyonId,
        Guid? musteriLokasyonId,
        List<SatisKalemiIstegi?>? kalemler,
        List<SatisOdemeIstegi?>? odemeler = null,
        ParaTutari? indirimTutari = null,
        string? indirimGerekcesi = null,
        Guid? fiyatOnayKullaniciId = null,
        Guid? kasaId = null,
        Guid? subeId = null);

    private sealed record SatisKalemiIstegi(
        Guid? tupTuruId,
        int? miktar,
        ParaTutari? birimFiyat,
        int? bosIadeMiktari = null,
        Guid? iadeTupTuruId = null,
        ParaTutari? listeBirimFiyati = null,
        ParaTutari? depozitoBirimTutari = null);

    private sealed record SatisOdemeIstegi(string? odemeTuru, ParaTutari? tutar);

    private sealed record SatisTaslakTamamlamaIstegi(
        Guid? aracLokasyonId,
        Guid? musteriLokasyonId,
        ParaTutari? indirimTutari = null,
        string? indirimGerekcesi = null,
        Guid? fiyatOnayKullaniciId = null,
        Guid? kasaId = null,
        Guid? subeId = null);

    private sealed record SatisIptalIstegi(string? aciklama = null);

    private sealed record SatisTersIstegi(Guid? fiyatOnayKullaniciId = null);
}
