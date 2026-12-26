using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using TupBayiProje.Moduller.Accounting.Altyapi;
using TupBayiProje.Moduller.Customers.Altyapi;
using TupBayiProje.Moduller.Cylinders.Altyapi;
using TupBayiProje.Moduller.Identity.Domain;
using TupBayiProje.Moduller.Inventory.Altyapi;
using TupBayiProje.Moduller.Pricing.Altyapi;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using TupBayiProje.Moduller.Tenancy.Domain;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;
using TupBayiProje.Moduller.Tenancy.Uygulama;
using TupBayiProje.Moduller.TenantOperations.Altyapi;
using TupBayiProje.Moduller.TenantOperations.Domain;
using Xunit;

namespace TupBayiProje.EntegrasyonTests;

// TBP-102 / SOT sozlesme 4-5: musteri/cari uclari gercek tenant DB'ye karsi
// dogrulanir. Tenant DB cozumu uctan uca gercek zincirle calisir
// (tenancy_runtime metadata okuma + izin listesi + parola okuyucu); yalniz
// secret kaynagi testte deterministik stub ile degistirilir.
[Collection(PostgreSqlKoleksiyonu.Ad)]
public sealed class MusteriCariApiEntegrasyonTests(PostgreSqlKonteyneri postgreSql)
{
    private const string Parola = "Guclu-Parola-42!";
    private const string MusterilerYolu = "/api/v1/musteriler";
    private const string OperatorOturumYolu = "/api/v1/operator-oturumlar";

    private static readonly DateTimeOffset Simdi = new(2026, 12, 14, 9, 0, 0, TimeSpan.Zero);

    // ParaTutari.tutar deseni tam iki ondalik ister; tam bicim tablosu
    // ParaTutariBicimTests'tedir.
    private static readonly string[] SozlesmeDisiTutarlar = ["10.005", "10", "1,000.00"];

    // Sozlesme desenine uyar ama numeric(19,4) sutunlarina sigmaz.
    private static readonly string[] VeriSiniriUstuTutarlar =
        ["1000000000000000.00", "79228162514264337593543950335.00"];

    private static readonly IReadOnlyList<TenantMigrationAdimi> TumAdimlar =
    [
        .. TenantOperationsMigrationAdimlari.Adimlar,
        .. CustomersMigrationAdimlari.Adimlar,
        .. PricingMigrationAdimlari.Adimlar,
        .. AccountingMigrationAdimlari.Adimlar,
        .. CylindersMigrationAdimlari.Adimlar,
        .. InventoryMigrationAdimlari.Adimlar,
    ];

    // ---------------- musteri ----------------

    [Fact]
    public async Task MusteriOlusturma_GecerliIstek_201VeDetayGetirilebilir()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("saha.gorev");

        using var yanit = await ortam.IstekAsync(
            HttpMethod.Post, MusterilerYolu, belirtec,
            new { turu = "TICARI", ad = "Kara Market", telefon = "+90 (312) 555 44 33" });
        Assert.Equal(HttpStatusCode.Created, yanit.StatusCode);
        var musteri = await GovdeAsync(yanit);
        Assert.Equal("Kara Market", musteri.GetProperty("ad").GetString());
        Assert.Equal("TICARI", musteri.GetProperty("turu").GetString());
        // Kanonik telefon: yalniz rakamlar kalir.
        Assert.Equal("903125554433", musteri.GetProperty("telefon").GetString());
        Assert.True(musteri.GetProperty("aktifMi").GetBoolean());
        Assert.Equal(1, musteri.GetProperty("version").GetInt32());

        var musteriId = musteri.GetProperty("musteriId").GetGuid();
        using var detay = await ortam.IstekAsync(HttpMethod.Get, $"{MusterilerYolu}/{musteriId}", belirtec);
        Assert.Equal(HttpStatusCode.OK, detay.StatusCode);
        Assert.Equal(musteriId, (await GovdeAsync(detay)).GetProperty("musteriId").GetGuid());
    }

    [Fact]
    public async Task MusteriOlusturma_201_AktifMusteriLokasyonuAcilir()
    {
        // TBP-96 duzeltme kabul 1: gecerli istekle eklenen musterinin tam bir
        // aktif Musteri lokasyonu olur — POS lokasyon listesinde gorunur.
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("saha1");

        var musteriId = await ortam.MusteriOlusturAsync(belirtec, "Ilk Market", "03125554433");

        using var yanit = await ortam.IstekAsync(
            HttpMethod.Get, "/api/v1/stok-lokasyonlar?turu=Musteri&pageSize=100", belirtec);
        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        var lokasyonlar = (await GovdeAsync(yanit)).GetProperty("data");
        var lokasyon = Assert.Single(
            lokasyonlar.EnumerateArray(),
            l => l.GetProperty("musteriId").GetGuid() == musteriId);
        Assert.Equal("MUSTERI", lokasyon.GetProperty("turu").GetString());
    }

    [Fact]
    public async Task MusteriOlusturma_EszamanliAyniTelefon_Tek201TekLokasyon()
    {
        // TBP-96 duzeltme kabul 3: eszamanli iki istekten biri 201, digeri
        // 409 MUSTERI_TELEFON_TEKRAR alir; bir musteri ve bir lokasyon olusur.
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("saha1");

        var gorev1 = ortam.IstekAsync(
            HttpMethod.Post, MusterilerYolu, belirtec,
            new { turu = "TICARI", ad = "Ilk", telefon = "03125554433" });
        var gorev2 = ortam.IstekAsync(
            HttpMethod.Post, MusterilerYolu, belirtec,
            new { turu = "TICARI", ad = "Ikinci", telefon = "03125554433" });
        var yanitlar = await Task.WhenAll(gorev1, gorev2);

        var basarili = Assert.Single(
            yanitlar, y => y.StatusCode == HttpStatusCode.Created);
        var musteriId = (await GovdeAsync(basarili)).GetProperty("musteriId").GetGuid();
        var hatali = Assert.Single(
            yanitlar, y => y.StatusCode == HttpStatusCode.Conflict);
        await HataDogrulaAsync(hatali, HttpStatusCode.Conflict, "MUSTERI_TELEFON_TEKRAR");

        using var yanit = await ortam.IstekAsync(
            HttpMethod.Get, "/api/v1/stok-lokasyonlar?turu=Musteri&pageSize=100", belirtec);
        var lokasyonlar = (await GovdeAsync(yanit)).GetProperty("data");
        Assert.Single(
            lokasyonlar.EnumerateArray(),
            l => l.GetProperty("musteriId").GetGuid() == musteriId);
    }

    [Fact]
    public async Task MusteriOlusturma_AyniTelefonluAktifKayit_409MusteriTelefonTekrar()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("saha.gorev");
        await ortam.MusteriOlusturAsync(belirtec, "Ilk Market", "03125554433");

        using var yanit = await ortam.IstekAsync(
            HttpMethod.Post, MusterilerYolu, belirtec,
            new { turu = "BIREYSEL", ad = "Ikinci Market", telefon = "03125554433" });
        await HataDogrulaAsync(yanit, HttpStatusCode.Conflict, "MUSTERI_TELEFON_TEKRAR");
    }

    [Fact]
    public async Task TelefonlaArama_KanoniklestirilmisTelefon_AktifMusteriyiBulur()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("saha.gorev");
        var musteriId = await ortam.MusteriOlusturAsync(belirtec, "Kara Market", "+90 312 555 44 33");

        using var yanit = await ortam.IstekAsync(
            HttpMethod.Get, $"{MusterilerYolu}?telefon=903125554433", belirtec);
        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        var govde = await GovdeAsync(yanit);
        var kayit = Assert.Single(govde.GetProperty("data").EnumerateArray());
        Assert.Equal(musteriId, kayit.GetProperty("musteriId").GetGuid());
    }

    [Fact]
    public async Task MusteriGuncelleme_VersionAkisi_VeStaleRed()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("saha.gorev");
        var musteriId = await ortam.MusteriOlusturAsync(belirtec, "Kara Market", "03125554433");

        using var stale = await ortam.IstekAsync(
            HttpMethod.Patch, $"{MusterilerYolu}/{musteriId}", belirtec,
            new { version = 42, ad = "Yeni Ad" });
        await HataDogrulaAsync(stale, HttpStatusCode.Conflict, "CONCURRENCY_CONFLICT");

        using var guncel = await ortam.IstekAsync(
            HttpMethod.Patch, $"{MusterilerYolu}/{musteriId}", belirtec,
            new { version = 1, ad = "Yeni Market" });
        Assert.Equal(HttpStatusCode.OK, guncel.StatusCode);
        var govde = await GovdeAsync(guncel);
        Assert.Equal("Yeni Market", govde.GetProperty("ad").GetString());
        Assert.Equal(2, govde.GetProperty("version").GetInt32());
    }

    [Fact]
    public async Task MusteriPasiflestirme_VersionAkisi_TelefonNumarasiSerbestKalir()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("saha.gorev");
        var musteriId = await ortam.MusteriOlusturAsync(belirtec, "Kara Market", "03125554433");

        using var yanit = await ortam.IstekAsync(
            HttpMethod.Post, $"{MusterilerYolu}/{musteriId}/pasiflestirme", belirtec,
            new { version = 1 });
        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        var govde = await GovdeAsync(yanit);
        Assert.False(govde.GetProperty("aktifMi").GetBoolean());
        Assert.Equal(2, govde.GetProperty("version").GetInt32());

        // Uygulanmis pasiflestirmenin retry'i eski version tasir -> 409.
        using var retry = await ortam.IstekAsync(
            HttpMethod.Post, $"{MusterilerYolu}/{musteriId}/pasiflestirme", belirtec,
            new { version = 1 });
        await HataDogrulaAsync(retry, HttpStatusCode.Conflict, "CONCURRENCY_CONFLICT");

        // Pasif kayit numarayi serbest birakir (TBP-98 duplicate policy).
        var yeniId = await ortam.MusteriOlusturAsync(belirtec, "Ayni Telefonlu", "03125554433");
        Assert.NotEqual(musteriId, yeniId);
    }

    [Fact]
    public async Task MusteriUcleri_OperatorBelirteci_403VeTenantTokeniOlmadan_401()
    {
        await using var ortam = await OrtamOlusturAsync();
        await ortam.OperatorEkleAsync("saa.saha");
        var operatorBelirteci = await ortam.OperatorOturumuAcAsync("saa.saha");

        using var operatorYanit = await ortam.IstekAsync(
            HttpMethod.Get, MusterilerYolu + "?telefon=03125554433", operatorBelirteci);
        await HataDogrulaAsync(operatorYanit, HttpStatusCode.Forbidden, "FORBIDDEN");

        using var belirtecsiz = await ortam.IstekAsync(
            HttpMethod.Get, MusterilerYolu + "?telefon=03125554433", null);
        await HataDogrulaAsync(belirtecsiz, HttpStatusCode.Unauthorized, "UNAUTHENTICATED");
    }

    [Fact]
    public async Task BaskaTenantinMusterisi_DetayVeAltKaynaklarda_404()
    {
        await using var ortam = await OrtamOlusturAsync();
        var tenantA = await ortam.TenantHazirlaAsync();
        var belirtecA = await ortam.KullaniciOturumuAcAsync("saha.a", tenantA);
        var musteriId = await ortam.MusteriOlusturAsync(belirtecA, "A Marketi", "03125550001");

        var tenantB = await ortam.TenantHazirlaAsync();
        var belirtecB = await ortam.KullaniciOturumuAcAsync("saha.b", tenantB);

        using var detay = await ortam.IstekAsync(
            HttpMethod.Get, $"{MusterilerYolu}/{musteriId}", belirtecB);
        await HataDogrulaAsync(detay, HttpStatusCode.NotFound, "NOT_FOUND");

        using var ozet = await ortam.IstekAsync(
            HttpMethod.Get, $"{MusterilerYolu}/{musteriId}/cari-ozet", belirtecB);
        await HataDogrulaAsync(ozet, HttpStatusCode.NotFound, "NOT_FOUND");

        // TBP-96 duzeltme kabul 6: A tenant'inda eklenen musteri B
        // tenant'inda lokasyon kaydi uretmez.
        using var lokasyonlar = await ortam.IstekAsync(
            HttpMethod.Get, "/api/v1/stok-lokasyonlar?turu=Musteri&pageSize=100", belirtecB);
        Assert.Equal(HttpStatusCode.OK, lokasyonlar.StatusCode);
        Assert.DoesNotContain(
            (await GovdeAsync(lokasyonlar)).GetProperty("data").EnumerateArray(),
            l => l.GetProperty("musteriId").GetGuid() == musteriId);
    }

    // ---------------- adres ----------------

    [Fact]
    public async Task AdresEkleme_BirincilTekligi_VePasiflestirme()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("saha.gorev");
        var musteriId = await ortam.MusteriOlusturAsync(belirtec, "Kara Market", "03125554433");

        var adresYolu = $"{MusterilerYolu}/{musteriId}/adresler";
        using var ilk = await ortam.IstekAsync(
            HttpMethod.Post, adresYolu, belirtec,
            new { baslik = "Merkez", adresSatiri = "Ataturk Cad. No:25", mahalle = "Merkez Mah.", ilce = "Pendik", il = "Istanbul", birincilMi = true });
        Assert.Equal(HttpStatusCode.Created, ilk.StatusCode);
        var ilkId = (await GovdeAsync(ilk)).GetProperty("adresId").GetGuid();

        using var ikinci = await ortam.IstekAsync(
            HttpMethod.Post, adresYolu, belirtec,
            new { baslik = "Sube", adresSatiri = "Cumhuriyet Cad. No:5", birincilMi = true });
        Assert.Equal(HttpStatusCode.Created, ikinci.StatusCode);
        var ikinciId = (await GovdeAsync(ikinci)).GetProperty("adresId").GetGuid();

        using var liste = await ortam.IstekAsync(HttpMethod.Get, adresYolu, belirtec);
        var adresler = (await GovdeAsync(liste)).GetProperty("data").EnumerateArray().ToList();
        Assert.Equal(2, adresler.Count);
        // Son yazilan birincil; onceki ayni transaction icinde indirilir.
        Assert.True(adresler.First(a => a.GetProperty("adresId").GetGuid() == ikinciId).GetProperty("birincilMi").GetBoolean());
        Assert.False(adresler.First(a => a.GetProperty("adresId").GetGuid() == ilkId).GetProperty("birincilMi").GetBoolean());

        using var silme = await ortam.IstekAsync(HttpMethod.Delete, $"{adresYolu}/{ilkId}", belirtec);
        Assert.Equal(HttpStatusCode.NoContent, silme.StatusCode);
        // Idempotent: zaten pasif adres icin de 204.
        using var tekrar = await ortam.IstekAsync(HttpMethod.Delete, $"{adresYolu}/{ilkId}", belirtec);
        Assert.Equal(HttpStatusCode.NoContent, tekrar.StatusCode);

        using var sonListe = await ortam.IstekAsync(HttpMethod.Get, adresYolu, belirtec);
        Assert.Single((await GovdeAsync(sonListe)).GetProperty("data").EnumerateArray());
    }

    // ---------------- cari ----------------

    [Fact]
    public async Task CariHareket_BorcVeAlacak_OzetBakiyeyiTuretir()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("saha.gorev");
        var musteriId = await ortam.MusteriOlusturAsync(belirtec, "Kara Market", "03125554433");

        using var borc = await ortam.CariHareketAsync(belirtec, musteriId, "BORC", "100.00", "k-1");
        Assert.Equal(HttpStatusCode.Created, borc.StatusCode);
        Assert.Equal("100.00", (await GovdeAsync(borc)).GetProperty("tutar").GetProperty("tutar").GetString());

        using var alacak = await ortam.CariHareketAsync(belirtec, musteriId, "ALACAK", "40.00", "k-2");
        Assert.Equal(HttpStatusCode.Created, alacak.StatusCode);

        using var ozet = await ortam.IstekAsync(
            HttpMethod.Get, $"{MusterilerYolu}/{musteriId}/cari-ozet", belirtec);
        Assert.Equal(HttpStatusCode.OK, ozet.StatusCode);
        var govde = await GovdeAsync(ozet);
        Assert.Equal("60.00", govde.GetProperty("acikBakiye").GetProperty("tutar").GetString());
        Assert.Equal("TRY", govde.GetProperty("acikBakiye").GetProperty("paraBirimi").GetString());
        Assert.Equal("LIMIT_TANIMLI_DEGIL", govde.GetProperty("krediDurumu").GetString());

        using var hareketler = await ortam.IstekAsync(
            HttpMethod.Get, $"{MusterilerYolu}/{musteriId}/cari-hareketler", belirtec);
        Assert.Equal(2, (await GovdeAsync(hareketler)).GetProperty("pagination").GetProperty("totalItems").GetInt32());
    }

    [Fact]
    public async Task CariHareket_Idempotency_TekKayitVePayloadCakismasi()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("saha.gorev");
        var musteriId = await ortam.MusteriOlusturAsync(belirtec, "Kara Market", "03125554433");

        using var ilk = await ortam.CariHareketAsync(belirtec, musteriId, "BORC", "100.00", "anahtar-1");
        Assert.Equal(HttpStatusCode.Created, ilk.StatusCode);
        var hareketId = (await GovdeAsync(ilk)).GetProperty("hareketId").GetGuid();

        // Ayni key + ayni payload: kayitli sonuc ikinci etki olmadan doner.
        using var replay = await ortam.CariHareketAsync(belirtec, musteriId, "BORC", "100.00", "anahtar-1");
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        Assert.Equal(hareketId, (await GovdeAsync(replay)).GetProperty("hareketId").GetGuid());

        // Ayni key + farkli payload: kararli conflict.
        using var cakisma = await ortam.CariHareketAsync(belirtec, musteriId, "BORC", "200.00", "anahtar-1");
        await HataDogrulaAsync(cakisma, HttpStatusCode.Conflict, "IDEMPOTENCY_CONFLICT");

        // Ayni key + ayni tur/tutar ama baska musteri: kayit baska musteriye
        // ait oldugundan replay sayilmaz -> conflict (veri sizintisi yok).
        var digerMusteriId = await ortam.MusteriOlusturAsync(belirtec, "Diger Market", "03125554455");
        using var baskaMusteri = await ortam.CariHareketAsync(belirtec, digerMusteriId, "BORC", "100.00", "anahtar-1");
        await HataDogrulaAsync(baskaMusteri, HttpStatusCode.Conflict, "IDEMPOTENCY_CONFLICT");

        using var hareketler = await ortam.IstekAsync(
            HttpMethod.Get, $"{MusterilerYolu}/{musteriId}/cari-hareketler", belirtec);
        Assert.Single((await GovdeAsync(hareketler)).GetProperty("data").EnumerateArray());
    }

    [Fact]
    public async Task CariHareket_IdempotencyAnahtariEksik_400()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("saha.gorev");
        var musteriId = await ortam.MusteriOlusturAsync(belirtec, "Kara Market", "03125554433");

        using var yanit = await ortam.IstekAsync(
            HttpMethod.Post, $"{MusterilerYolu}/{musteriId}/cari-hareketler", belirtec,
            new { turu = "BORC", tutar = new { tutar = "100.00", paraBirimi = "TRY" } });
        await HataDogrulaAsync(yanit, HttpStatusCode.BadRequest, "VALIDATION_FAILED");
    }

    [Theory]
    [InlineData("satis-cari:0199:tahsilat:1")]
    [InlineData("satis-ters:0199:borc")]
    [InlineData("tahsilat:0199:1")]
    public async Task CariHareket_SistemeAyrilmisAnahtar_400(string anahtar)
    {
        // Bu onekler satis/teslimat/tahsilat posting'lerinin belge
        // kimligini tasir; elle yazilan kayit onlari taklit edemez.
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("saha.gorev");
        var musteriId = await ortam.MusteriOlusturAsync(belirtec, "Kara Market", "03125554433");
        using var borc = await ortam.CariHareketAsync(belirtec, musteriId, "BORC", "100.00", "k-1");
        var hareketId = (await GovdeAsync(borc)).GetProperty("hareketId").GetGuid();

        using var hareket = await ortam.CariHareketAsync(belirtec, musteriId, "ALACAK", "50.00", anahtar);
        await HataDogrulaAsync(hareket, HttpStatusCode.BadRequest, "VALIDATION_FAILED");

        using var ters = await ortam.IstekAsync(
            HttpMethod.Post, $"{MusterilerYolu}/{musteriId}/cari-hareketler/{hareketId}/ters-kayit",
            belirtec, null, anahtar);
        await HataDogrulaAsync(ters, HttpStatusCode.BadRequest, "VALIDATION_FAILED");
    }

    [Fact]
    public async Task CariHareket_SifirTutarVeGecersizTuru_400()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("saha.gorev");
        var musteriId = await ortam.MusteriOlusturAsync(belirtec, "Kara Market", "03125554433");

        // tutar > 0 zorunlu (ck_cari_tutar'in API karsiligi); turu kapali kume.
        foreach (var govde in new object[]
        {
            new { turu = "BORC", tutar = new { tutar = "0.00", paraBirimi = "TRY" } },
            new { turu = "BORC", tutar = new { tutar = "-5.00", paraBirimi = "TRY" } },
            new { turu = "KREDI", tutar = new { tutar = "10.00", paraBirimi = "TRY" } },
            new { turu = "BORC", tutar = new { tutar = "10.00", paraBirimi = "USD" } },
        })
        {
            using var yanit = await ortam.IstekAsync(
                HttpMethod.Post, $"{MusterilerYolu}/{musteriId}/cari-hareketler", belirtec,
                govde, Guid.NewGuid().ToString("N"));
            await HataDogrulaAsync(yanit, HttpStatusCode.BadRequest, "VALIDATION_FAILED");
        }
    }

    [Fact]
    public async Task CariHareket_SozlesmeDisiTutarBicimi_400VeDeftereYazmaz()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("saha.gorev");
        var musteriId = await ortam.MusteriOlusturAsync(belirtec, "Kara Market", "03125554433");

        await Assert.AllAsync(SozlesmeDisiTutarlar, async tutar =>
        {
            using var yanit = await ortam.CariHareketAsync(
                belirtec, musteriId, "BORC", tutar, Guid.NewGuid().ToString("N"));
            await HataDogrulaAsync(yanit, HttpStatusCode.BadRequest, "VALIDATION_FAILED");
        });

        using var hareketler = await ortam.IstekAsync(
            HttpMethod.Get, $"{MusterilerYolu}/{musteriId}/cari-hareketler", belirtec);
        Assert.Empty((await GovdeAsync(hareketler)).GetProperty("data").EnumerateArray());
    }

    [Fact]
    public async Task KrediSarti_SozlesmeDisiLimitBicimi_400()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("saha.gorev");
        var musteriId = await ortam.MusteriOlusturAsync(belirtec, "Kara Market", "03125554433");

        await Assert.AllAsync(SozlesmeDisiTutarlar, async tutar =>
        {
            using var yanit = await ortam.IstekAsync(
                HttpMethod.Put, $"{MusterilerYolu}/{musteriId}/kredi-sarti", belirtec,
                new { krediLimiti = new { tutar, paraBirimi = "TRY" }, vadeGunu = (int?)null });
            await HataDogrulaAsync(yanit, HttpStatusCode.BadRequest, "VALIDATION_FAILED");
        });
    }

    [Fact]
    public async Task CariHareket_VeriSiniriniAsanTutar_400VeDeftereYazmaz()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("saha.gorev");
        var musteriId = await ortam.MusteriOlusturAsync(belirtec, "Kara Market", "03125554433");

        await Assert.AllAsync(VeriSiniriUstuTutarlar, async tutar =>
        {
            using var yanit = await ortam.CariHareketAsync(
                belirtec, musteriId, "BORC", tutar, Guid.NewGuid().ToString("N"));
            await HataDogrulaAsync(yanit, HttpStatusCode.BadRequest, "VALIDATION_FAILED");
        });

        using var hareketler = await ortam.IstekAsync(
            HttpMethod.Get, $"{MusterilerYolu}/{musteriId}/cari-hareketler", belirtec);
        Assert.Empty((await GovdeAsync(hareketler)).GetProperty("data").EnumerateArray());
    }

    [Fact]
    public async Task CariHareket_ToplamVeriSiniriniAsarsa_400VeIlkKayitKalir()
    {
        // Iki tutar da tek basina sinirin icinde; tasan, ayni tx'te
        // guncellenen rapor_cari_bakiye.borc_toplam'dir.
        await using var ortam = await OrtamOlusturAsync();
        var tenantId = await ortam.TenantHazirlaAsync(AccountingMigrationAdimlari.RaporProjectionSurumu);
        var belirtec = await ortam.KullaniciOturumuAcAsync("saha.gorev", tenantId);
        var musteriId = await ortam.MusteriOlusturAsync(belirtec, "Kara Market", "03125554433");
        using var ilk = await ortam.CariHareketAsync(
            belirtec, musteriId, "BORC", "999999999999999.99", "sinir-1");
        Assert.Equal(HttpStatusCode.Created, ilk.StatusCode);

        using var tasan = await ortam.CariHareketAsync(belirtec, musteriId, "BORC", "0.01", "sinir-2");
        await HataDogrulaAsync(tasan, HttpStatusCode.BadRequest, "VALIDATION_FAILED");

        using var ozet = await ortam.IstekAsync(
            HttpMethod.Get, $"{MusterilerYolu}/{musteriId}/cari-ozet", belirtec);
        Assert.Equal(
            "999999999999999.99",
            (await GovdeAsync(ozet)).GetProperty("acikBakiye").GetProperty("tutar").GetString());
    }

    [Fact]
    public async Task KrediSarti_VeriSiniriniAsanLimit_400VeSartDegismez()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("saha.gorev");
        var musteriId = await ortam.MusteriOlusturAsync(belirtec, "Kara Market", "03125554433");
        using var ilk = await SartKurAsync("100.00");
        Assert.Equal(HttpStatusCode.OK, ilk.StatusCode);

        await Assert.AllAsync(VeriSiniriUstuTutarlar, async tutar =>
        {
            using var yanit = await SartKurAsync(tutar);
            await HataDogrulaAsync(yanit, HttpStatusCode.BadRequest, "VALIDATION_FAILED");
        });

        using var ozet = await ortam.IstekAsync(
            HttpMethod.Get, $"{MusterilerYolu}/{musteriId}/cari-ozet", belirtec);
        Assert.Equal(
            "100.00",
            (await GovdeAsync(ozet)).GetProperty("krediLimiti").GetProperty("tutar").GetString());

        Task<HttpResponseMessage> SartKurAsync(string tutar) =>
            ortam.IstekAsync(
                HttpMethod.Put, $"{MusterilerYolu}/{musteriId}/kredi-sarti", belirtec,
                new { krediLimiti = new { tutar, paraBirimi = "TRY" }, vadeGunu = (int?)null });
    }

    [Fact]
    public async Task MusteriOlusturma_BilinmeyenAlan_400()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("saha.gorev");

        // Strict deserializer: contract disi alan sessizce yutulmaz.
        using var yanit = await ortam.IstekAsync(
            HttpMethod.Post, MusterilerYolu, belirtec,
            new { turu = "BIREYSEL", ad = "Kara Market", telefon = "03125554433", bilinmeyenAlan = 1 });
        await HataDogrulaAsync(yanit, HttpStatusCode.BadRequest, "VALIDATION_FAILED");
    }

    [Fact]
    public async Task KrediSarti_VadeGunu_BorcPostingineVadeTarihiYazar()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("saha.gorev");
        var musteriId = await ortam.MusteriOlusturAsync(belirtec, "Kara Market", "03125554433");

        using var sart = await ortam.IstekAsync(
            HttpMethod.Put, $"{MusterilerYolu}/{musteriId}/kredi-sarti", belirtec,
            new { krediLimiti = (object?)null, vadeGunu = (int?)30 });
        Assert.Equal(HttpStatusCode.OK, sart.StatusCode);
        Assert.Equal(30, (await GovdeAsync(sart)).GetProperty("vadeGunu").GetInt32());

        using var borc = await ortam.CariHareketAsync(belirtec, musteriId, "BORC", "100.00", "k-1");
        Assert.Equal(HttpStatusCode.Created, borc.StatusCode);
        var hareket = await GovdeAsync(borc);
        Assert.Equal("2027-01-13", hareket.GetProperty("vadeTarihi").GetString());
        Assert.Equal("VADESI_GELMEMIS", hareket.GetProperty("vadeAsimDilimi").GetString());
    }

    [Fact]
    public async Task CariHareket_IdempotentRetry_LimitDoluncaAsimSayilmaz()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("saha.gorev");
        var musteriId = await ortam.MusteriOlusturAsync(belirtec, "Kara Market", "03125554433");

        using var sart = await ortam.IstekAsync(
            HttpMethod.Put, $"{MusterilerYolu}/{musteriId}/kredi-sarti", belirtec,
            new { krediLimiti = new { tutar = "100.00", paraBirimi = "TRY" }, vadeGunu = (int?)null });
        Assert.Equal(HttpStatusCode.OK, sart.StatusCode);

        using var ilk = await ortam.CariHareketAsync(belirtec, musteriId, "BORC", "100.00", "k-1");
        Assert.Equal(HttpStatusCode.Created, ilk.StatusCode);
        var hareketId = (await GovdeAsync(ilk)).GetProperty("hareketId").GetGuid();

        // Bakiye limiti doldurur; ayni istegin retry'i idempotent replay'dir,
        // tekrarlanan borc sayilmaz — limit asim hatasi vermemeli.
        using var retry = await ortam.CariHareketAsync(belirtec, musteriId, "BORC", "100.00", "k-1");
        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
        Assert.Equal(hareketId, (await GovdeAsync(retry)).GetProperty("hareketId").GetGuid());
    }

    [Fact]
    public async Task KrediSarti_VadeGunuSifir_400()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("saha.gorev");
        var musteriId = await ortam.MusteriOlusturAsync(belirtec, "Kara Market", "03125554433");

        using var yanit = await ortam.IstekAsync(
            HttpMethod.Put, $"{MusterilerYolu}/{musteriId}/kredi-sarti", belirtec,
            new { krediLimiti = (object?)null, vadeGunu = (int?)0 });
        await HataDogrulaAsync(yanit, HttpStatusCode.BadRequest, "VALIDATION_FAILED");
    }

    [Fact]
    public async Task KrediLimitAsimi_OnayPolitikasiZorunlu_409Reddeder()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("saha.gorev");
        var musteriId = await ortam.MusteriOlusturAsync(belirtec, "Kara Market", "03125554433");

        using var sart = await ortam.IstekAsync(
            HttpMethod.Put, $"{MusterilerYolu}/{musteriId}/kredi-sarti", belirtec,
            new { krediLimiti = new { tutar = "100.00", paraBirimi = "TRY" }, vadeGunu = (int?)null });
        Assert.Equal(HttpStatusCode.OK, sart.StatusCode);

        // Isletme operasyon ayari varsayilan: kredi limit asimi yonetici onayi zorunlu.
        using var asim = await ortam.CariHareketAsync(belirtec, musteriId, "BORC", "150.00", "k-1");
        await HataDogrulaAsync(asim, HttpStatusCode.Conflict, "KREDI_LIMIT_ASIMI");

        // Yan etki birakmaz: ozet sifir kalir.
        using var ozet = await ortam.IstekAsync(
            HttpMethod.Get, $"{MusterilerYolu}/{musteriId}/cari-ozet", belirtec);
        var govde = await GovdeAsync(ozet);
        Assert.Equal("0.00", govde.GetProperty("acikBakiye").GetProperty("tutar").GetString());
        Assert.Equal("LIMIT_DAHILINDE", govde.GetProperty("krediDurumu").GetString());
    }

    [Fact]
    public async Task CariHareketTersKayit_TekReversalVeIdempotency()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("saha.gorev");
        var musteriId = await ortam.MusteriOlusturAsync(belirtec, "Kara Market", "03125554433");

        using var borc = await ortam.CariHareketAsync(belirtec, musteriId, "BORC", "100.00", "k-1");
        var hareketId = (await GovdeAsync(borc)).GetProperty("hareketId").GetGuid();
        var tersYolu = $"{MusterilerYolu}/{musteriId}/cari-hareketler/{hareketId}/ters-kayit";

        using var ters = await ortam.IstekAsync(
            HttpMethod.Post, tersYolu, belirtec, null, "t-1");
        Assert.Equal(HttpStatusCode.Created, ters.StatusCode);
        var tersGovde = await GovdeAsync(ters);
        Assert.Equal(hareketId, tersGovde.GetProperty("tersKayitId").GetGuid());
        Assert.Equal("ALACAK", tersGovde.GetProperty("turu").GetString());

        // Ayni key + ayni hedef: replay 200.
        using var replay = await ortam.IstekAsync(HttpMethod.Post, tersYolu, belirtec, null, "t-1");
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);

        // Farkli key ile ikinci reversal: tekil indeks reddeder.
        using var ikinci = await ortam.IstekAsync(HttpMethod.Post, tersYolu, belirtec, null, "t-2");
        await HataDogrulaAsync(ikinci, HttpStatusCode.Conflict, "CARI_ZATEN_TERSLENDI");

        // Bakiye sifirlanir (borc + alacak reversal).
        using var ozet = await ortam.IstekAsync(
            HttpMethod.Get, $"{MusterilerYolu}/{musteriId}/cari-ozet", belirtec);
        Assert.Equal("0.00", (await GovdeAsync(ozet)).GetProperty("acikBakiye").GetProperty("tutar").GetString());
    }

    // ---------------- ortam ----------------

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

        // Tum tenant veritabanlari ayni konteynerde acildigindan izin listesi
        // ve parola tum TenantHazirlaAsync cagrilari icin gecerlidir.
        var hedef = new NpgsqlConnectionStringBuilder(masterDize);
        var saat = new AyarlanabilirSaat(Simdi);
        var fabrika = new TenantApiFabrikasi(
            masterDize,
            postgreSql.TenancyRuntimeBaglantiDizesi(masterDize),
            $"{hedef.Host}:{hedef.Port}",
            hedef.Password!,
            saat);
        return new Ortam(postgreSql, masterDize, fabrika, fabrika.CreateClient());
    }

    private static async Task<JsonElement> GovdeAsync(HttpResponseMessage yanit)
    {
        Assert.Equal("application/json", yanit.Content.Headers.ContentType?.MediaType);
        using var belge = JsonDocument.Parse(await yanit.Content.ReadAsStringAsync());
        return belge.RootElement.Clone();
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

    // Tenant DB parolasinin test kaynagi: secret okuma yolunun denetimli
    // karsisigini degil, sinirin kendisini degistirir — cozucu zincirinin
    // geri kalan tum katmanlari gercek kalir.
    private sealed class SabitParolaOkuyucu(string parola) : ITenantVeritabaniParolaOkuyucu
    {
        public Task<TenantVeritabaniParolasi> OkuAsync(
            DogrulanmisTenantBaglami tenantBaglami, CancellationToken cancellationToken = default) =>
            Task.FromResult(new TenantVeritabaniParolasi(parola));
    }

    // Gercek API host'u: gercek Master + TenancyRuntime baglantisi, secret
    // izin listesi ve test parola okuyucusu.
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
        HttpClient istemci) : IAsyncDisposable
    {
        public HttpClient Istemci { get; } = istemci;

        // Fiziksel tenant DB acar, tum modul semalarini uygular, Master'a
        // baglanti metadata'sini yazar ve isletme + operasyon ayarlarini eker.
        public async Task<Guid> TenantHazirlaAsync(string? hedefSurum = null)
        {
            var tenant = Tenant.Olustur();
            var tenantDize = await postgreSql.BosVeritabaniOlusturAsync();
            await new SqlTenantMigrationUygulayici(TumAdimlar)
                .UygulaAsync(tenantDize, hedefSurum ?? InventoryMigrationAdimlari.MusteriLokasyonBackfillSurumu);

            var parcali = new NpgsqlConnectionStringBuilder(tenantDize);
            var kayit = TenantVeritabani.Olustur(tenant.Id);
            kayit.BaglantiYaz(parcali.Host!, parcali.Port, parcali.Database!, "postgres");
            await using (var master = PostgreSqlKonteyneri.BaglamOlustur(masterDize))
            {
                master.Add(tenant);
                master.Add(kayit);
                await master.SaveChangesAsync();
            }

            var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(tenant);
            await using var ops = new TenantOperationsTenantVeritabaniBaglami(
                new DbContextOptionsBuilder<TenantOperationsTenantVeritabaniBaglami>()
                    .UseNpgsql(tenantDize).Options,
                tenantBaglami);
            var isletme = Isletme.Olustur("Bayii", Simdi);
            ops.Isletmeler.Add(isletme);
            ops.IsletmeOperasyonAyarlari.Add(IsletmeOperasyonAyarlari.Olustur(isletme.Id, Simdi));
            await ops.SaveChangesAsync();
            return tenant.Id;
        }

        public async Task KullaniciEkleAsync(string kullaniciAdi, Guid tenantId)
        {
            await using var baglam = PostgreSqlKonteyneri.IdentityBaglamiOlustur(masterDize);
            baglam.Add(Kullanici.Olustur(tenantId, kullaniciAdi, Parola));
            await baglam.SaveChangesAsync();
        }

        public async Task<string> KullaniciOturumuAcAsync(string kullaniciAdi, Guid? tenantId = null)
        {
            var id = tenantId ?? await TenantHazirlaAsync();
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

        public async Task<Guid> MusteriOlusturAsync(string belirtec, string ad, string telefon)
        {
            using var yanit = await IstekAsync(
                HttpMethod.Post, MusterilerYolu, belirtec,
                new { turu = "TICARI", ad, telefon });
            Assert.Equal(HttpStatusCode.Created, yanit.StatusCode);
            return (await GovdeAsync(yanit)).GetProperty("musteriId").GetGuid();
        }

        public Task<HttpResponseMessage> CariHareketAsync(
            string belirtec, Guid musteriId, string turu, string tutar, string anahtar) =>
            IstekAsync(
                HttpMethod.Post, $"{MusterilerYolu}/{musteriId}/cari-hareketler", belirtec,
                new { turu, tutar = new { tutar, paraBirimi = "TRY" } }, anahtar);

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
