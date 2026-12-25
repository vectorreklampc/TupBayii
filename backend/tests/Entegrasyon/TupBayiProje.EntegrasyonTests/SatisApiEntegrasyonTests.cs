using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using TupBayiProje.Moduller.Accounting.Altyapi;
using TupBayiProje.Moduller.Accounting.Domain;
using TupBayiProje.Moduller.Customers.Altyapi;
using TupBayiProje.Moduller.Customers.Domain;
using TupBayiProje.Moduller.Cylinders.Altyapi;
using TupBayiProje.Moduller.Cylinders.Domain;
using TupBayiProje.Moduller.Cylinders.Sozlesmeler;
using TupBayiProje.Moduller.Identity.Domain;
using TupBayiProje.Moduller.Inventory.Altyapi;
using TupBayiProje.Moduller.Inventory.Domain;
using TupBayiProje.Moduller.Pricing.Altyapi;
using TupBayiProje.Moduller.Sales.Altyapi;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using TupBayiProje.Moduller.Tenancy.Domain;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;
using TupBayiProje.Moduller.Tenancy.Uygulama;
using TupBayiProje.Moduller.TenantOperations.Altyapi;
using TupBayiProje.Moduller.TenantOperations.Domain;
using Xunit;

namespace TupBayiProje.EntegrasyonTests;

// TBP-126 / contracts openapi satislar yollari: SatisUclari gercek tenant
// DB'ye karsi uctan uca dogrulanir (tenant DB cozumu, oturum politikasi,
// SatisServisi orchestration'i ve kararli hata kodlari dahil). Servis
// davranisinin detay kanitlari SatisVeritabaniTests'tedir — burada HTTP
// sinirinin contract dogruluklari olculur.
[Collection(PostgreSqlKoleksiyonu.Ad)]
public sealed class SatisApiEntegrasyonTests(PostgreSqlKonteyneri postgreSql)
{
    private const string Parola = "Guclu-Parola-42!";
    private const string SatislarYolu = "/api/v1/satislar";
    private const string KasalarYolu = "/api/v1/kasalar";
    private const string OperatorOturumYolu = "/api/v1/operator-oturumlar";

    // Sozlesme desenine uyar ama numeric(19,4) sutunlarina sigmaz.
    private const string SinirUstu = "1000000000000000.00";

    private static readonly DateTimeOffset Simdi = new(2026, 12, 19, 9, 0, 0, TimeSpan.Zero);

    private static readonly IReadOnlyList<TenantMigrationAdimi> TumAdimlar =
    [
        .. TenantOperationsMigrationAdimlari.Adimlar,
        .. CustomersMigrationAdimlari.Adimlar,
        .. PricingMigrationAdimlari.Adimlar,
        .. AccountingMigrationAdimlari.Adimlar,
        .. CylindersMigrationAdimlari.Adimlar,
        .. InventoryMigrationAdimlari.Adimlar,
        .. SalesMigrationAdimlari.Adimlar,
    ];

    [Fact]
    public async Task SatisTamamlama_GecerliIstek_201BelgeVeDetayGetirilebilir()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("pos.kasiyer");
        var f = await ortam.SatisFiksturuKurAsync();

        using var yanit = await ortam.IstekAsync(
            HttpMethod.Post, SatislarYolu, belirtec, SatisIstegi(f), "sat-1");
        Assert.Equal(HttpStatusCode.Created, yanit.StatusCode);
        var govde = await GovdeAsync(yanit);
        Assert.Equal("TAMAMLANDI", govde.GetProperty("durum").GetString());
        Assert.StartsWith("SAT-", govde.GetProperty("belgeNo").GetString());
        Assert.Equal("1000.00", govde.GetProperty("genelToplam").GetProperty("tutar").GetString());
        Assert.Equal(f.MusteriId, govde.GetProperty("musteriId").GetGuid());
        var kalem = Assert.Single(govde.GetProperty("kalemler").EnumerateArray());
        Assert.Equal(f.TupTuruId, kalem.GetProperty("tupTuruId").GetGuid());
        Assert.Equal(2, kalem.GetProperty("miktar").GetInt32());
        var odeme = Assert.Single(govde.GetProperty("odemeler").EnumerateArray());
        Assert.Equal("NAKIT", odeme.GetProperty("odemeTuru").GetString());

        var satisId = govde.GetProperty("satisId").GetGuid();
        using var detay = await ortam.IstekAsync(HttpMethod.Get, $"{SatislarYolu}/{satisId}", belirtec);
        Assert.Equal(HttpStatusCode.OK, detay.StatusCode);
        Assert.Equal(satisId, (await GovdeAsync(detay)).GetProperty("satisId").GetGuid());
    }

    [Fact]
    public async Task SatisTamamlama_AyniAnahtarAyniIstek_ReplayVeTekKayit()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("pos.kasiyer");
        var f = await ortam.SatisFiksturuKurAsync();

        using var ilk = await ortam.IstekAsync(
            HttpMethod.Post, SatislarYolu, belirtec, SatisIstegi(f), "sat-replay");
        var ilkId = (await GovdeAsync(ilk)).GetProperty("satisId").GetGuid();

        using var ikinci = await ortam.IstekAsync(
            HttpMethod.Post, SatislarYolu, belirtec, SatisIstegi(f), "sat-replay");
        Assert.Equal(HttpStatusCode.Created, ikinci.StatusCode);
        Assert.Equal(ilkId, (await GovdeAsync(ikinci)).GetProperty("satisId").GetGuid());

        using var liste = await ortam.IstekAsync(HttpMethod.Get, SatislarYolu, belirtec);
        var govde = await GovdeAsync(liste);
        Assert.Equal(1, govde.GetProperty("pagination").GetProperty("totalItems").GetInt32());
    }

    [Fact]
    public async Task SatisTamamlama_AyniAnahtarFarkliIstek_409IdempotencyConflict()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("pos.kasiyer");
        var f = await ortam.SatisFiksturuKurAsync();

        await ortam.IstekAsync(HttpMethod.Post, SatislarYolu, belirtec, SatisIstegi(f), "sat-cakis");
        using var yanit = await ortam.IstekAsync(
            HttpMethod.Post, SatislarYolu, belirtec, SatisIstegi(f, miktar: 3), "sat-cakis");
        await HataDogrulaAsync(yanit, HttpStatusCode.Conflict, "SATIS_IDEMPOTENCY_CONFLICT");
    }

    [Fact]
    public async Task SatisTamamlama_IdempotencyAnahtariYoksa_400()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("pos.kasiyer");
        var f = await ortam.SatisFiksturuKurAsync();

        using var yanit = await ortam.IstekAsync(
            HttpMethod.Post, SatislarYolu, belirtec, SatisIstegi(f));
        await HataDogrulaAsync(yanit, HttpStatusCode.BadRequest, "VALIDATION_FAILED");
    }

    [Fact]
    public async Task SatisTamamlama_YetersizStok_422StokYetersizVeIziYok()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("pos.kasiyer");
        var f = await ortam.SatisFiksturuKurAsync();

        using var yanit = await ortam.IstekAsync(
            HttpMethod.Post, SatislarYolu, belirtec,
            SatisIstegi(f, miktar: 99, odemeTutari: "49500.00"), "sat-stok");
        await HataDogrulaAsync(yanit, HttpStatusCode.UnprocessableEntity, "STOK_YETERSIZ");

        using var liste = await ortam.IstekAsync(HttpMethod.Get, SatislarYolu, belirtec);
        Assert.Equal(0, (await GovdeAsync(liste)).GetProperty("pagination").GetProperty("totalItems").GetInt32());
    }

    [Fact]
    public async Task SatisTamamlama_OdemeToplamiUyusmaz_422SatisOdeme()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("pos.kasiyer");
        var f = await ortam.SatisFiksturuKurAsync();

        using var yanit = await ortam.IstekAsync(
            HttpMethod.Post, SatislarYolu, belirtec,
            SatisIstegi(f, odemeTutari: "500.00"), "sat-odeme");
        await HataDogrulaAsync(yanit, HttpStatusCode.UnprocessableEntity, "SATIS_ODEME");
    }

    [Fact]
    public async Task SatisTamamlama_CariLimitAsimi_409KrediLimitAsimi()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("pos.kasiyer");
        var f = await ortam.SatisFiksturuKurAsync(krediLimiti: 100m);

        using var yanit = await ortam.IstekAsync(
            HttpMethod.Post, SatislarYolu, belirtec,
            SatisIstegi(f, odemeTuru: "CARI"), "sat-kredi");
        await HataDogrulaAsync(yanit, HttpStatusCode.Conflict, "KREDI_LIMIT_ASIMI");
    }

    [Fact]
    public async Task TaslakKaydetTamamla_VeListeFiltresi()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("pos.kasiyer");
        var f = await ortam.SatisFiksturuKurAsync();

        // Taslak: lokasyon/odeme zorunlu degil, stok etkisi yok.
        using var taslak = await ortam.IstekAsync(
            HttpMethod.Post, SatislarYolu, belirtec,
            new
            {
                taslak = true,
                musteriId = f.MusteriId,
                aracLokasyonId = (Guid?)null,
                musteriLokasyonId = (Guid?)null,
                kalemler = new[]
                {
                    new
                    {
                        tupTuruId = f.TupTuruId,
                        miktar = 2,
                        birimFiyat = new { tutar = "500.00", paraBirimi = "TRY" },
                    },
                },
                odemeler = new[]
                {
                    new { odemeTuru = "NAKIT", tutar = new { tutar = "1000.00", paraBirimi = "TRY" } },
                },
            },
            "sat-taslak");
        Assert.Equal(HttpStatusCode.Created, taslak.StatusCode);
        var taslakGovde = await GovdeAsync(taslak);
        Assert.Equal("TASLAK", taslakGovde.GetProperty("durum").GetString());
        Assert.Equal(JsonValueKind.Null, taslakGovde.GetProperty("belgeNo").ValueKind);
        var taslakId = taslakGovde.GetProperty("satisId").GetGuid();

        using var filtreli = await ortam.IstekAsync(
            HttpMethod.Get, $"{SatislarYolu}?durum=TASLAK", belirtec);
        var liste = await GovdeAsync(filtreli);
        Assert.Equal(taslakId, Assert.Single(liste.GetProperty("data").EnumerateArray())
            .GetProperty("satisId").GetGuid());

        // Olusturma ve tamamlanma ani yalniz taslak akisinda ayrisir; saat
        // ilerlemezse iki alanin karismasi gorunmez.
        ortam.Saat.Ilerlet(TimeSpan.FromMinutes(5));
        using var tamamla = await ortam.IstekAsync(
            HttpMethod.Post, $"{SatislarYolu}/{taslakId}/tamamla", belirtec,
            new
            {
                aracLokasyonId = f.AracLokasyonId,
                musteriLokasyonId = f.MusteriLokasyonId,
                kasaId = f.KasaId,
                subeId = f.SubeId
            }, "sat-taslak-tamamla");
        Assert.Equal(HttpStatusCode.OK, tamamla.StatusCode);
        var tamamGovde = await GovdeAsync(tamamla);
        Assert.Equal("TAMAMLANDI", tamamGovde.GetProperty("durum").GetString());
        Assert.StartsWith("SAT-", tamamGovde.GetProperty("belgeNo").GetString());
        ZamanDogrula(tamamGovde, "olusturmaZamaniUtc", Simdi);
        ZamanDogrula(tamamGovde, "tamamlanmaZamaniUtc", Simdi.AddMinutes(5));

        // Ikinci tamamlama kor tekrar degil durum cakismasidir.
        using var tekrar = await ortam.IstekAsync(
            HttpMethod.Post, $"{SatislarYolu}/{taslakId}/tamamla", belirtec,
            new
            {
                aracLokasyonId = f.AracLokasyonId,
                musteriLokasyonId = f.MusteriLokasyonId,
                kasaId = f.KasaId,
                subeId = f.SubeId
            }, "sat-taslak-tamamla-2");
        await HataDogrulaAsync(tekrar, HttpStatusCode.Conflict, "SATIS_DURUM");
    }

    [Fact]
    public async Task SatisIptal_EtkileriGeriAlirVeReplay()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("pos.kasiyer");
        var f = await ortam.SatisFiksturuKurAsync();
        var satisId = await ortam.SatisTamamlaAsync(belirtec, f);

        using var iptal = await ortam.IstekAsync(
            HttpMethod.Post, $"{SatislarYolu}/{satisId}/iptal", belirtec,
            new { aciklama = "musteri vazgecti" }, "sat-iptal");
        Assert.Equal(HttpStatusCode.OK, iptal.StatusCode);
        Assert.Equal("IPTAL", (await GovdeAsync(iptal)).GetProperty("durum").GetString());

        // Replay: ayni kayit doner, ikinci ters etki uretilmez.
        using var replay = await ortam.IstekAsync(
            HttpMethod.Post, $"{SatislarYolu}/{satisId}/iptal", belirtec, null, "sat-iptal-2");
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        Assert.Equal("IPTAL", (await GovdeAsync(replay)).GetProperty("durum").GetString());

        Assert.Equal(5, await Ortam.BakiyeAsync(f, f.AracLokasyonId, StokDurumu.Dolu));
        Assert.Equal(0, await Ortam.BakiyeAsync(f, f.MusteriLokasyonId, StokDurumu.Dolu));
    }

    [Fact]
    public async Task SatisTers_ReversalBelgesiVeOrijinalTersOlur()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("pos.kasiyer");
        var f = await ortam.SatisFiksturuKurAsync();
        var satisId = await ortam.SatisTamamlaAsync(belirtec, f);

        using var ters = await ortam.IstekAsync(
            HttpMethod.Post, $"{SatislarYolu}/{satisId}/ters", belirtec, null, "sat-ters");
        Assert.Equal(HttpStatusCode.Created, ters.StatusCode);
        var tersGovde = await GovdeAsync(ters);
        var tersId = tersGovde.GetProperty("satisId").GetGuid();
        Assert.NotEqual(satisId, tersId);
        Assert.Equal(satisId, tersGovde.GetProperty("tersSatisId").GetGuid());
        Assert.StartsWith("SAT-", tersGovde.GetProperty("belgeNo").GetString());

        using var orijinal = await ortam.IstekAsync(
            HttpMethod.Get, $"{SatislarYolu}/{satisId}", belirtec);
        var orijinalGovde = await GovdeAsync(orijinal);
        Assert.Equal("TERS", orijinalGovde.GetProperty("durum").GetString());
        Assert.Equal(tersId, orijinalGovde.GetProperty("tersSatisId").GetGuid());

        // Dogal idempotency: tekrar cagri ayni reversal'i dondurur.
        using var replay = await ortam.IstekAsync(
            HttpMethod.Post, $"{SatislarYolu}/{satisId}/ters", belirtec, null, "sat-ters-2");
        Assert.Equal(HttpStatusCode.Created, replay.StatusCode);
        Assert.Equal(tersId, (await GovdeAsync(replay)).GetProperty("satisId").GetGuid());
    }

    // Zaman alanlari contract'ta opsiyoneldir: yanlis adla yazilirsa istemci
    // hata vermez, degeri sessizce bos okur. Bu yuzden ad ve deger birlikte
    // dogrulanir; saat adimlar arasinda ilerler ki alanlar karismasin.
    [Fact]
    public async Task SatisTamamlama_TamamlanmaZamaniUtcDoluGelir()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("pos.kasiyer");
        var f = await ortam.SatisFiksturuKurAsync();

        using var yanit = await ortam.IstekAsync(
            HttpMethod.Post, SatislarYolu, belirtec, SatisIstegi(f), "sat-zaman");
        Assert.Equal(HttpStatusCode.Created, yanit.StatusCode);
        var govde = await GovdeAsync(yanit);
        ZamanDogrula(govde, "tamamlanmaZamaniUtc", Simdi);

        var detay = await ortam.SatisDetayAsync(belirtec, govde.GetProperty("satisId").GetGuid());
        ZamanDogrula(detay, "tamamlanmaZamaniUtc", Simdi);
    }

    [Fact]
    public async Task SatisIptal_IptalZamaniUtcDoluGelir()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("pos.kasiyer");
        var f = await ortam.SatisFiksturuKurAsync();
        var satisId = await ortam.SatisTamamlaAsync(belirtec, f);
        ortam.Saat.Ilerlet(TimeSpan.FromMinutes(5));

        using var iptal = await ortam.IstekAsync(
            HttpMethod.Post, $"{SatislarYolu}/{satisId}/iptal", belirtec, null, "sat-iptal-zaman");
        Assert.Equal(HttpStatusCode.OK, iptal.StatusCode);
        ZamanDogrula(await GovdeAsync(iptal), "iptalZamaniUtc", Simdi.AddMinutes(5));

        var detay = await ortam.SatisDetayAsync(belirtec, satisId);
        ZamanDogrula(detay, "iptalZamaniUtc", Simdi.AddMinutes(5));
        ZamanDogrula(detay, "tamamlanmaZamaniUtc", Simdi);
    }

    [Fact]
    public async Task SatisTers_OrijinalSatistaTersZamaniUtcDoluGelir()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("pos.kasiyer");
        var f = await ortam.SatisFiksturuKurAsync();
        var satisId = await ortam.SatisTamamlaAsync(belirtec, f);
        ortam.Saat.Ilerlet(TimeSpan.FromMinutes(5));

        using var ters = await ortam.IstekAsync(
            HttpMethod.Post, $"{SatislarYolu}/{satisId}/ters", belirtec, null, "sat-ters-zaman");
        Assert.Equal(HttpStatusCode.Created, ters.StatusCode);

        var orijinal = await ortam.SatisDetayAsync(belirtec, satisId);
        ZamanDogrula(orijinal, "tersZamaniUtc", Simdi.AddMinutes(5));
        ZamanDogrula(orijinal, "tamamlanmaZamaniUtc", Simdi);
    }

    // Alan opsiyonel olsa da null deger ancak contract'ta nullable ise
    // gecerlidir. Musterisiz, iadesiz taslak null donebilen 13 alanin tumunu
    // null birakir; liste daralirsa kanit eksilir, bu yuzden once o olculur.
    [Fact]
    public async Task PerakendeTaslak_NullAlanlariContractSemasinaUyar()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("pos.kasiyer");
        var f = await ortam.SatisFiksturuKurAsync();

        using var yanit = await ortam.IstekAsync(
            HttpMethod.Post, SatislarYolu, belirtec,
            new
            {
                taslak = true,
                musteriId = (Guid?)null,
                aracLokasyonId = (Guid?)null,
                musteriLokasyonId = (Guid?)null,
                kalemler = new[]
                {
                    new
                    {
                        tupTuruId = f.TupTuruId,
                        miktar = 1,
                        birimFiyat = new { tutar = "500.00", paraBirimi = "TRY" },
                    },
                },
            },
            "sat-null-alan");
        Assert.Equal(HttpStatusCode.Created, yanit.StatusCode);
        var govde = await GovdeAsync(yanit);

        Assert.Equal(
            [
                "belgeNo", "fiyatOnayKullaniciId", "indirimGerekcesi", "iptalZamaniUtc",
                "musteriId", "tamamlanmaZamaniUtc", "tersSatisId", "tersZamaniUtc",
            ],
            NullAlanlar(govde));
        Assert.Equal(
            ["degisimSonucu", "iadeKapasiteKg", "iadeMarka", "iadeTupTuruId", "listeBirimFiyati"],
            NullAlanlar(Assert.Single(govde.GetProperty("kalemler").EnumerateArray())));
        SozlesmeSemasi.UygunOlmali("Satis", govde);
    }

    // Ayni alanlarin dolu hali: nullable beyan, degerin kendi tipini
    // (para, enum, uuid, zaman) gevsetmemelidir. iptalZamaniUtc'nin dolu hali
    // SatisIptal_IptalZamaniUtcDoluGelir'de SatisDetayAsync ile dogrulanir.
    [Fact]
    public async Task IadeliIndirimliSatis_DoluAlanlariContractSemasinaUyar()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("pos.kasiyer");
        var f = await ortam.SatisFiksturuKurAsync();
        // Ters kayit teslim edilen dolu tupu musteriden geri alir; iade sonrasi
        // eksilen bakiyeyi onceki satis karsilar.
        await ortam.SatisTamamlaAsync(belirtec, f);

        using var yanit = await ortam.IstekAsync(
            HttpMethod.Post, SatislarYolu, belirtec,
            new
            {
                taslak = false,
                musteriId = f.MusteriId,
                aracLokasyonId = f.AracLokasyonId,
                musteriLokasyonId = f.MusteriLokasyonId,
                kasaId = f.KasaId,
                subeId = f.SubeId,
                indirimTutari = new { tutar = "100.00", paraBirimi = "TRY" },
                indirimGerekcesi = "sadakat",
                fiyatOnayKullaniciId = Guid.CreateVersion7(),
                kalemler = new[]
                {
                    new
                    {
                        tupTuruId = f.TupTuruId,
                        miktar = 2,
                        birimFiyat = new { tutar = "500.00", paraBirimi = "TRY" },
                        listeBirimFiyati = new { tutar = "550.00", paraBirimi = "TRY" },
                        bosIadeMiktari = 1,
                    },
                },
                odemeler = new[]
                {
                    new { odemeTuru = "NAKIT", tutar = new { tutar = "900.00", paraBirimi = "TRY" } },
                },
            },
            "sat-dolu-alan");
        var metin = await yanit.Content.ReadAsStringAsync();
        Assert.True(yanit.StatusCode == HttpStatusCode.Created, $"{yanit.StatusCode}: {metin}");
        var satisId = (await GovdeAsync(yanit)).GetProperty("satisId").GetGuid();

        using var ters = await ortam.IstekAsync(
            HttpMethod.Post, $"{SatislarYolu}/{satisId}/ters", belirtec, null, "sat-dolu-ters");
        Assert.Equal(HttpStatusCode.Created, ters.StatusCode);
        SozlesmeSemasi.UygunOlmali("Satis", await GovdeAsync(ters));

        var orijinal = await ortam.SatisDetayAsync(belirtec, satisId);
        Assert.Equal(["iptalZamaniUtc"], NullAlanlar(orijinal));
        Assert.Equal(
            ["iadeTupTuruId"],
            NullAlanlar(Assert.Single(orijinal.GetProperty("kalemler").EnumerateArray())));

        // iadeTupTuruId yalniz capraz tur iadede dolar; taslak onu degisim
        // politikasini calistirmadan geri verir.
        using var taslak = await ortam.IstekAsync(
            HttpMethod.Post, SatislarYolu, belirtec,
            new
            {
                taslak = true,
                musteriId = (Guid?)null,
                aracLokasyonId = (Guid?)null,
                musteriLokasyonId = (Guid?)null,
                kalemler = new[]
                {
                    new
                    {
                        tupTuruId = f.TupTuruId,
                        miktar = 1,
                        birimFiyat = new { tutar = "500.00", paraBirimi = "TRY" },
                        bosIadeMiktari = 1,
                        iadeTupTuruId = f.TupTuruId,
                    },
                },
            },
            "sat-dolu-iade-turu");
        Assert.Equal(HttpStatusCode.Created, taslak.StatusCode);
        var taslakGovde = await GovdeAsync(taslak);
        Assert.DoesNotContain(
            "iadeTupTuruId",
            NullAlanlar(Assert.Single(taslakGovde.GetProperty("kalemler").EnumerateArray())));
        SozlesmeSemasi.UygunOlmali("Satis", taslakGovde);
    }

    [Fact]
    public async Task PosLookup_TupTurleriVeStokLokasyonlar()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("pos.kasiyer");
        var f = await ortam.SatisFiksturuKurAsync();

        using var turler = await ortam.IstekAsync(
            HttpMethod.Get, "/api/v1/tup-turleri", belirtec);
        Assert.Equal(HttpStatusCode.OK, turler.StatusCode);
        var turGovde = await GovdeAsync(turler);
        var tur = Assert.Single(turGovde.GetProperty("data").EnumerateArray());
        Assert.Equal(f.TupTuruId, tur.GetProperty("tupTuruId").GetGuid());
        Assert.Equal("Aygaz", tur.GetProperty("marka").GetString());
        Assert.Equal(12m, tur.GetProperty("kapasiteKg").GetDecimal());

        using var lokasyonlar = await ortam.IstekAsync(
            HttpMethod.Get, "/api/v1/stok-lokasyonlar", belirtec);
        Assert.Equal(HttpStatusCode.OK, lokasyonlar.StatusCode);
        var lokasyonGovde = await GovdeAsync(lokasyonlar);
        Assert.Equal(3, lokasyonGovde.GetProperty("pagination").GetProperty("totalItems").GetInt32());
        var arac = lokasyonGovde.GetProperty("data").EnumerateArray()
            .Single(l => l.GetProperty("turu").GetString() == "ARAC");
        Assert.Equal(f.AracLokasyonId, arac.GetProperty("stokLokasyonId").GetGuid());
        Assert.Equal(f.MusteriId, lokasyonGovde.GetProperty("data").EnumerateArray()
            .Single(l => l.GetProperty("turu").GetString() == "MUSTERI")
            .GetProperty("musteriId").GetGuid());

        // Turu filtresi
        using var filtreli = await ortam.IstekAsync(
            HttpMethod.Get, "/api/v1/stok-lokasyonlar?turu=MUSTERI", belirtec);
        Assert.Equal(1, (await GovdeAsync(filtreli)).GetProperty("pagination")
            .GetProperty("totalItems").GetInt32());
    }

    [Fact]
    public async Task PosLookup_Kasalar_AktifKasalariSubesiyleListeler()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("pos.kasiyer");
        var f = await ortam.SatisFiksturuKurAsync();
        var arkaKasaId = await ortam.KasaEkleAsync(f, "Arka Kasa");
        await ortam.KasaEkleAsync(f, "Eski Kasa", pasif: true);

        using var yanit = await ortam.IstekAsync(HttpMethod.Get, KasalarYolu, belirtec);

        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        var govde = await GovdeAsync(yanit);
        var kasalar = govde.GetProperty("data").EnumerateArray().ToList();
        Assert.Equal(
            [arkaKasaId, f.KasaId],
            kasalar.Select(kasa => kasa.GetProperty("kasaId").GetGuid()));
        Assert.Equal(2, govde.GetProperty("pagination").GetProperty("totalItems").GetInt32());
        Assert.Equal("POS Kasa", kasalar[1].GetProperty("ad").GetString());
        Assert.Equal(f.SubeId, kasalar[1].GetProperty("subeId").GetGuid());
        Assert.Equal("Merkez Sube", kasalar[1].GetProperty("subeAdi").GetString());
        Assert.All(kasalar, kasa => SozlesmeSemasi.UygunOlmali("Kasa", kasa));

        using var gecersizSayfa = await ortam.IstekAsync(
            HttpMethod.Get, $"{KasalarYolu}?page=0", belirtec);
        await HataDogrulaAsync(gecersizSayfa, HttpStatusCode.BadRequest, "VALIDATION_FAILED");
    }

    // TBP-274: atlama int sinirini asarsa negatif offset 500, sarma ise
    // sessizce yanlis sayfa uretirdi.
    [Theory]
    [InlineData("/api/v1/tup-turleri", 2147483647)]
    [InlineData("/api/v1/tup-turleri", 42949674)]
    [InlineData("/api/v1/stok-lokasyonlar", 2147483647)]
    [InlineData("/api/v1/stok-lokasyonlar", 42949674)]
    [InlineData(KasalarYolu, 2147483647)]
    [InlineData(KasalarYolu, 42949674)]
    [InlineData(SatislarYolu, 2147483647)]
    [InlineData(SatislarYolu, 42949674)]
    public async Task Listeleme_AtlamaIntSiniriniAsarsa_400(string yol, int sayfa)
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("pos.kasiyer");
        await ortam.SatisFiksturuKurAsync();

        using var yanit = await ortam.IstekAsync(
            HttpMethod.Get, $"{yol}?page={sayfa}&pageSize=100", belirtec);

        await HataDogrulaAsync(yanit, HttpStatusCode.BadRequest, "VALIDATION_FAILED");
    }

    [Theory]
    [InlineData("/api/v1/tup-turleri")]
    [InlineData("/api/v1/stok-lokasyonlar")]
    [InlineData(KasalarYolu)]
    [InlineData(SatislarYolu)]
    public async Task Listeleme_AtlamaSinirindakiSonSayfa_200VeSonrasi400(string yol)
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("pos.kasiyer");
        await ortam.SatisFiksturuKurAsync();

        // 21474836 * 100 = 2147483600 <= int.MaxValue; bir sonraki sayfa asar.
        using var sonGecerli = await ortam.IstekAsync(
            HttpMethod.Get, $"{yol}?page=21474837&pageSize=100", belirtec);
        Assert.Equal(HttpStatusCode.OK, sonGecerli.StatusCode);
        Assert.Empty((await GovdeAsync(sonGecerli)).GetProperty("data").EnumerateArray());

        using var ilkGecersiz = await ortam.IstekAsync(
            HttpMethod.Get, $"{yol}?page=21474838&pageSize=100", belirtec);
        await HataDogrulaAsync(ilkGecersiz, HttpStatusCode.BadRequest, "VALIDATION_FAILED");
    }

    // POS'un izledigi yol: kasaId+subeId yalniz lookup yanitindan alinir
    // ve satis kopru satiri o kasaya yazilir (sozlesme 2.5).
    [Fact]
    public async Task PosLookup_KasalardanAlinanBaglamla_NakitSatisTamamlanir()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("pos.kasiyer");
        var f = await ortam.SatisFiksturuKurAsync();
        using var kasalar = await ortam.IstekAsync(HttpMethod.Get, KasalarYolu, belirtec);
        Assert.Equal(HttpStatusCode.OK, kasalar.StatusCode);
        var kasa = Assert.Single(
            (await GovdeAsync(kasalar)).GetProperty("data").EnumerateArray());
        var kasaId = kasa.GetProperty("kasaId").GetGuid();

        using var yanit = await ortam.IstekAsync(
            HttpMethod.Post, SatislarYolu, belirtec,
            SatisIstegi(f with { KasaId = kasaId, SubeId = kasa.GetProperty("subeId").GetGuid() }),
            "sat-lookup-kasa");

        Assert.Equal(HttpStatusCode.Created, yanit.StatusCode);
        Assert.Equal(
            "1",
            await TekDegerSorAsync(
                f.TenantDize,
                $"SELECT count(*) FROM tup.kasa_hareket " +
                $"WHERE kasa_id = '{kasaId}' AND turu = 'SatisTahsilat'"));
    }

    [Fact]
    public async Task PosLookup_Kasalar_BaskaTenantinKasasiniGostermez()
    {
        await using var ortam = await OrtamOlusturAsync();
        var ilkBelirtec = await ortam.KullaniciOturumuAcAsync("pos.ilk");
        var ilk = await ortam.SatisFiksturuKurAsync();
        ortam.YeniTenantaGec();
        var ikinciBelirtec = await ortam.KullaniciOturumuAcAsync("pos.ikinci");
        var ikinci = await ortam.SatisFiksturuKurAsync();
        Assert.NotEqual(ilk.TenantDize, ikinci.TenantDize);

        foreach (var (belirtec, beklenen) in new[]
            { (ilkBelirtec, ilk.KasaId), (ikinciBelirtec, ikinci.KasaId) })
        {
            using var yanit = await ortam.IstekAsync(HttpMethod.Get, KasalarYolu, belirtec);
            Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
            var kasa = Assert.Single(
                (await GovdeAsync(yanit)).GetProperty("data").EnumerateArray());
            Assert.Equal(beklenen, kasa.GetProperty("kasaId").GetGuid());
        }
    }

    [Fact]
    public async Task PosLookup_Kasalar_OperatorBelteci_403()
    {
        await using var ortam = await OrtamOlusturAsync();
        await ortam.OperatorEkleAsync("pos.operator");
        var operatorBelirtec = await ortam.OperatorOturumuAcAsync("pos.operator");

        using var yanit = await ortam.IstekAsync(HttpMethod.Get, KasalarYolu, operatorBelirtec);

        await HataDogrulaAsync(yanit, HttpStatusCode.Forbidden, "FORBIDDEN");
    }

    [Fact]
    public async Task SatisUclari_OperatorBelteci_403()
    {
        await using var ortam = await OrtamOlusturAsync();
        await ortam.OperatorEkleAsync("pos.operator");
        var operatorBelirtec = await ortam.OperatorOturumuAcAsync("pos.operator");

        using var yanit = await ortam.IstekAsync(HttpMethod.Get, SatislarYolu, operatorBelirtec);
        await HataDogrulaAsync(yanit, HttpStatusCode.Forbidden, "FORBIDDEN");
    }

    [Fact]
    public async Task SatisTamamlama_KasaContextYok_400Dogrulama()
    {
        // Sozlesme §2.5 (TBP-146): Cari disi odeme tasiyan tamamlama
        // kasaId+subeId ister — eksik baglam istek dogrulamasinda
        // reddedilir (DOGRULAMA), servis fail-closed katmanidir.
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("pos.kasiyer");
        var f = await ortam.SatisFiksturuKurAsync();

        using var yanit = await ortam.IstekAsync(
            HttpMethod.Post, SatislarYolu, belirtec,
            new
            {
                taslak = false,
                musteriId = f.MusteriId,
                aracLokasyonId = f.AracLokasyonId,
                musteriLokasyonId = f.MusteriLokasyonId,
                kalemler = new[]
                {
                    new
                    {
                        tupTuruId = f.TupTuruId,
                        miktar = 2,
                        birimFiyat = new { tutar = "500.00", paraBirimi = "TRY" },
                    },
                },
                odemeler = new[]
                {
                    new { odemeTuru = "NAKIT", tutar = new { tutar = "1000.00", paraBirimi = "TRY" } },
                },
            },
            "sat-kasa-yok");
        await HataDogrulaAsync(yanit, HttpStatusCode.BadRequest, "VALIDATION_FAILED");
    }

    [Fact]
    public async Task SatisTamamlama_KasaKopruSatirlari_VeIptalTersleriYazilir()
    {
        // Sozlesme §2.5 (TBP-146): 201 donen tamamlama kasa_hareket'e
        // SatisTahsilat koprusu birakir; iptal ayni anahtar kalibiyla
        // bagli ters satir yazar.
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("pos.kasiyer");
        var f = await ortam.SatisFiksturuKurAsync();
        var satisId = await ortam.SatisTamamlaAsync(belirtec, f);

        Assert.Equal(
            "SatisTahsilat",
            await TekDegerSorAsync(
                f.TenantDize,
                $"SELECT turu FROM tup.kasa_hareket " +
                $"WHERE kasa_id = '{f.KasaId}' AND idempotency_key = 'kasa-satis:{satisId}:1'"));
        Assert.Equal(
            "Nakit",
            await TekDegerSorAsync(
                f.TenantDize,
                $"SELECT odeme_turu FROM tup.kasa_hareket " +
                $"WHERE kasa_id = '{f.KasaId}' AND idempotency_key = 'kasa-satis:{satisId}:1'"));

        using var iptal = await ortam.IstekAsync(
            HttpMethod.Post, $"{SatislarYolu}/{satisId}/iptal", belirtec,
            govde: null, "sat-iptal-kasa");
        Assert.Equal(HttpStatusCode.OK, iptal.StatusCode);
        Assert.Equal(
            "2",
            await TekDegerSorAsync(
                f.TenantDize,
                $"SELECT count(*) FROM tup.kasa_hareket WHERE kasa_id = '{f.KasaId}'"));
        Assert.Equal(
            "TersKayit",
            await TekDegerSorAsync(
                f.TenantDize,
                $"SELECT turu FROM tup.kasa_hareket " +
                $"WHERE kasa_id = '{f.KasaId}' AND ters_kayit_id IS NOT NULL"));
    }

    [Fact]
    public async Task SatisYazma_SozlesmeDisiTutarBicimi_HerParaAlaninda400()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("pos.kasiyer");
        var f = await ortam.SatisFiksturuKurAsync();

        // Degerler gecerli taslakla sayisal olarak ayni, yalniz ondalik
        // yazimi farkli: 400'un tek nedeni bicimdir.
        var istekler = new Dictionary<string, object>
        {
            ["birimFiyat"] = ParaliSatisIstegi(f, birimFiyat: "500"),
            ["listeBirimFiyati"] = ParaliSatisIstegi(f, listeBirimFiyati: "500.000"),
            ["depozitoBirimTutari"] = ParaliSatisIstegi(f, depozitoBirimTutari: "0"),
            ["odemeTutari"] = ParaliSatisIstegi(f, odemeTutari: "1,000.00"),
            ["indirimTutari"] = ParaliSatisIstegi(f, indirimTutari: "0.000"),
        };
        await Assert.AllAsync(istekler, async istek =>
        {
            using var yanit = await ortam.IstekAsync(
                HttpMethod.Post, SatislarYolu, belirtec, istek.Value, $"sat-bicim-{istek.Key}");
            await HataDogrulaAsync(yanit, HttpStatusCode.BadRequest, "VALIDATION_FAILED");
        });

        using var gecerli = await ortam.IstekAsync(
            HttpMethod.Post, SatislarYolu, belirtec, ParaliSatisIstegi(f), "sat-bicim-gecerli");
        Assert.Equal(HttpStatusCode.Created, gecerli.StatusCode);
    }

    [Fact]
    public async Task TaslakTamamlama_SozlesmeDisiIndirimBicimi_400VeTaslakKalir()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("pos.kasiyer");
        var f = await ortam.SatisFiksturuKurAsync();
        using var taslak = await ortam.IstekAsync(
            HttpMethod.Post, SatislarYolu, belirtec, ParaliSatisIstegi(f), "sat-taslak");
        var taslakId = (await GovdeAsync(taslak)).GetProperty("satisId").GetGuid();

        using var yanit = await TamamlaAsync("0", "sat-tamamla-1");
        await HataDogrulaAsync(yanit, HttpStatusCode.BadRequest, "VALIDATION_FAILED");

        // Ayni istek sozlesme bicimiyle taslagi tamamlar.
        using var gecerli = await TamamlaAsync("0.00", "sat-tamamla-2");
        Assert.Equal(HttpStatusCode.OK, gecerli.StatusCode);

        Task<HttpResponseMessage> TamamlaAsync(string indirimTutari, string anahtar) =>
            ortam.IstekAsync(
                HttpMethod.Post, $"{SatislarYolu}/{taslakId}/tamamla", belirtec,
                new
                {
                    aracLokasyonId = f.AracLokasyonId,
                    musteriLokasyonId = f.MusteriLokasyonId,
                    indirimTutari = Para(indirimTutari),
                    kasaId = f.KasaId,
                    subeId = f.SubeId,
                },
                anahtar);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SatisYazma_IsKuralinaAykiriTutar_HerParaAlaninda400VeIzYok(bool taslak)
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("pos.kasiyer");
        var f = await ortam.SatisFiksturuKurAsync();

        // Hepsi sozlesme desenine uyar: 400'un nedeni bicim degil degerdir.
        var istekler = new Dictionary<string, object>
        {
            ["negatif-birim"] = ParaliSatisIstegi(f, taslak, birimFiyat: "-5.00"),
            ["negatif-liste"] = ParaliSatisIstegi(f, taslak, listeBirimFiyati: "-5.00"),
            ["negatif-depozito"] = ParaliSatisIstegi(f, taslak, depozitoBirimTutari: "-5.00"),
            ["sifir-odeme"] = ParaliSatisIstegi(f, taslak, odemeTutari: "0.00"),
            ["negatif-odeme"] = ParaliSatisIstegi(f, taslak, odemeTutari: "-5.00"),
            ["buyuk-birim"] = ParaliSatisIstegi(f, taslak, birimFiyat: SinirUstu),
            ["buyuk-liste"] = ParaliSatisIstegi(f, taslak, listeBirimFiyati: SinirUstu),
            ["buyuk-depozito"] = ParaliSatisIstegi(f, taslak, depozitoBirimTutari: SinirUstu),
            ["buyuk-odeme"] = ParaliSatisIstegi(f, taslak, odemeTutari: SinirUstu),
            ["buyuk-indirim"] = ParaliSatisIstegi(
                f, taslak, indirimTutari: SinirUstu, indirimGerekcesi: "Kampanya"),

            // Pozitif indirim 1-200 karakter gerekce ister.
            ["gerekcesiz-indirim"] = ParaliSatisIstegi(
                f, taslak, odemeTutari: "990.00", indirimTutari: "10.00"),
            ["uzun-gerekce"] = ParaliSatisIstegi(
                f, taslak, odemeTutari: "990.00", indirimTutari: "10.00",
                indirimGerekcesi: new string('a', 201)),

            // decimal'e sigar ama iki adetle carpimi decimal'i de asar.
            ["decimal-carpim"] = ParaliSatisIstegi(
                f, taslak, birimFiyat: "79228162514264337593543950335.00"),

            // Birim fiyat sinirin icinde, satir tutari (iki adet) disinda.
            ["satir-toplami"] = ParaliSatisIstegi(f, taslak, birimFiyat: "999999999999999.99"),
        };
        await Assert.AllAsync(istekler, async istek =>
        {
            using var yanit = await ortam.IstekAsync(
                HttpMethod.Post, SatislarYolu, belirtec, istek.Value, $"sat-{istek.Key}");
            await HataDogrulaAsync(yanit, HttpStatusCode.BadRequest, "VALIDATION_FAILED");
        });

        await IzSayilariDogrulaAsync(f, satis: 0, cariHareket: 0);

        // Reddedilen istek idempotency anahtarini harcamaz: ayni anahtar
        // duzeltilmis tutarla yeni kayit acar.
        using var gecerli = await ortam.IstekAsync(
            HttpMethod.Post, SatislarYolu, belirtec, ParaliSatisIstegi(f, taslak), "sat-satir-toplami");
        Assert.Equal(HttpStatusCode.Created, gecerli.StatusCode);
    }

    [Fact]
    public async Task SatisYazma_GerekceliIndirim_KabulEdilir()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("pos.kasiyer");
        var f = await ortam.SatisFiksturuKurAsync();

        using var yanit = await ortam.IstekAsync(
            HttpMethod.Post, SatislarYolu, belirtec,
            ParaliSatisIstegi(
                f, odemeTutari: "990.00", indirimTutari: "10.00", indirimGerekcesi: new string('a', 200)),
            "sat-indirim");
        Assert.Equal(HttpStatusCode.Created, yanit.StatusCode);
        Assert.Equal(
            "990.00",
            (await GovdeAsync(yanit)).GetProperty("genelToplam").GetProperty("tutar").GetString());
    }

    [Fact]
    public async Task TaslakTamamlama_IsKuralinaAykiriIndirim_400VeTaslakKalir()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("pos.kasiyer");
        var f = await ortam.SatisFiksturuKurAsync();
        using var taslak = await ortam.IstekAsync(
            HttpMethod.Post, SatislarYolu, belirtec, ParaliSatisIstegi(f), "sat-taslak");
        var taslakId = (await GovdeAsync(taslak)).GetProperty("satisId").GetGuid();

        var indirimler = new (string Tutar, string? Gerekce)[]
        {
            ("-5.00", "Kampanya"), (SinirUstu, "Kampanya"), ("10.00", null),
        };
        await Assert.AllAsync(indirimler, async indirim =>
        {
            using var yanit = await ortam.IstekAsync(
                HttpMethod.Post, $"{SatislarYolu}/{taslakId}/tamamla", belirtec,
                new
                {
                    aracLokasyonId = f.AracLokasyonId,
                    musteriLokasyonId = f.MusteriLokasyonId,
                    indirimTutari = Para(indirim.Tutar),
                    indirimGerekcesi = indirim.Gerekce,
                    kasaId = f.KasaId,
                    subeId = f.SubeId,
                },
                Guid.NewGuid().ToString("N"));
            await HataDogrulaAsync(yanit, HttpStatusCode.BadRequest, "VALIDATION_FAILED");
        });

        await IzSayilariDogrulaAsync(f, satis: 1, cariHareket: 0);
        Assert.Equal(
            "Taslak",
            await TekDegerSorAsync(f.TenantDize, $"SELECT durum FROM tup.satis WHERE id = '{taslakId}'"));
    }

    [Fact]
    public async Task TaslakTamamlama_GerekceliIndirim_ToplamiDusurupTamamlar()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("pos.kasiyer");
        var f = await ortam.SatisFiksturuKurAsync();
        using var taslak = await ortam.IstekAsync(
            HttpMethod.Post, SatislarYolu, belirtec,
            ParaliSatisIstegi(f, odemeTutari: "990.00"), "sat-taslak");
        var taslakId = (await GovdeAsync(taslak)).GetProperty("satisId").GetGuid();

        using var yanit = await ortam.IstekAsync(
            HttpMethod.Post, $"{SatislarYolu}/{taslakId}/tamamla", belirtec,
            new
            {
                aracLokasyonId = f.AracLokasyonId,
                musteriLokasyonId = f.MusteriLokasyonId,
                indirimTutari = Para("10.00"),
                indirimGerekcesi = "Kampanya",
                fiyatOnayKullaniciId = Guid.CreateVersion7(),
                kasaId = f.KasaId,
                subeId = f.SubeId,
            },
            "sat-tamamla");
        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        Assert.Equal(
            "990.00",
            (await GovdeAsync(yanit)).GetProperty("genelToplam").GetProperty("tutar").GetString());
    }

    [Theory]
    [InlineData("ck_beklenmeyen CHECK (false)")]
    [InlineData("fk_beklenmeyen FOREIGN KEY (id) REFERENCES tup.isletme (id)")]
    public async Task SatisYazma_BeklenmeyenVeritabaniKisiti_500Kalir(string kisit)
    {
        // Yalniz sayisal sinir asimi ve istemcinin verdigi referanslar
        // istemci hatasidir; beklenmeyen kisit ihlali 4xx'e donusup ic
        // hatayi gizlememeli.
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("pos.kasiyer");
        var f = await ortam.SatisFiksturuKurAsync();
        await TekDegerSorAsync(
            f.TenantDize, $"ALTER TABLE tup.satis ADD CONSTRAINT {kisit} NOT VALID");

        using var yanit = await ortam.IstekAsync(
            HttpMethod.Post, SatislarYolu, belirtec, SatisIstegi(f), "sat-ic-hata");
        await HataDogrulaAsync(yanit, HttpStatusCode.InternalServerError, "INTERNAL_ERROR");
    }

    [Fact]
    public async Task SatisTamamlama_CariToplamiVeriSiniriniAsarsa_400VeEtkilerGeriAlinir()
    {
        // Satisin tutarlari sinirin icinde; tasan, ayni tx'te guncellenen
        // cari bakiye projection'idir (rapor_cari_bakiye.borc_toplam).
        await using var ortam = await OrtamOlusturAsync();
        var f = await ortam.SatisFiksturuKurAsync(
            hedefSurum: AccountingMigrationAdimlari.RaporProjectionSurumu);
        var belirtec = await ortam.KullaniciOturumuAcAsync("pos.kasiyer");
        using var taslak = await ortam.IstekAsync(
            HttpMethod.Post, SatislarYolu, belirtec, ParaliSatisIstegi(f), "sat-taslak");
        var taslakId = (await GovdeAsync(taslak)).GetProperty("satisId").GetGuid();
        using var borc = await ortam.IstekAsync(
            HttpMethod.Post, $"/api/v1/musteriler/{f.MusteriId}/cari-hareketler", belirtec,
            new { turu = "BORC", tutar = Para("999999999999999.99") }, "cari-sinir");
        Assert.Equal(HttpStatusCode.Created, borc.StatusCode);

        using var dogrudan = await ortam.IstekAsync(
            HttpMethod.Post, SatislarYolu, belirtec, SatisIstegi(f), "sat-tasma");
        await HataDogrulaAsync(dogrudan, HttpStatusCode.BadRequest, "VALIDATION_FAILED");

        using var taslaktan = await ortam.IstekAsync(
            HttpMethod.Post, $"{SatislarYolu}/{taslakId}/tamamla", belirtec,
            new
            {
                aracLokasyonId = f.AracLokasyonId,
                musteriLokasyonId = f.MusteriLokasyonId,
                kasaId = f.KasaId,
                subeId = f.SubeId,
            },
            "sat-taslak-tasma");
        await HataDogrulaAsync(taslaktan, HttpStatusCode.BadRequest, "VALIDATION_FAILED");

        // Yalniz onceden yazilan taslak ve borc kalir.
        await IzSayilariDogrulaAsync(f, satis: 1, cariHareket: 1);
        Assert.Equal(
            "Taslak",
            await TekDegerSorAsync(f.TenantDize, $"SELECT durum FROM tup.satis WHERE id = '{taslakId}'"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SatisTamamlama_IadeTuruSatilanlaAyni_AyniTurIadeGibiTamamlanir(bool taslaktan)
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("pos.kasiyer");
        var f = await ortam.SatisFiksturuKurAsync();

        using var ilk = await ortam.IstekAsync(
            HttpMethod.Post, SatislarYolu, belirtec,
            IadeliSatisIstegi(f, taslaktan, iadeTupTuruId: f.TupTuruId), "sat-ayni-tur");
        Assert.Equal(HttpStatusCode.Created, ilk.StatusCode);
        var govde = await GovdeAsync(ilk);
        if (taslaktan)
        {
            // Taslak turu yazildigi gibi saklar; tamamlama bu satirla calisir.
            Assert.Equal(
                f.TupTuruId,
                govde.GetProperty("kalemler")[0].GetProperty("iadeTupTuruId").GetGuid());
            using var tamamla = await ortam.IstekAsync(
                HttpMethod.Post, $"{SatislarYolu}/{govde.GetProperty("satisId").GetGuid()}/tamamla", belirtec,
                new
                {
                    aracLokasyonId = f.AracLokasyonId,
                    musteriLokasyonId = f.MusteriLokasyonId,
                    kasaId = f.KasaId,
                    subeId = f.SubeId,
                },
                "sat-ayni-tur-tamamla");
            Assert.Equal(HttpStatusCode.OK, tamamla.StatusCode);
            govde = await GovdeAsync(tamamla);
        }

        Assert.Equal("TAMAMLANDI", govde.GetProperty("durum").GetString());
        var kalem = Assert.Single(govde.GetProperty("kalemler").EnumerateArray());
        Assert.Equal("IMPLICIT_IZIN", kalem.GetProperty("degisimSonucu").GetString());
        Assert.Equal(JsonValueKind.Null, kalem.GetProperty("iadeTupTuruId").ValueKind);

        // Iki dolu teslim, ayni turden bir bos iade.
        Assert.Equal(3, await Ortam.BakiyeAsync(f, f.AracLokasyonId, StokDurumu.Dolu));
        Assert.Equal(1, await Ortam.BakiyeAsync(f, f.AracLokasyonId, StokDurumu.Bos));
        Assert.Equal(1, await Ortam.BakiyeAsync(f, f.MusteriLokasyonId, StokDurumu.Dolu));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SatisYazma_KayittaOlmayanReferans_422KararliKodVeIzYok(bool taslak)
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("pos.kasiyer");
        var f = await ortam.SatisFiksturuKurAsync();
        var bilinmeyen = Guid.CreateVersion7();

        var istekler = new (string Kod, object Govde)[]
        {
            ("SATIS_DEGISIM", IadeliSatisIstegi(f, taslak, iadeTupTuruId: bilinmeyen)),
            ("SATIS_KALEM", IadeliSatisIstegi(f, taslak, tupTuruId: bilinmeyen)),
            ("SATIS_CARI", IadeliSatisIstegi(f, taslak, musteriId: bilinmeyen)),
        };
        await Assert.AllAsync(istekler, async istek =>
        {
            using var yanit = await ortam.IstekAsync(
                HttpMethod.Post, SatislarYolu, belirtec, istek.Govde, $"sat-{istek.Kod}");
            await HataDogrulaAsync(yanit, HttpStatusCode.UnprocessableEntity, istek.Kod);
        });

        await IzSayilariDogrulaAsync(f, satis: 0, cariHareket: 0);

        // Reddedilen istek idempotency anahtarini harcamaz.
        using var gecerli = await ortam.IstekAsync(
            HttpMethod.Post, SatislarYolu, belirtec, IadeliSatisIstegi(f, taslak), "sat-SATIS_DEGISIM");
        Assert.Equal(HttpStatusCode.Created, gecerli.StatusCode);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SatisYazma_GecersizKimlikAlani_400VeIzYok(bool taslak)
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("pos.kasiyer");
        var f = await ortam.SatisFiksturuKurAsync();

        var istekler = new Dictionary<string, object>
        {
            ["iade-adedi-sifir"] = IadeliSatisIstegi(
                f, taslak, bosIadeMiktari: 0, iadeTupTuruId: f.TupTuruId),
            ["iade-adedi-yok"] = IadeliSatisIstegi(
                f, taslak, bosIadeMiktari: null, iadeTupTuruId: f.TupTuruId),
            ["bos-iade-turu"] = IadeliSatisIstegi(f, taslak, iadeTupTuruId: Guid.Empty),
            ["bos-tup-turu"] = IadeliSatisIstegi(f, taslak, tupTuruId: Guid.Empty),
            ["bos-musteri"] = IadeliSatisIstegi(f, taslak, musteriId: Guid.Empty),
        };
        await Assert.AllAsync(istekler, async istek =>
        {
            using var yanit = await ortam.IstekAsync(
                HttpMethod.Post, SatislarYolu, belirtec, istek.Value, $"sat-{istek.Key}");
            await HataDogrulaAsync(yanit, HttpStatusCode.BadRequest, "VALIDATION_FAILED");
        });

        await IzSayilariDogrulaAsync(f, satis: 0, cariHareket: 0);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SatisYazma_GecersizSatirVeyaOnay_400VeIzYok(bool taslak)
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("pos.kasiyer");
        var f = await ortam.SatisFiksturuKurAsync();

        var istekler = new Dictionary<string, object>
        {
            ["null-kalem"] = NullSatirEkle(IadeliSatisIstegi(f, taslak), "kalemler"),
            ["null-odeme"] = NullSatirEkle(IadeliSatisIstegi(f, taslak), "odemeler"),
            ["iade-adedi-fazla"] = IadeliSatisIstegi(f, taslak, bosIadeMiktari: 3),
            ["bos-onay"] = IadeliSatisIstegi(f, taslak, fiyatOnayKullaniciId: Guid.Empty),
        };
        await Assert.AllAsync(istekler, async istek =>
        {
            using var yanit = await ortam.IstekAsync(
                HttpMethod.Post, SatislarYolu, belirtec, istek.Value, $"sat-{istek.Key}");
            await HataDogrulaAsync(yanit, HttpStatusCode.BadRequest, "VALIDATION_FAILED");
        });

        await IzSayilariDogrulaAsync(f, satis: 0, cariHareket: 0);
    }

    [Fact]
    public async Task SatisTamamlama_IadeAdediSatilanKadar_KabulEdilir()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("pos.kasiyer");
        var f = await ortam.SatisFiksturuKurAsync();

        using var yanit = await ortam.IstekAsync(
            HttpMethod.Post, SatislarYolu, belirtec,
            IadeliSatisIstegi(f, taslak: false, bosIadeMiktari: 2), "sat-iade-esit");
        Assert.Equal(HttpStatusCode.Created, yanit.StatusCode);
        Assert.Equal(2, await Ortam.BakiyeAsync(f, f.AracLokasyonId, StokDurumu.Bos));
    }

    [Fact]
    public async Task SatisTamamlama_GecersizLokasyon_400VeIzYok()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("pos.kasiyer");
        var f = await ortam.SatisFiksturuKurAsync();

        await Assert.AllAsync(GecersizLokasyonlar(f), async lokasyon =>
        {
            using var yanit = await ortam.IstekAsync(
                HttpMethod.Post, SatislarYolu, belirtec,
                IadeliSatisIstegi(
                    f, taslak: false,
                    aracLokasyonId: lokasyon.Arac, musteriLokasyonId: lokasyon.Musteri),
                $"sat-{lokasyon.Ad}");
            await HataDogrulaAsync(yanit, HttpStatusCode.BadRequest, "VALIDATION_FAILED");
        });

        await IzSayilariDogrulaAsync(f, satis: 0, cariHareket: 0);
    }

    // Taslak lokasyonu saklamaz ve kullanmaz; denetim yalniz tamamlamanindir.
    [Fact]
    public async Task SatisTaslak_GecersizLokasyon_YokSayilir()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("pos.kasiyer");
        var f = await ortam.SatisFiksturuKurAsync();

        await Assert.AllAsync(GecersizLokasyonlar(f), async lokasyon =>
        {
            using var yanit = await ortam.IstekAsync(
                HttpMethod.Post, SatislarYolu, belirtec,
                IadeliSatisIstegi(
                    f, taslak: true,
                    aracLokasyonId: lokasyon.Arac, musteriLokasyonId: lokasyon.Musteri),
                $"sat-{lokasyon.Ad}");
            Assert.Equal(HttpStatusCode.Created, yanit.StatusCode);
        });
    }

    [Fact]
    public async Task TaslakTamamlama_GecersizLokasyonVeyaOnay_400VeTaslakKalir()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("pos.kasiyer");
        var f = await ortam.SatisFiksturuKurAsync();
        using var taslak = await ortam.IstekAsync(
            HttpMethod.Post, SatislarYolu, belirtec, IadeliSatisIstegi(f, taslak: true), "sat-taslak");
        var taslakId = (await GovdeAsync(taslak)).GetProperty("satisId").GetGuid();

        var istekler = GecersizLokasyonlar(f)
            .ToDictionary(l => l.Ad, l => TamamlamaIstegi(f, l.Arac, l.Musteri));
        istekler["bos-onay"] = TamamlamaIstegi(f, fiyatOnayKullaniciId: Guid.Empty);
        await Assert.AllAsync(istekler, async istek =>
        {
            using var yanit = await ortam.IstekAsync(
                HttpMethod.Post, $"{SatislarYolu}/{taslakId}/tamamla", belirtec,
                istek.Value, $"tamamla-{istek.Key}");
            await HataDogrulaAsync(yanit, HttpStatusCode.BadRequest, "VALIDATION_FAILED");
        });

        await IzSayilariDogrulaAsync(f, satis: 1, cariHareket: 0);
        Assert.Equal(
            "Taslak",
            await TekDegerSorAsync(f.TenantDize, $"SELECT durum FROM tup.satis WHERE id = '{taslakId}'"));
    }

    // Istemci durum + kod ciftini contract'tan okur; donen cift iki ucta da
    // orada yazili olmali.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SatisTamamlama_StokVeKrediReddi_SozlesmedekiKodVeIzYok(bool taslaktan)
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("pos.kasiyer");
        var f = await ortam.SatisFiksturuKurAsync(krediLimiti: 100m);

        var retler = new (string Kod, HttpStatusCode Durum, object Satis, object Tamamlama)[]
        {
            ("STOK_LOKASYON", HttpStatusCode.UnprocessableEntity,
                SatisIstegi(f, taslak: taslaktan, aracLokasyonId: f.TupTuruId),
                TamamlamaIstegi(f, f.TupTuruId)),
            ("STOK_YON", HttpStatusCode.UnprocessableEntity,
                SatisIstegi(f, taslak: taslaktan, aracLokasyonId: f.DepoLokasyonId),
                TamamlamaIstegi(f, f.DepoLokasyonId)),
            ("STOK_YETERSIZ", HttpStatusCode.UnprocessableEntity,
                SatisIstegi(f, miktar: 99, odemeTutari: "49500.00", taslak: taslaktan),
                TamamlamaIstegi(f)),
            ("KREDI_LIMIT_ASIMI", HttpStatusCode.Conflict,
                SatisIstegi(f, odemeTuru: "CARI", taslak: taslaktan),
                TamamlamaIstegi(f)),
        };
        await Assert.AllAsync(retler, async ret =>
        {
            var yol = SatislarYolu;
            var govde = ret.Satis;
            if (taslaktan)
            {
                using var taslak = await ortam.IstekAsync(
                    HttpMethod.Post, SatislarYolu, belirtec, ret.Satis, $"taslak-{ret.Kod}");
                Assert.Equal(HttpStatusCode.Created, taslak.StatusCode);
                yol = $"{SatislarYolu}/{(await GovdeAsync(taslak)).GetProperty("satisId").GetGuid()}/tamamla";
                govde = ret.Tamamlama;
            }

            using var yanit = await ortam.IstekAsync(
                HttpMethod.Post, yol, belirtec, govde, $"sat-{ret.Kod}");
            await HataDogrulaAsync(yanit, ret.Durum, ret.Kod);
            SozlesmeSemasi.HataKoduBeyanliOlmali(
                taslaktan ? "completeDraftSale" : "completeSale", ret.Durum, ret.Kod);
        });

        await IzSayilariDogrulaAsync(f, satis: taslaktan ? retler.Length : 0, cariHareket: 0);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SatisYazma_RezerveAnahtar_SozlesmedekiKodVeIzYok(bool taslak)
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("pos.kasiyer");
        var f = await ortam.SatisFiksturuKurAsync();

        using var yanit = await ortam.IstekAsync(
            HttpMethod.Post, SatislarYolu, belirtec,
            SatisIstegi(f, taslak: taslak), $"satis-ters:{Guid.CreateVersion7()}");
        await HataDogrulaAsync(yanit, HttpStatusCode.UnprocessableEntity, "SATIS_ANAHTAR_REZERVE");
        SozlesmeSemasi.HataKoduBeyanliOlmali(
            "completeSale", HttpStatusCode.UnprocessableEntity, "SATIS_ANAHTAR_REZERVE");

        await IzSayilariDogrulaAsync(f, satis: 0, cariHareket: 0);
    }

    // ---------------- ortam ----------------

    // Satis reddinin tenant DB'de iz birakmadigini dogrular: kasa bos,
    // aractaki 5 dolu yerinde, stok hareketi yalniz fiksturun ikisi,
    // satis/cari yalniz beklenen kadar.
    private static async Task IzSayilariDogrulaAsync(SatisFiksturu f, int satis, int cariHareket)
    {
        Assert.Equal(
            $"{satis}|{cariHareket}|0|2",
            await TekDegerSorAsync(
                f.TenantDize,
                "SELECT concat_ws('|', (SELECT count(*) FROM tup.satis), " +
                "(SELECT count(*) FROM tup.cari_hareket), (SELECT count(*) FROM tup.kasa_hareket), " +
                "(SELECT count(*) FROM tup.stok_hareket))"));
        Assert.Equal(5, await Ortam.BakiyeAsync(f, f.AracLokasyonId, StokDurumu.Dolu));
    }

    private static object Para(string tutar) => new { tutar, paraBirimi = "TRY" };

    // Istekteki butun para alanlarini tasiyan gecerli istek; taslak ve
    // dogrudan tamamlama ayni govdeyi kullanir.
    private static object ParaliSatisIstegi(
        SatisFiksturu f,
        bool taslak = true,
        string birimFiyat = "500.00",
        string listeBirimFiyati = "500.00",
        string depozitoBirimTutari = "0.00",
        string odemeTutari = "1000.00",
        string indirimTutari = "0.00",
        string? indirimGerekcesi = null) => new
        {
            taslak,
            musteriId = f.MusteriId,
            aracLokasyonId = taslak ? (Guid?)null : f.AracLokasyonId,
            musteriLokasyonId = taslak ? (Guid?)null : f.MusteriLokasyonId,
            kasaId = taslak ? (Guid?)null : f.KasaId,
            subeId = taslak ? (Guid?)null : f.SubeId,
            kalemler = new[]
            {
                new
                {
                    tupTuruId = f.TupTuruId,
                    miktar = 2,
                    birimFiyat = Para(birimFiyat),
                    listeBirimFiyati = Para(listeBirimFiyati),
                    depozitoBirimTutari = Para(depozitoBirimTutari),
                },
            },
            odemeler = new[] { new { odemeTuru = "NAKIT", tutar = Para(odemeTutari) } },
            indirimTutari = Para(indirimTutari),
            indirimGerekcesi,
        };

    // Bos iade tasiyan tek kalemli istek; verilmeyen referans gecerlidir.
    private static object IadeliSatisIstegi(
        SatisFiksturu f,
        bool taslak,
        Guid? musteriId = null,
        Guid? tupTuruId = null,
        int? bosIadeMiktari = 1,
        Guid? iadeTupTuruId = null,
        Guid? aracLokasyonId = null,
        Guid? musteriLokasyonId = null,
        Guid? fiyatOnayKullaniciId = null) => new
        {
            taslak,
            musteriId = musteriId ?? f.MusteriId,
            aracLokasyonId = aracLokasyonId ?? f.AracLokasyonId,
            musteriLokasyonId = musteriLokasyonId ?? f.MusteriLokasyonId,
            fiyatOnayKullaniciId,
            kasaId = f.KasaId,
            subeId = f.SubeId,
            kalemler = new[]
            {
                new
                {
                    tupTuruId = tupTuruId ?? f.TupTuruId,
                    miktar = 2,
                    birimFiyat = Para("500.00"),
                    bosIadeMiktari,
                    iadeTupTuruId,
                },
            },
            odemeler = new[] { new { odemeTuru = "NAKIT", tutar = Para("1000.00") } },
        };

    // Govdenin sonuna null satir ekler; anonim tip dizisi null tasiyamaz.
    private static JsonNode NullSatirEkle(object istek, string liste)
    {
        var govde = JsonSerializer.SerializeToNode(istek)!;
        govde[liste]!.AsArray().Add((JsonNode?)null);
        return govde;
    }

    private static (string Ad, Guid Arac, Guid Musteri)[] GecersizLokasyonlar(SatisFiksturu f) =>
    [
        ("bos-arac", Guid.Empty, f.MusteriLokasyonId),
        ("bos-musteri", f.AracLokasyonId, Guid.Empty),
        ("ayni-lokasyon", f.AracLokasyonId, f.AracLokasyonId),
    ];

    private static object TamamlamaIstegi(
        SatisFiksturu f,
        Guid? aracLokasyonId = null,
        Guid? musteriLokasyonId = null,
        Guid? fiyatOnayKullaniciId = null) => new
        {
            aracLokasyonId = aracLokasyonId ?? f.AracLokasyonId,
            musteriLokasyonId = musteriLokasyonId ?? f.MusteriLokasyonId,
            fiyatOnayKullaniciId,
            kasaId = f.KasaId,
            subeId = f.SubeId,
        };

    private static object SatisIstegi(
        SatisFiksturu f, int miktar = 2,
        string odemeTuru = "NAKIT", string odemeTutari = "1000.00",
        bool taslak = false, Guid? aracLokasyonId = null) => new
        {
            taslak,
            musteriId = f.MusteriId,
            aracLokasyonId = aracLokasyonId ?? f.AracLokasyonId,
            musteriLokasyonId = f.MusteriLokasyonId,
            kasaId = f.KasaId,
            subeId = f.SubeId,
            kalemler = new[]
        {
            new
            {
                tupTuruId = f.TupTuruId,
                miktar,
                birimFiyat = new { tutar = "500.00", paraBirimi = "TRY" },
            },
        },
            odemeler = new[]
        {
            new { odemeTuru, tutar = new { tutar = odemeTutari, paraBirimi = "TRY" } },
        },
        };

    private async Task<Ortam> OrtamOlusturAsync()
    {
        var masterDize = await postgreSql.BosVeritabaniOlusturAsync();
        await using (var tenancy = PostgreSqlKonteyneri.BaglamOlustur(masterDize))
        {
            await tenancy.Database.MigrateAsync();
        }

        await using (var identity = PostgreSqlKonteyneri.IdentityBaglamiOlustur(masterDize))
        {
            await identity.Database.MigrateAsync();
        }

        await PostgreSqlKonteyneri.TenancyOkumaYetkisiniUygulaAsync(masterDize);

        var hedef = new NpgsqlConnectionStringBuilder(masterDize);
        var saat = new AyarlanabilirSaat(Simdi);
        var fabrika = new TenantApiFabrikasi(
            masterDize,
            postgreSql.TenancyRuntimeBaglantiDizesi(masterDize),
            $"{hedef.Host}:{hedef.Port}",
            hedef.Password!,
            saat);
        return new Ortam(postgreSql, masterDize, fabrika, fabrika.CreateClient(), saat);
    }

    private static async Task<JsonElement> GovdeAsync(HttpResponseMessage yanit)
    {
        Assert.Equal("application/json", yanit.Content.Headers.ContentType?.MediaType);
        using var belge = JsonDocument.Parse(await yanit.Content.ReadAsStringAsync());
        return belge.RootElement.Clone();
    }

    private static string[] NullAlanlar(JsonElement govde) =>
        [.. govde.EnumerateObject()
            .Where(alan => alan.Value.ValueKind == JsonValueKind.Null)
            .Select(alan => alan.Name)
            .Order(StringComparer.Ordinal)];

    private static void ZamanDogrula(JsonElement govde, string alan, DateTimeOffset beklenen)
    {
        Assert.True(govde.TryGetProperty(alan, out var deger), $"{alan} yanitta yok: {govde}");
        Assert.Equal(beklenen, deger.GetDateTimeOffset());
    }

    private static async Task<string> TekDegerSorAsync(string dize, string sql)
    {
        await using var baglanti = new NpgsqlConnection(dize);
        await baglanti.OpenAsync();
        await using var komut = new NpgsqlCommand(sql, baglanti);
        return (await komut.ExecuteScalarAsync())?.ToString() ?? string.Empty;
    }

    private static async Task HataDogrulaAsync(HttpResponseMessage yanit, HttpStatusCode durum, string kod)
    {
        Assert.Equal(durum, yanit.StatusCode);
        var govde = await GovdeAsync(yanit);
        Assert.Equal(kod, govde.GetProperty("code").GetString());
        var izKimligi = govde.GetProperty("traceId").GetString();
        Assert.False(string.IsNullOrWhiteSpace(izKimligi));
        Assert.Equal(izKimligi, Assert.Single(yanit.Headers.GetValues("TraceId")));
    }

    private sealed record SatisFiksturu(
        string TenantDize,
        DogrulanmisTenantBaglami TenantBaglami,
        Guid IsletmeId,
        Guid MusteriId,
        Guid TupTuruId,
        Guid DepoLokasyonId,
        Guid AracLokasyonId,
        Guid MusteriLokasyonId,
        Guid SubeId,
        Guid KasaId);

    private sealed class SabitParolaOkuyucu(string parola) : ITenantVeritabaniParolaOkuyucu
    {
        public Task<TenantVeritabaniParolasi> OkuAsync(
            DogrulanmisTenantBaglami tenantBaglami, CancellationToken cancellationToken = default) =>
            Task.FromResult(new TenantVeritabaniParolasi(parola));
    }

    private sealed class TenantApiFabrikasi(
        string masterBaglantiDizesi,
        string tenancyRuntimeDizesi,
        string izinliHedef,
        string tenantDbParolasi,
        AyarlanabilirSaat saat) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("ConnectionStrings:Master", masterBaglantiDizesi);
            builder.UseSetting("ConnectionStrings:TenancyRuntime", tenancyRuntimeDizesi);
            builder.UseSetting("TenantSecret:AllowedTarget", izinliHedef);
            builder.ConfigureTestServices(servisler =>
            {
                servisler.AddSingleton<TimeProvider>(saat);
                servisler.AddScoped<ITenantVeritabaniParolaOkuyucu>(_ => new SabitParolaOkuyucu(tenantDbParolasi));
            });
        }
    }

    private sealed class Ortam(
        PostgreSqlKonteyneri postgreSql,
        string masterDize,
        TenantApiFabrikasi fabrika,
        HttpClient istemci,
        AyarlanabilirSaat saat) : IAsyncDisposable
    {
        public HttpClient Istemci { get; } = istemci;

        public AyarlanabilirSaat Saat { get; } = saat;

        private sealed record TenantHazirligi(
            Guid TenantId, string TenantDize, DogrulanmisTenantBaglami TenantBaglami);

        private TenantHazirligi? _hazirlik;

        private async Task<TenantHazirligi> TenantHazirlaAsync(string? hedefSurum = null)
        {
            if (_hazirlik is not null)
            {
                return _hazirlik;
            }

            var tenant = Tenant.Olustur();
            var tenantDize = await postgreSql.BosVeritabaniOlusturAsync();
            await new SqlTenantMigrationUygulayici(TumAdimlar)
                .UygulaAsync(tenantDize, hedefSurum ?? AccountingMigrationAdimlari.KasaOdemeTuruSurumu);

            var parcali = new NpgsqlConnectionStringBuilder(tenantDize);
            var kayit = TenantVeritabani.Olustur(tenant.Id);
            kayit.BaglantiYaz(parcali.Host!, parcali.Port, parcali.Database!, "postgres");
            await using (var master = PostgreSqlKonteyneri.BaglamOlustur(masterDize))
            {
                master.Add(tenant);
                master.Add(kayit);
                await master.SaveChangesAsync();
            }

            _hazirlik = new TenantHazirligi(
                tenant.Id, tenantDize, SentetikTenantBaglamiCozucu.Coz(tenant));
            return _hazirlik;
        }

        public async Task KullaniciEkleAsync(string kullaniciAdi, Guid tenantId)
        {
            await using var baglam = PostgreSqlKonteyneri.IdentityBaglamiOlustur(masterDize);
            baglam.Add(Kullanici.Olustur(tenantId, kullaniciAdi, Parola));
            await baglam.SaveChangesAsync();
        }

        public async Task<string> KullaniciOturumuAcAsync(string kullaniciAdi, Guid? tenantId = null)
        {
            var id = tenantId ?? (await TenantHazirlaAsync()).TenantId;
            await KullaniciEkleAsync(kullaniciAdi, id);
            using var yanit = await Istemci.PostAsJsonAsync(
                "/api/v1/oturumlar", new { kullaniciAdi, parola = Parola });
            Assert.Equal(HttpStatusCode.Created, yanit.StatusCode);
            return (await GovdeAsync(yanit)).GetProperty("accessToken").GetString()!;
        }

        public async Task OperatorEkleAsync(string kullaniciAdi)
        {
            await using var baglam = PostgreSqlKonteyneri.IdentityBaglamiOlustur(masterDize);
            baglam.Add(SaaSOperatoru.Olustur(kullaniciAdi, Parola));
            await baglam.SaveChangesAsync();
        }

        public async Task<string> OperatorOturumuAcAsync(string kullaniciAdi)
        {
            using var yanit = await Istemci.PostAsJsonAsync(
                OperatorOturumYolu, new { kullaniciAdi, parola = Parola });
            Assert.Equal(HttpStatusCode.Created, yanit.StatusCode);
            return (await GovdeAsync(yanit)).GetProperty("accessToken").GetString()!;
        }

        // Sonraki oturum ve fikstur ayni master DB'de yeni tenant'ta acilir.
        public void YeniTenantaGec() => _hazirlik = null;

        public async Task<Guid> KasaEkleAsync(SatisFiksturu f, string ad, bool pasif = false)
        {
            var isletmeId = Guid.Parse(await TekDegerSorAsync(
                f.TenantDize, "SELECT id FROM tup.isletme"));
            var kasa = Kasa.Olustur(isletmeId, f.SubeId, ad, Simdi);
            if (pasif)
            {
                kasa.Pasiflestir(Simdi);
            }

            await using var acc = new AccountingTenantVeritabaniBaglami(
                new DbContextOptionsBuilder<AccountingTenantVeritabaniBaglami>()
                    .UseNpgsql(f.TenantDize).Options,
                (await TenantHazirlaAsync()).TenantBaglami);
            acc.Kasalar.Add(kasa);
            await acc.SaveChangesAsync();
            return kasa.Id;
        }

        // Satis fiksturu: isletme + ayarlar, depo/arac/musteri lokasyonlari,
        // tup turu, musteri ve aracta 5 dolu bakiye. hedefSurum verilecekse
        // oturumdan once cagrilir; tenant semasi ilk cagrida kurulur.
        public async Task<SatisFiksturu> SatisFiksturuKurAsync(
            decimal? krediLimiti = null, string? hedefSurum = null)
        {
            var hazirlik = await TenantHazirlaAsync(hedefSurum);
            var tenantDize = hazirlik.TenantDize;
            var tenantBaglami = hazirlik.TenantBaglami;

            var isletme = Isletme.Olustur("Bayii", Simdi);
            var sube = Sube.Olustur(isletme.Id, "Merkez Sube", Simdi);
            var kasa = Kasa.Olustur(isletme.Id, sube.Id, "POS Kasa", Simdi);
            var depo = Depo.Olustur(isletme.Id, null, "Ana Depo", DepoTuru.AnaDepo, Simdi);
            var tupTuru = TupTuru.Olustur(isletme.Id, "12 kg Ev Tupu", "Aygaz", 12m, Simdi);
            var musteri = Musteri.Olustur(
                isletme.Id, MusteriTuru.Bireysel, "Satis Musterisi", null, null, Simdi);

            await using (var ops = new TenantOperationsTenantVeritabaniBaglami(
                new DbContextOptionsBuilder<TenantOperationsTenantVeritabaniBaglami>()
                    .UseNpgsql(tenantDize).Options,
                tenantBaglami))
            {
                ops.Isletmeler.Add(isletme);
                ops.Subeler.Add(sube);
                ops.Depolar.Add(depo);
                ops.IsletmeOperasyonAyarlari.Add(IsletmeOperasyonAyarlari.Olustur(isletme.Id, Simdi));
                await ops.SaveChangesAsync();
            }

            await using (var customers = new CustomersTenantVeritabaniBaglami(
                new DbContextOptionsBuilder<CustomersTenantVeritabaniBaglami>()
                    .UseNpgsql(tenantDize).Options,
                tenantBaglami))
            {
                customers.Musteriler.Add(musteri);
                await customers.SaveChangesAsync();
            }

            await using (var acc = new AccountingTenantVeritabaniBaglami(
                new DbContextOptionsBuilder<AccountingTenantVeritabaniBaglami>()
                    .UseNpgsql(tenantDize).Options,
                tenantBaglami))
            {
                acc.Kasalar.Add(kasa);
                await acc.SaveChangesAsync();
            }

            await using (var cylinders = new CylindersTenantVeritabaniBaglami(
                new DbContextOptionsBuilder<CylindersTenantVeritabaniBaglami>()
                    .UseNpgsql(tenantDize).Options,
                tenantBaglami))
            {
                cylinders.TupTurleri.Add(tupTuru);
                await cylinders.SaveChangesAsync();
            }

            StokLokasyon depoLokasyon, aracLokasyon, musteriLokasyon;
            await using (var envanter = new InventoryTenantVeritabaniBaglami(
                new DbContextOptionsBuilder<InventoryTenantVeritabaniBaglami>()
                    .UseNpgsql(tenantDize).Options,
                tenantBaglami))
            {
                depoLokasyon = StokLokasyon.DepoIcinOlustur(isletme.Id, depo.Id, Simdi);
                aracLokasyon = StokLokasyon.AracIcinOlustur(isletme.Id, Guid.CreateVersion7(), Simdi);
                musteriLokasyon = StokLokasyon.MusteriIcinOlustur(isletme.Id, musteri.Id, Simdi);
                envanter.StokLokasyonlar.AddRange(depoLokasyon, aracLokasyon, musteriLokasyon);
                await envanter.SaveChangesAsync();
                var yazici = new StokHareketYazici(envanter);
                await yazici.YazAsync(
                    isletme.Id, tupTuru.Id, HareketTuru.TedariktenDoluKabul,
                    null, null, depoLokasyon.Id, StokDurumu.Dolu, 5, "kabul-1");
                await yazici.YazAsync(
                    isletme.Id, tupTuru.Id, HareketTuru.DepodanAraca,
                    depoLokasyon.Id, StokDurumu.Dolu, aracLokasyon.Id, StokDurumu.Dolu, 5, "tasima-1");
                await envanter.SaveChangesAsync();
            }

            if (krediLimiti is not null)
            {
                await using var cari = new AccountingTenantVeritabaniBaglami(
                    new DbContextOptionsBuilder<AccountingTenantVeritabaniBaglami>()
                        .UseNpgsql(tenantDize).Options,
                    tenantBaglami);
                cari.MusteriKrediSartlari.Add(
                    MusteriKrediSarti.Olustur(isletme.Id, musteri.Id, krediLimiti.Value, 30, Simdi));
                await cari.SaveChangesAsync();
            }

            return new SatisFiksturu(
                tenantDize, tenantBaglami, isletme.Id, musteri.Id, tupTuru.Id,
                depoLokasyon.Id, aracLokasyon.Id, musteriLokasyon.Id,
                sube.Id, kasa.Id);
        }

        public async Task<Guid> SatisTamamlaAsync(string belirtec, SatisFiksturu f)
        {
            using var yanit = await IstekAsync(
                HttpMethod.Post, SatislarYolu, belirtec, SatisIstegi(f), $"sat-{Guid.NewGuid():N}");
            var govdeMetin = await yanit.Content.ReadAsStringAsync();
            Assert.True(yanit.StatusCode == HttpStatusCode.Created, $"{yanit.StatusCode}: {govdeMetin}");
            return (await GovdeAsync(yanit)).GetProperty("satisId").GetGuid();
        }

        public async Task<JsonElement> SatisDetayAsync(string belirtec, Guid satisId)
        {
            using var yanit = await IstekAsync(HttpMethod.Get, $"{SatislarYolu}/{satisId}", belirtec);
            Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
            var govde = await GovdeAsync(yanit);
            SozlesmeSemasi.UygunOlmali("Satis", govde);
            return govde;
        }

        public static async Task<int> BakiyeAsync(SatisFiksturu f, Guid lokasyonId, StokDurumu durum)
        {
            await using var envanter = new InventoryTenantVeritabaniBaglami(
                new DbContextOptionsBuilder<InventoryTenantVeritabaniBaglami>()
                    .UseNpgsql(f.TenantDize).Options,
                f.TenantBaglami);
            return await envanter.StokBakiyeler
                .Where(b => b.LokasyonId == lokasyonId && b.TupTuruId == f.TupTuruId &&
                    b.StokDurumu == durum)
                .Select(b => (int?)b.Miktar)
                .SingleOrDefaultAsync() ?? 0;
        }

        public async Task<HttpResponseMessage> IstekAsync(
            HttpMethod yontem, string yol, string? belirtec, object? govde = null,
            string? idempotencyAnahtari = null)
        {
            using var istek = new HttpRequestMessage(yontem, yol);
            if (belirtec is not null)
            {
                istek.Headers.Authorization = new AuthenticationHeaderValue("Bearer", belirtec);
            }

            if (idempotencyAnahtari is not null)
            {
                istek.Headers.TryAddWithoutValidation("Idempotency-Key", idempotencyAnahtari);
            }

            if (govde is not null)
            {
                istek.Content = JsonContent.Create(govde);
            }

            return await Istemci.SendAsync(istek);
        }

        public async ValueTask DisposeAsync()
        {
            Istemci.Dispose();
            await fabrika.DisposeAsync();
            NpgsqlConnection.ClearAllPools();
        }
    }
}
