using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using TupBayiProje.Api;
using TupBayiProje.Moduller.Identity.Altyapi;
using TupBayiProje.Moduller.Identity.Domain;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using TupBayiProje.Moduller.Tenancy.Domain;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;
using Xunit;

namespace TupBayiProje.EntegrasyonTests;

// TBP-249 login/getCurrentSession/logout/revokeSession (contracts/openapi.json): gercek HTTP host + gercek PostgreSQL.
// Tenant yalniz Identity kaydindan sunucuda cozulur ve Tenancy kaydiyla dogrulanir; her hata fail-closed.
[Collection(PostgreSqlKoleksiyonu.Ad)]
public sealed class OturumApiEntegrasyonTests(PostgreSqlKonteyneri postgreSql)
{
    private const string Parola = "dogru-at-pil-zimba";
    private const string OturumlarYolu = "/api/v1/oturumlar";
    private const string MevcutOturumYolu = "/api/v1/oturumlar/mevcut";
    private const string ParolaYolu = "/api/v1/oturumlar/mevcut/parola";

    [Fact]
    public async Task Login_DogruKimlik_201VeIstemciyeYalnizBelirtecVerilirSunucudaOzetSaklanir()
    {
        await using var ortam = await OrtamOlusturAsync();
        await ortam.KullaniciEkleAsync("bayi.yonetici", await ortam.TenantEkleAsync());

        using var yanit = await ortam.GirisAsync("  Bayi.Yonetici ", Parola);

        Assert.Equal(HttpStatusCode.Created, yanit.StatusCode);
        Assert.True(yanit.Headers.CacheControl?.NoStore);
        Assert.False(string.IsNullOrWhiteSpace(Assert.Single(yanit.Headers.GetValues("TraceId"))));
        var govde = await GovdeAsync(yanit);
        Assert.Equal(["accessToken", "oturumId", "sonaErmeZamaniUtc", "tokenType"], AlanAdlari(govde));
        Assert.Equal("Bearer", govde.GetProperty("tokenType").GetString());
        var belirtec = govde.GetProperty("accessToken").GetString()!;
        Assert.Equal(ortam.Saat.GetUtcNow().AddHours(8), govde.GetProperty("sonaErmeZamaniUtc").GetDateTimeOffset());

        await using var baglam = PostgreSqlKonteyneri.IdentityBaglamiOlustur(ortam.BaglantiDizesi);
        var oturum = await baglam.Set<KullaniciOturumu>().SingleAsync();
        Assert.Equal(govde.GetProperty("oturumId").GetGuid(), oturum.Id);
        Assert.Equal(KullaniciOturumu.BelirtecOzetiHesapla(belirtec), oturum.BelirtecOzeti);
        Assert.Equal(0L, await SkalerAsync<long>(
            ortam.BaglantiDizesi,
            "SELECT count(*) FROM master.kullanici_oturumu WHERE encode(belirtec_ozeti, 'escape') LIKE '%' || $1 || '%'",
            belirtec));
    }

    [Theory]
    [InlineData("bayi", "yanlis-parola-deneme")]
    [InlineData("olmayan.kullanici", Parola)]
    [InlineData("gecersiz kullanici adi", Parola)]
    [InlineData("bayi", "kisa")]
    public async Task Login_KimlikHatasi_AyirtEdilemezGenel401VeOturumAcilmaz(string kullaniciAdi, string parola)
    {
        await using var ortam = await OrtamOlusturAsync();
        await ortam.KullaniciEkleAsync("bayi", await ortam.TenantEkleAsync());

        using var yanit = await ortam.GirisAsync(kullaniciAdi, parola);

        await GenelKimlikHatasiDogrulaAsync(yanit);
        Assert.Equal(0L, await OturumSayisiAsync(ortam.BaglantiDizesi));
    }

    [Fact]
    public async Task Login_AzamiUzunlukUstuParola_Genel401()
    {
        await using var ortam = await OrtamOlusturAsync();
        await ortam.KullaniciEkleAsync("bayi", await ortam.TenantEkleAsync());

        using var yanit = await ortam.GirisAsync("bayi", Parola + new string('x', ParolaOzetleyici.AzamiParolaUzunlugu));

        await GenelKimlikHatasiDogrulaAsync(yanit);
    }

    [Fact]
    public async Task Login_KullanicininTenantKaydiYok_FailClosedGenel401VeOturumAcilmaz()
    {
        await using var ortam = await OrtamOlusturAsync();
        await ortam.KullaniciEkleAsync("bayi", Guid.CreateVersion7());

        using var yanit = await ortam.GirisAsync("bayi", Parola);

        await GenelKimlikHatasiDogrulaAsync(yanit);
        Assert.Equal(0L, await OturumSayisiAsync(ortam.BaglantiDizesi));
    }

    [Theory]
    [InlineData("""{"kullaniciAdi":"bayi","parola":"dogru-at-pil-zimba","tenantId":"0199d0a0-0000-7000-8000-000000000000"}""")]
    [InlineData("""{"kullaniciAdi":"bayi"}""")]
    [InlineData("""{"kullaniciAdi":null,"parola":"dogru-at-pil-zimba"}""")]
    [InlineData("""{"kullaniciAdi":"","parola":"dogru-at-pil-zimba"}""")]
    [InlineData("""{"kullaniciAdi":"bayi","parola":""}""")]
    [InlineData("""{"kullaniciAdi":"bayi","parola":"x","parola":"dogru-at-pil-zimba"}""")]
    [InlineData("""{"kullaniciAdi":"bayi","parola":1}""")]
    [InlineData("""[]""")]
    [InlineData("""bozuk""")]
    public async Task Login_SozlesmeDisiGovde_400VeOturumAcilmaz(string json)
    {
        await using var ortam = await OrtamOlusturAsync();
        await ortam.KullaniciEkleAsync("bayi", await ortam.TenantEkleAsync());

        using var yanit = await ortam.Istemci.PostAsync(
            OturumlarYolu, new StringContent(json, Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, yanit.StatusCode);
        Assert.Equal("VALIDATION_FAILED", (await HataDogrulaAsync(yanit)).Kod);
        Assert.Equal(0L, await OturumSayisiAsync(ortam.BaglantiDizesi));
    }

    // Gecerli kimlik bosluk dolgusuyla siniri asar: 413 degil sozlesmedeki 400; Content-Length'li ve chunked govde.
    [Theory]
    [InlineData(OturumUclari.AzamiGirisGovdesiBayti, true, HttpStatusCode.Created)]
    [InlineData(OturumUclari.AzamiGirisGovdesiBayti + 1, true, HttpStatusCode.BadRequest)]
    [InlineData(OturumUclari.AzamiGirisGovdesiBayti + 1, false, HttpStatusCode.BadRequest)]
    [InlineData(1024 * 1024, false, HttpStatusCode.BadRequest)]
    public async Task Login_GovdeBoyutSiniri_AsanGovde400VeOturumAcilmaz(int bayt, bool uzunlukBilinir, HttpStatusCode beklenen)
    {
        await using var ortam = await OrtamOlusturAsync();
        await ortam.KullaniciEkleAsync("bayi", await ortam.TenantEkleAsync());
        var json = $$"""{"kullaniciAdi":"bayi","parola":"{{Parola}}"}""";
        var govde = Encoding.UTF8.GetBytes(json + new string(' ', bayt - json.Length));
        using HttpContent icerik = uzunlukBilinir ? new ByteArrayContent(govde) : new StreamContent(new UzunluksuzAkis(govde));
        icerik.Headers.ContentType = new MediaTypeHeaderValue("application/json");

        using var yanit = await ortam.Istemci.PostAsync(OturumlarYolu, icerik);

        Assert.Equal(beklenen, yanit.StatusCode);
        if (beklenen == HttpStatusCode.BadRequest)
        {
            Assert.Equal("VALIDATION_FAILED", (await HataDogrulaAsync(yanit)).Kod);
            Assert.Equal(0L, await OturumSayisiAsync(ortam.BaglantiDizesi));
        }
    }

    [Fact]
    public async Task Login_JsonDisiIcerikTuru_400()
    {
        await using var ortam = await OrtamOlusturAsync();

        using var yanit = await ortam.Istemci.PostAsync(
            OturumlarYolu, new StringContent("""{"kullaniciAdi":"bayi","parola":"x"}""", Encoding.UTF8, "text/plain"));

        Assert.Equal(HttpStatusCode.BadRequest, yanit.StatusCode);
        Assert.Equal("VALIDATION_FAILED", (await HataDogrulaAsync(yanit)).Kod);
    }

    [Fact]
    public async Task Login_BasariliGiris_BasarisizSayaciniSifirlar()
    {
        await using var ortam = await OrtamOlusturAsync();
        await ortam.KullaniciEkleAsync("bayi", await ortam.TenantEkleAsync());

        for (var i = 0; i < Kullanici.AzamiBasarisizGiris - 1; i++)
        {
            using var hatali = await ortam.GirisAsync("bayi", "yanlis-parola-deneme");
            Assert.Equal(HttpStatusCode.Unauthorized, hatali.StatusCode);
        }

        using var dogru = await ortam.GirisAsync("bayi", Parola);
        Assert.Equal(HttpStatusCode.Created, dogru.StatusCode);
        Assert.Equal((0, (DateTimeOffset?)null), await KilitDurumuAsync(ortam.BaglantiDizesi));
    }

    [Fact]
    public async Task Login_BruteForce_KilittekiHesapDogruParolaylaDaAcilmazSureSonundaAcilir()
    {
        await using var ortam = await OrtamOlusturAsync();
        await ortam.KullaniciEkleAsync("bayi", await ortam.TenantEkleAsync());

        for (var i = 0; i < Kullanici.AzamiBasarisizGiris; i++)
        {
            using var hatali = await ortam.GirisAsync("bayi", "yanlis-parola-deneme");
            await GenelKimlikHatasiDogrulaAsync(hatali);
        }

        using (var kilitli = await ortam.GirisAsync("bayi", Parola))
        {
            await GenelKimlikHatasiDogrulaAsync(kilitli);
        }

        ortam.Saat.Ilerlet(Kullanici.GirisKilidiSuresi - TimeSpan.FromSeconds(1));
        using (var halaKilitli = await ortam.GirisAsync("bayi", Parola))
        {
            await GenelKimlikHatasiDogrulaAsync(halaKilitli);
        }

        Assert.Equal(0L, await OturumSayisiAsync(ortam.BaglantiDizesi));
        ortam.Saat.Ilerlet(TimeSpan.FromSeconds(1));
        using var acik = await ortam.GirisAsync("bayi", Parola);
        Assert.Equal(HttpStatusCode.Created, acik.StatusCode);
    }

    [Fact]
    public async Task Login_EsZamanliBruteForce_DenemeHakkiAtomikAyrilirEsikAsilmaz()
    {
        await using var ortam = await OrtamOlusturAsync();
        await ortam.KullaniciEkleAsync("bayi", await ortam.TenantEkleAsync());

        var yanitlar = await Task.WhenAll(Enumerable.Range(0, 24).Select(_ => ortam.GirisAsync("bayi", "yanlis-parola-deneme")));
        foreach (var yanit in yanitlar)
        {
            using (yanit)
            {
                await GenelKimlikHatasiDogrulaAsync(yanit);
            }
        }

        var (sayac, kilit) = await KilitDurumuAsync(ortam.BaglantiDizesi);
        Assert.Equal(Kullanici.AzamiBasarisizGiris, sayac);
        Assert.Equal(ortam.Saat.GetUtcNow() + Kullanici.GirisKilidiSuresi, kilit);
        using var dogru = await ortam.GirisAsync("bayi", Parola);
        await GenelKimlikHatasiDogrulaAsync(dogru);
    }

    // Dogru parolali giris hakkini ayirip tenant dogrulamasinda beklerken es zamanli hatali denemeler kilidi kurar;
    // bekleyen giris kilidi silip oturum acmamali. Bariyer yalniz ilk tenant dogrulamasini durdurur, sure tahmini yok.
    [Fact]
    public async Task Login_TenantDogrulamasiSirasindaKilitKurulursa_BekleyenDogruGirisKilidiSilmezOturumAcmaz()
    {
        await using var ortam = await OrtamOlusturAsync();
        await ortam.KullaniciEkleAsync("bayi", await ortam.TenantEkleAsync());
        var bariyer = new TenantDogrulamaBariyeri();
        var bariyerliFabrika = ortam.Fabrika.WithWebHostBuilder(builder => builder.ConfigureTestServices(
            servisler => servisler.AddScoped<ITenantKaydiDogrulayici>(sp => new BariyerliTenantDogrulayici(
                new TenantKaydiDogrulayici(sp.GetRequiredService<MasterVeritabaniBaglami>()), bariyer))));
        using var istemci = bariyerliFabrika.CreateClient();

        var bekleyen = istemci.PostAsJsonAsync(OturumlarYolu, new { kullaniciAdi = "bayi", parola = Parola });
        await bariyer.Girildi.Task.WaitAsync(TimeSpan.FromSeconds(30));
        for (var i = 0; i < Kullanici.AzamiBasarisizGiris - 1; i++)
        {
            using var hatali = await istemci.PostAsJsonAsync(
                OturumlarYolu, new { kullaniciAdi = "bayi", parola = "yanlis-parola-deneme" });
            await GenelKimlikHatasiDogrulaAsync(hatali);
        }

        var kilit = (Kullanici.AzamiBasarisizGiris, (DateTimeOffset?)(ortam.Saat.GetUtcNow() + Kullanici.GirisKilidiSuresi));
        Assert.Equal(kilit, await KilitDurumuAsync(ortam.BaglantiDizesi));
        bariyer.Birak.SetResult();

        using (var yanit = await bekleyen)
        {
            await GenelKimlikHatasiDogrulaAsync(yanit);
        }

        Assert.Equal(kilit, await KilitDurumuAsync(ortam.BaglantiDizesi));
        Assert.Equal(0L, await OturumSayisiAsync(ortam.BaglantiDizesi));
        using var sonraki = await istemci.PostAsJsonAsync(OturumlarYolu, new { kullaniciAdi = "bayi", parola = Parola });
        await GenelKimlikHatasiDogrulaAsync(sonraki);
        Assert.Equal(0L, await OturumSayisiAsync(ortam.BaglantiDizesi));
    }

    // Rastgele ad yagmuru hesap kilidine takilmaz; ortak sinir her ad icin PBKDF2 yapan uca ulasan istegi sinirlar.
    // Rate limiting metrigi bu host'un IMeterFactory kapsamiyla suzulur: "acquired" = uca ulasan (hash yapan) istek.
    [Fact]
    public async Task Login_BilinmeyenAdYagmuru_HashIsiSinirlanirReddedilenGenel401NormalOturumCalisir()
    {
        await using var ortam = await OrtamOlusturAsync();
        await ortam.KullaniciEkleAsync("bayi", await ortam.TenantEkleAsync());
        var sonuclar = new System.Collections.Concurrent.ConcurrentDictionary<string, int>();
        using var dinleyici = new MeterListener();
        var olcumFabrikasi = ortam.Fabrika.Services.GetRequiredService<IMeterFactory>();
        dinleyici.InstrumentPublished = (arac, d) =>
        {
            if (arac.Meter.Scope == olcumFabrikasi && arac.Name == "aspnetcore.rate_limiting.requests")
            {
                d.EnableMeasurementEvents(arac);
            }
        };
        dinleyici.SetMeasurementEventCallback<long>((_, deger, etiketler, _) =>
        {
            foreach (var etiket in etiketler)
            {
                if (etiket.Key == "aspnetcore.rate_limiting.result")
                {
                    sonuclar.AddOrUpdate((string)etiket.Value!, (int)deger, (_, eski) => eski + (int)deger);
                }
            }
        });
        dinleyici.Start();

        var (_, belirtec) = await ortam.OturumAcAsync("bayi");
        const int yagmur = GirisHizSiniri.DakikalikIzin + 10;
        for (var i = 0; i < yagmur; i++)
        {
            using var yanit = await ortam.GirisAsync($"yok.{Guid.NewGuid():N}", "yanlis-parola-deneme");
            await GenelKimlikHatasiDogrulaAsync(yanit);
        }

        Assert.Equal(GirisHizSiniri.DakikalikIzin, sonuclar.GetValueOrDefault("acquired"));
        Assert.Equal(yagmur + 1 - GirisHizSiniri.DakikalikIzin, sonuclar.GetValueOrDefault("endpoint_limiter"));

        using (var sinirda = await ortam.GirisAsync("bayi", Parola))
        {
            await GenelKimlikHatasiDogrulaAsync(sinirda);
        }

        Assert.Equal(1L, await OturumSayisiAsync(ortam.BaglantiDizesi));
        Assert.Equal((0, (DateTimeOffset?)null), await KilitDurumuAsync(ortam.BaglantiDizesi));
        using var cikis = await ortam.IstekAsync(HttpMethod.Delete, MevcutOturumYolu, belirtec);
        Assert.Equal(HttpStatusCode.OK, cikis.StatusCode);
    }

    [Fact]
    public async Task Logout_MevcutOturumuKapatir_AyniBelirtecArtik401()
    {
        await using var ortam = await OrtamOlusturAsync();
        await ortam.KullaniciEkleAsync("bayi", await ortam.TenantEkleAsync());
        var (oturumId, belirtec) = await ortam.OturumAcAsync("bayi");
        ortam.Saat.Ilerlet(TimeSpan.FromMinutes(5));

        using var cikis = await ortam.IstekAsync(HttpMethod.Delete, MevcutOturumYolu, belirtec);

        Assert.Equal(HttpStatusCode.OK, cikis.StatusCode);
        var govde = await GovdeAsync(cikis);
        Assert.Equal(oturumId, govde.GetProperty("oturumId").GetGuid());
        Assert.Equal(ortam.Saat.GetUtcNow(), govde.GetProperty("sonlandirmaZamaniUtc").GetDateTimeOffset());
        using var tekrar = await ortam.IstekAsync(HttpMethod.Delete, MevcutOturumYolu, belirtec);
        await GenelKimlikHatasiDogrulaAsync(tekrar);
        using var iptal = await ortam.IstekAsync(HttpMethod.Delete, $"{OturumlarYolu}/{oturumId}", belirtec);
        await GenelKimlikHatasiDogrulaAsync(iptal);
    }

    // getCurrentSession: kayitli istemci oturumu yalniz bu salt-okunur dogrulamayla gecerli sayilir.
    [Fact]
    public async Task MevcutOturum_GecerliBelirtec_200YalnizGuvenliAlanlarOturumuDegistirmez()
    {
        await using var ortam = await OrtamOlusturAsync();
        await ortam.KullaniciEkleAsync("bayi", await ortam.TenantEkleAsync());
        var (oturumId, belirtec) = await ortam.OturumAcAsync("bayi");
        var sonaErme = ortam.Saat.GetUtcNow().AddHours(8);
        ortam.Saat.Ilerlet(TimeSpan.FromMinutes(5));

        using var yanit = await ortam.IstekAsync(HttpMethod.Get, MevcutOturumYolu, belirtec);

        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        Assert.True(yanit.Headers.CacheControl?.NoStore);
        Assert.False(string.IsNullOrWhiteSpace(Assert.Single(yanit.Headers.GetValues("TraceId"))));
        var metin = await yanit.Content.ReadAsStringAsync();
        Assert.DoesNotContain(belirtec, metin, StringComparison.Ordinal);
        var govde = await GovdeAsync(yanit);
        Assert.Equal(["kullaniciId", "oturumId", "sonaErmeZamaniUtc"], AlanAdlari(govde));
        Assert.Equal(oturumId, govde.GetProperty("oturumId").GetGuid());
        Assert.Equal(sonaErme, govde.GetProperty("sonaErmeZamaniUtc").GetDateTimeOffset());
        Assert.Equal(
            await SkalerAsync<Guid>(ortam.BaglantiDizesi, "SELECT kullanici_id FROM master.kullanici_oturumu"),
            govde.GetProperty("kullaniciId").GetGuid());
        Assert.Null(await SkalerAsync<DateTimeOffset?>(ortam.BaglantiDizesi, "SELECT iptal_zamani FROM master.kullanici_oturumu"));

        using var tekrar = await ortam.IstekAsync(HttpMethod.Get, MevcutOturumYolu, belirtec);
        Assert.Equal(HttpStatusCode.OK, tekrar.StatusCode);
    }

    public enum OturumSonu
    {
        Cikis,
        Iptal,
        SureDolumu,
        TenantKaldirildi,
    }

    // Iptal, sure dolumu ve tenant kaydinin kalkmasi ayni genel 401 ile ayirt edilemez; oturum kaydi degismez.
    [Theory]
    [InlineData(OturumSonu.Cikis)]
    [InlineData(OturumSonu.Iptal)]
    [InlineData(OturumSonu.SureDolumu)]
    [InlineData(OturumSonu.TenantKaldirildi)]
    public async Task MevcutOturum_GecersizlesmisOturum_Genel401(OturumSonu son)
    {
        await using var ortam = await OrtamOlusturAsync();
        var tenantId = await ortam.TenantEkleAsync();
        await ortam.KullaniciEkleAsync("bayi", tenantId);
        var (oturumId, belirtec) = await ortam.OturumAcAsync("bayi");
        var (_, digerBelirtec) = await ortam.OturumAcAsync("bayi");
        switch (son)
        {
            case OturumSonu.Cikis:
                using (var cikis = await ortam.IstekAsync(HttpMethod.Delete, MevcutOturumYolu, belirtec))
                {
                    Assert.Equal(HttpStatusCode.OK, cikis.StatusCode);
                }

                break;
            case OturumSonu.Iptal:
                using (var iptal = await ortam.IstekAsync(HttpMethod.Delete, $"{OturumlarYolu}/{oturumId}", digerBelirtec))
                {
                    Assert.Equal(HttpStatusCode.OK, iptal.StatusCode);
                }

                break;
            case OturumSonu.SureDolumu:
                ortam.Saat.Ilerlet(OturumServisi.OturumOmru);
                break;
            case OturumSonu.TenantKaldirildi:
                await KomutCalistirAsync(ortam.BaglantiDizesi, "DELETE FROM master.tenant WHERE id = $1", tenantId);
                break;
        }

        var oncekiIptal = await IptalZamaniAsync(ortam.BaglantiDizesi, oturumId);

        using var yanit = await ortam.IstekAsync(HttpMethod.Get, MevcutOturumYolu, belirtec);

        await GenelKimlikHatasiDogrulaAsync(yanit);
        Assert.Equal("Bearer", Assert.Single(yanit.Headers.WwwAuthenticate).Scheme);
        Assert.Equal(oncekiIptal, await IptalZamaniAsync(ortam.BaglantiDizesi, oturumId));
    }

    // TBP-249 yorum 11285: request'teki tenant baglami yalniz oturumun Identity tenant bagindan, Master kaydi uzerinden
    // tek sorumlu resolver'da cozulur; bearer dogrulamasi ayrica ITenantKaydiDogrulayici ile ikinci kontrol yapmaz.
    [Fact]
    public async Task MevcutOturum_IkiTenant_RequestTenantBaglamiOturumTenantindanTekResolverlaCozulur()
    {
        await using var ortam = await OrtamOlusturAsync();
        var tenantA = await ortam.TenantEkleAsync();
        var tenantB = await ortam.TenantEkleAsync();
        await ortam.KullaniciEkleAsync("bayi.a", tenantA);
        await ortam.KullaniciEkleAsync("bayi.b", tenantB);
        var (_, belirtecA) = await ortam.OturumAcAsync("bayi.a");
        var (_, belirtecB) = await ortam.OturumAcAsync("bayi.b");
        var gozlem = new TenantBaglamiGozlemi();
        using var istemci = ortam.GozlemliIstemci(gozlem);

        foreach (var (belirtec, beklenen) in new[] { (belirtecA, tenantA), (belirtecB, tenantB) })
        {
            using var istek = new HttpRequestMessage(HttpMethod.Get, MevcutOturumYolu);
            istek.Headers.Authorization = new AuthenticationHeaderValue("Bearer", belirtec);
            using var yanit = await istemci.SendAsync(istek);

            Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
            Assert.Equal(beklenen, Assert.Single(gozlem.Al()));
        }

        Assert.Equal(0, gozlem.TenantKaydiSorgusu);
    }

    // TBP-79 kullanici revoke yayilimi: pasif kullanici giris yapamaz; pasifleştirme acik tum
    // oturumlari tek islemde fiziksel iptal eder ve DogrulaAsync'in pasif filtresi es zamanli
    // oturumlari da yakalar. Cihaz revoke kaynagi Licensing'in Cihaz entity'sidir; entity ve
    // oturum-cihaz bagi yoktur, o yari TBP-81 + P08'e ertelidir.
    [Fact]
    public async Task Login_PasifKullanici_Genel401VeOturumAcilmaz()
    {
        await using var ortam = await OrtamOlusturAsync();
        var kullaniciId = await ortam.KullaniciEkleAsync("bayi", await ortam.TenantEkleAsync());
        await ortam.KullaniciPasiflestirAsync(kullaniciId);

        using var yanit = await ortam.GirisAsync("bayi", Parola);

        await GenelKimlikHatasiDogrulaAsync(yanit);
        Assert.Equal(0L, await OturumSayisiAsync(ortam.BaglantiDizesi));
    }

    [Fact]
    public async Task Pasiflestirme_AcikTumOturumlariFizikselIptalEderVeGirisKapanir()
    {
        await using var ortam = await OrtamOlusturAsync();
        var kullaniciId = await ortam.KullaniciEkleAsync("bayi", await ortam.TenantEkleAsync());
        var (oturumA, belirtecA) = await ortam.OturumAcAsync("bayi");
        var (oturumB, belirtecB) = await ortam.OturumAcAsync("bayi");

        var pasif = await ortam.KullaniciPasiflestirAsync(kullaniciId);

        Assert.Equal(ortam.Saat.GetUtcNow(), pasif);
        Assert.NotNull(await IptalZamaniAsync(ortam.BaglantiDizesi, oturumA));
        Assert.NotNull(await IptalZamaniAsync(ortam.BaglantiDizesi, oturumB));

        using var yanit = await ortam.IstekAsync(HttpMethod.Get, MevcutOturumYolu, belirtecA);
        await GenelKimlikHatasiDogrulaAsync(yanit);
        using var giris = await ortam.GirisAsync("bayi", Parola);
        await GenelKimlikHatasiDogrulaAsync(giris);
        _ = belirtecB;
    }

    [Fact]
    public async Task Pasiflestirme_IkinciCagri_IlkZamaniKorurVeEkIptalUretmez()
    {
        await using var ortam = await OrtamOlusturAsync();
        var kullaniciId = await ortam.KullaniciEkleAsync("bayi", await ortam.TenantEkleAsync());
        var (oturumId, _) = await ortam.OturumAcAsync("bayi");
        var ilk = await ortam.KullaniciPasiflestirAsync(kullaniciId);
        var ilkIptal = await IptalZamaniAsync(ortam.BaglantiDizesi, oturumId);
        ortam.Saat.Ilerlet(TimeSpan.FromMinutes(5));

        var ikinci = await ortam.KullaniciPasiflestirAsync(kullaniciId);

        Assert.Equal(ilk, ikinci);
        Assert.Equal(ilkIptal, await IptalZamaniAsync(ortam.BaglantiDizesi, oturumId));
    }

    [Fact]
    public async Task Pasiflestirme_BaskaKullanicininOturumunaDokunmaz()
    {
        await using var ortam = await OrtamOlusturAsync();
        var tenantId = await ortam.TenantEkleAsync();
        var kullaniciA = await ortam.KullaniciEkleAsync("bayi.a", tenantId);
        await ortam.KullaniciEkleAsync("bayi.b", tenantId);
        var (oturumA, _) = await ortam.OturumAcAsync("bayi.a");
        var (_, belirtecB) = await ortam.OturumAcAsync("bayi.b");

        await ortam.KullaniciPasiflestirAsync(kullaniciA);

        Assert.NotNull(await IptalZamaniAsync(ortam.BaglantiDizesi, oturumA));
        using var yanit = await ortam.IstekAsync(HttpMethod.Get, MevcutOturumYolu, belirtecB);
        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
    }

    // Pasiflik kontrolu tenant dogrulamasindan once yapilir; dogrulama beklerken pasifleştirilen hesap
    // kosullu UPDATE'teki PasiflestirmeZamani == null sarti sayesinde oturum acamaz (yarisa dayanikli).
    [Fact]
    public async Task Login_TenantDogrulamasiSirasindaPasifleştirilenHesap_OturumAcmaz()
    {
        await using var ortam = await OrtamOlusturAsync();
        var kullaniciId = await ortam.KullaniciEkleAsync("bayi", await ortam.TenantEkleAsync());
        var bariyer = new TenantDogrulamaBariyeri();
        var bariyerliFabrika = ortam.Fabrika.WithWebHostBuilder(builder => builder.ConfigureTestServices(
            servisler => servisler.AddScoped<ITenantKaydiDogrulayici>(sp => new BariyerliTenantDogrulayici(
                new TenantKaydiDogrulayici(sp.GetRequiredService<MasterVeritabaniBaglami>()), bariyer))));
        using var istemci = bariyerliFabrika.CreateClient();

        var bekleyen = istemci.PostAsJsonAsync(OturumlarYolu, new { kullaniciAdi = "bayi", parola = Parola });
        await bariyer.Girildi.Task.WaitAsync(TimeSpan.FromSeconds(30));

        await ortam.KullaniciPasiflestirAsync(kullaniciId);
        bariyer.Birak.SetResult();

        using var yanit = await bekleyen;
        await GenelKimlikHatasiDogrulaAsync(yanit);
        Assert.Equal(0L, await OturumSayisiAsync(ortam.BaglantiDizesi));
    }

    // Parola dogrulamasi tenant dogrulamasindan once yapilir; dogrulama beklerken parola degistiyse
    // kosullu UPDATE'teki ParolaOzeti korumasi eski parolayla oturum acilmasini engeller.
    [Fact]
    public async Task Login_TenantDogrulamasiSirasindaParolaDegisirse_EskiParolaylaOturumAcmaz()
    {
        await using var ortam = await OrtamOlusturAsync();
        await ortam.KullaniciEkleAsync("bayi", await ortam.TenantEkleAsync());
        var (_, belirtec) = await ortam.OturumAcAsync("bayi");
        var bariyer = new TenantDogrulamaBariyeri();
        var bariyerliFabrika = ortam.Fabrika.WithWebHostBuilder(builder => builder.ConfigureTestServices(
            servisler => servisler.AddScoped<ITenantKaydiDogrulayici>(sp => new BariyerliTenantDogrulayici(
                new TenantKaydiDogrulayici(sp.GetRequiredService<MasterVeritabaniBaglami>()), bariyer))));
        using var istemci = bariyerliFabrika.CreateClient();

        var bekleyen = istemci.PostAsJsonAsync(OturumlarYolu, new { kullaniciAdi = "bayi", parola = Parola });
        await bariyer.Girildi.Task.WaitAsync(TimeSpan.FromSeconds(30));

        using var degistir = await ortam.IstekAsync(
            HttpMethod.Post, ParolaYolu, belirtec,
            new { mevcutParola = Parola, yeniParola = "yeni-at-pil-zimba" });
        Assert.Equal(HttpStatusCode.OK, degistir.StatusCode);
        bariyer.Birak.SetResult();

        using var yanit = await bekleyen;
        await GenelKimlikHatasiDogrulaAsync(yanit);
        // Yalniz test basindaki oturum kalir; eski parolayla yeni oturum acilmadi.
        Assert.Equal(1L, await OturumSayisiAsync(ortam.BaglantiDizesi));
    }

    public enum TenantBagiSonu
    {
        TenantYok,
        TenantUyusmaz,
    }

    // Oturum gecerli kalsa da Identity tenant bagi Master'da karsiligi olmayan tenanta dusunce request tenant
    // baglami kurulmaz; yanit ayirt edilemez genel 401'dir.
    [Theory]
    [InlineData(TenantBagiSonu.TenantYok)]
    [InlineData(TenantBagiSonu.TenantUyusmaz)]
    public async Task MevcutOturum_TenantYokVeyaUyusmaz_TenantBaglamiKurulmazGenel401(TenantBagiSonu son)
    {
        await using var ortam = await OrtamOlusturAsync();
        var tenantA = await ortam.TenantEkleAsync();
        await ortam.TenantEkleAsync();
        await ortam.KullaniciEkleAsync("bayi.a", tenantA);
        var (oturumId, belirtec) = await ortam.OturumAcAsync("bayi.a");
        if (son == TenantBagiSonu.TenantYok)
        {
            await KomutCalistirAsync(ortam.BaglantiDizesi, "DELETE FROM master.tenant WHERE id = $1", tenantA);
        }
        else
        {
            await KomutCalistirAsync(
                ortam.BaglantiDizesi, "UPDATE master.kullanici SET tenant_id = $1", Guid.CreateVersion7());
        }

        var gozlem = new TenantBaglamiGozlemi();
        using var istemci = ortam.GozlemliIstemci(gozlem);
        using var istek = new HttpRequestMessage(HttpMethod.Get, MevcutOturumYolu);
        istek.Headers.Authorization = new AuthenticationHeaderValue("Bearer", belirtec);
        using var yanit = await istemci.SendAsync(istek);

        await GenelKimlikHatasiDogrulaAsync(yanit);
        Assert.Equal("Bearer", Assert.Single(yanit.Headers.WwwAuthenticate).Scheme);
        Assert.Equal([(Guid?)null], gozlem.Al());
        Assert.Null(await IptalZamaniAsync(ortam.BaglantiDizesi, oturumId));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Bearer")]
    [InlineData("Bearer kisa")]
    [InlineData("Basic YmF5aTpkb2dydS1hdC1waWwtemltYmE=")]
    [InlineData("Bearer AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    public async Task MevcutOturum_EksikVeyaYanlisBelirtec_401(string? yetkilendirme)
    {
        await using var ortam = await OrtamOlusturAsync();
        await ortam.KullaniciEkleAsync("bayi", await ortam.TenantEkleAsync());
        await ortam.OturumAcAsync("bayi");
        using var istek = new HttpRequestMessage(HttpMethod.Get, MevcutOturumYolu);
        if (yetkilendirme is not null)
        {
            istek.Headers.TryAddWithoutValidation("Authorization", yetkilendirme);
        }

        using var yanit = await ortam.Istemci.SendAsync(istek);

        await GenelKimlikHatasiDogrulaAsync(yanit);
        Assert.Equal("Bearer", Assert.Single(yanit.Headers.WwwAuthenticate).Scheme);
    }

    [Fact]
    public async Task Bearer_SuresiDolmusOturum_401()
    {
        await using var ortam = await OrtamOlusturAsync();
        await ortam.KullaniciEkleAsync("bayi", await ortam.TenantEkleAsync());
        var (_, belirtec) = await ortam.OturumAcAsync("bayi");

        ortam.Saat.Ilerlet(TimeSpan.FromHours(8));
        using var yanit = await ortam.IstekAsync(HttpMethod.Delete, MevcutOturumYolu, belirtec);

        await GenelKimlikHatasiDogrulaAsync(yanit);
        Assert.Null(await SkalerAsync<DateTimeOffset?>(ortam.BaglantiDizesi, "SELECT iptal_zamani FROM master.kullanici_oturumu"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Bearer")]
    [InlineData("Bearer ")]
    [InlineData("Bearer kisa")]
    [InlineData("Basic YmF5aTpkb2dydS1hdC1waWwtemltYmE=")]
    [InlineData("Bearer AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    public async Task Bearer_EksikVeyaGecersiz_401(string? yetkilendirme)
    {
        await using var ortam = await OrtamOlusturAsync();
        using var istek = new HttpRequestMessage(HttpMethod.Delete, MevcutOturumYolu);
        if (yetkilendirme is not null)
        {
            istek.Headers.TryAddWithoutValidation("Authorization", yetkilendirme);
        }

        using var yanit = await ortam.Istemci.SendAsync(istek);

        await GenelKimlikHatasiDogrulaAsync(yanit);
        Assert.Equal("Bearer", Assert.Single(yanit.Headers.WwwAuthenticate).Scheme);
    }

    [Fact]
    public async Task Bearer_TenantKaydiSonradanKalkarsa_FailClosed401VeIptalYapilmaz()
    {
        await using var ortam = await OrtamOlusturAsync();
        var tenantId = await ortam.TenantEkleAsync();
        await ortam.KullaniciEkleAsync("bayi", tenantId);
        var (_, belirtec) = await ortam.OturumAcAsync("bayi");

        await KomutCalistirAsync(ortam.BaglantiDizesi, "DELETE FROM master.tenant WHERE id = $1", tenantId);
        using var yanit = await ortam.IstekAsync(HttpMethod.Delete, MevcutOturumYolu, belirtec);

        await GenelKimlikHatasiDogrulaAsync(yanit);
        Assert.Null(await SkalerAsync<DateTimeOffset?>(ortam.BaglantiDizesi, "SELECT iptal_zamani FROM master.kullanici_oturumu"));
    }

    [Fact]
    public async Task Revoke_KendiDigerOturumu_IptalEder_TekrarCagriAyniSonucuDoner()
    {
        await using var ortam = await OrtamOlusturAsync();
        await ortam.KullaniciEkleAsync("bayi", await ortam.TenantEkleAsync());
        var (_, cagiranBelirtec) = await ortam.OturumAcAsync("bayi");
        var (hedefId, hedefBelirtec) = await ortam.OturumAcAsync("bayi");
        ortam.Saat.Ilerlet(TimeSpan.FromMinutes(3));
        var iptalZamani = ortam.Saat.GetUtcNow();

        using var ilk = await ortam.IstekAsync(HttpMethod.Delete, $"{OturumlarYolu}/{hedefId}", cagiranBelirtec);
        ortam.Saat.Ilerlet(TimeSpan.FromMinutes(1));
        using var tekrar = await ortam.IstekAsync(HttpMethod.Delete, $"{OturumlarYolu}/{hedefId}", cagiranBelirtec);

        foreach (var yanit in new[] { ilk, tekrar })
        {
            Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
            var govde = await GovdeAsync(yanit);
            Assert.Equal(hedefId, govde.GetProperty("oturumId").GetGuid());
            Assert.Equal(iptalZamani, govde.GetProperty("sonlandirmaZamaniUtc").GetDateTimeOffset());
        }

        using var hedefIle = await ortam.IstekAsync(HttpMethod.Delete, MevcutOturumYolu, hedefBelirtec);
        await GenelKimlikHatasiDogrulaAsync(hedefIle);
    }

    [Fact]
    public async Task Revoke_BaskaTenantBaskaKullaniciVeyaBilinmeyenOturum_404VarlikSizdirmazHedefGecerliKalir()
    {
        await using var ortam = await OrtamOlusturAsync();
        var tenantA = await ortam.TenantEkleAsync();
        await ortam.KullaniciEkleAsync("bayi.a", tenantA);
        await ortam.KullaniciEkleAsync("bayi.a2", tenantA);
        await ortam.KullaniciEkleAsync("bayi.b", await ortam.TenantEkleAsync());
        var (_, cagiranBelirtec) = await ortam.OturumAcAsync("bayi.a");
        var (ayniTenantId, ayniTenantBelirtec) = await ortam.OturumAcAsync("bayi.a2");
        var (baskaTenantId, baskaTenantBelirtec) = await ortam.OturumAcAsync("bayi.b");

        var yanitlar = new List<HataGovdesi>();
        foreach (var hedef in new[] { baskaTenantId, ayniTenantId, Guid.CreateVersion7() })
        {
            using var yanit = await ortam.IstekAsync(HttpMethod.Delete, $"{OturumlarYolu}/{hedef}", cagiranBelirtec);
            Assert.Equal(HttpStatusCode.NotFound, yanit.StatusCode);
            yanitlar.Add(await HataDogrulaAsync(yanit));
        }

        Assert.All(yanitlar, hata => Assert.Equal(("NOT_FOUND", yanitlar[0].Mesaj), (hata.Kod, hata.Mesaj)));
        Assert.Equal(0L, await SkalerAsync<long>(
            ortam.BaglantiDizesi, "SELECT count(*) FROM master.kullanici_oturumu WHERE iptal_zamani IS NOT NULL"));
        foreach (var belirtec in new[] { ayniTenantBelirtec, baskaTenantBelirtec })
        {
            using var hala = await ortam.IstekAsync(HttpMethod.Delete, MevcutOturumYolu, belirtec);
            Assert.Equal(HttpStatusCode.OK, hala.StatusCode);
        }
    }

    [Theory]
    [InlineData("bozuk-kimlik")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public async Task Revoke_GecersizOturumKimligi_400(string oturumId)
    {
        await using var ortam = await OrtamOlusturAsync();
        await ortam.KullaniciEkleAsync("bayi", await ortam.TenantEkleAsync());
        var (_, belirtec) = await ortam.OturumAcAsync("bayi");

        using var yanit = await ortam.IstekAsync(HttpMethod.Delete, $"{OturumlarYolu}/{oturumId}", belirtec);

        Assert.Equal(HttpStatusCode.BadRequest, yanit.StatusCode);
        Assert.Equal("VALIDATION_FAILED", (await HataDogrulaAsync(yanit)).Kod);
    }

    [Fact]
    public async Task Gizlilik_ParolaBelirtecVeBaglantiSirriYanitVeLoglaraSizmaz()
    {
        await using var ortam = await OrtamOlusturAsync();
        await ortam.KullaniciEkleAsync("bayi", await ortam.TenantEkleAsync());
        const string yanlisParola = "sizinti-kontrol-parolasi";

        using var hatali = await ortam.GirisAsync("bayi", yanlisParola);
        var hataMetni = await hatali.Content.ReadAsStringAsync();
        var (oturumId, belirtec) = await ortam.OturumAcAsync("bayi");
        using var iptal = await ortam.IstekAsync(HttpMethod.Delete, $"{OturumlarYolu}/{oturumId}", belirtec);
        using var gecersiz = await ortam.IstekAsync(HttpMethod.Delete, MevcutOturumYolu, belirtec);

        var dbParolasi = new NpgsqlConnectionStringBuilder(ortam.BaglantiDizesi).Password!;
        var loglar = ortam.Fabrika.Kayitlar.TumMetin;
        Assert.NotEmpty(loglar);
        foreach (var sir in new[] { Parola, yanlisParola, belirtec, dbParolasi })
        {
            Assert.DoesNotContain(sir, loglar, StringComparison.Ordinal);
            Assert.DoesNotContain(sir, hataMetni, StringComparison.Ordinal);
        }

        Assert.DoesNotContain("bayi", hataMetni, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ParolaDegistir_Kimliksiz_401()
    {
        await using var ortam = await OrtamOlusturAsync();

        using var yanit = await ortam.IstekAsync(
            HttpMethod.Post, ParolaYolu, belirtec: null, new { mevcutParola = Parola, yeniParola = "yeni-at-pil-zimba" });

        await GenelKimlikHatasiDogrulaAsync(yanit);
    }

    [Fact]
    public async Task ParolaDegistir_YanlisMevcutParola_Genel401VeParolaDegismez()
    {
        await using var ortam = await OrtamOlusturAsync();
        await ortam.KullaniciEkleAsync("bayi", await ortam.TenantEkleAsync());
        var (_, belirtec) = await ortam.OturumAcAsync("bayi");

        using var yanit = await ortam.IstekAsync(
            HttpMethod.Post, ParolaYolu, belirtec, new { mevcutParola = "yanlis-eski-parola", yeniParola = "yeni-at-pil-zimba" });

        await GenelKimlikHatasiDogrulaAsync(yanit);
        using var eskiGiris = await ortam.GirisAsync("bayi", Parola);
        Assert.Equal(HttpStatusCode.Created, eskiGiris.StatusCode);
    }

    // TBP-80 abuse: hatali mevcut parola denemeleri login ile ayni atomik hesap kilidini paylasir.
    // Azami denemede kilit kurulur; kilit penceresinde dogru mevcut parola bile hak ayrilmadan genel 401
    // alir (PBKDF2 calismaz) ve ayni kilit login'i de kapatir. Kilit suresi dolunca akis normale doner.
    [Fact]
    public async Task ParolaDegistir_AzamiYanlisDeneme_LoginKilidiniKurarVeKilitPenceresindeDogruParolaDaReddedilir()
    {
        await using var ortam = await OrtamOlusturAsync();
        await ortam.KullaniciEkleAsync("bayi", await ortam.TenantEkleAsync());
        var (_, belirtec) = await ortam.OturumAcAsync("bayi");

        for (var i = 0; i < Kullanici.AzamiBasarisizGiris; i++)
        {
            using var yanit = await ortam.IstekAsync(
                HttpMethod.Post, ParolaYolu, belirtec,
                new { mevcutParola = $"yanlis-eski-{i}", yeniParola = "yeni-at-pil-zimba" });
            await GenelKimlikHatasiDogrulaAsync(yanit);
        }

        var beklenenKilit = (
            Kullanici.AzamiBasarisizGiris,
            (DateTimeOffset?)(ortam.Saat.GetUtcNow() + Kullanici.GirisKilidiSuresi));
        Assert.Equal(beklenenKilit, await KilitDurumuAsync(ortam.BaglantiDizesi));

        using var dogruDeneme = await ortam.IstekAsync(
            HttpMethod.Post, ParolaYolu, belirtec,
            new { mevcutParola = Parola, yeniParola = "yeni-at-pil-zimba" });
        await GenelKimlikHatasiDogrulaAsync(dogruDeneme);
        using var giris = await ortam.GirisAsync("bayi", Parola);
        await GenelKimlikHatasiDogrulaAsync(giris);
        // Kilit yeni oturum uretmez; yalniz test basindaki mevcut oturum kalir.
        Assert.Equal(1L, await OturumSayisiAsync(ortam.BaglantiDizesi));

        ortam.Saat.Ilerlet(Kullanici.GirisKilidiSuresi + TimeSpan.FromSeconds(1));
        using var kilitSonrasi = await ortam.IstekAsync(
            HttpMethod.Post, ParolaYolu, belirtec,
            new { mevcutParola = Parola, yeniParola = "yeni-at-pil-zimba" });
        Assert.Equal(HttpStatusCode.OK, kilitSonrasi.StatusCode);
        Assert.Equal((0, (DateTimeOffset?)null), await KilitDurumuAsync(ortam.BaglantiDizesi));
    }

    // Basarili degisiklik tuketilen deneme hakkini ve birikmis sayaci sifirlar; kullanici basariyla
    // girdiginde onceki yanlis denemeler kalici ceza uretmez.
    [Fact]
    public async Task ParolaDegistir_Basari_DenemeSayaciniSifirlar()
    {
        await using var ortam = await OrtamOlusturAsync();
        await ortam.KullaniciEkleAsync("bayi", await ortam.TenantEkleAsync());
        var (_, belirtec) = await ortam.OturumAcAsync("bayi");

        for (var i = 0; i < Kullanici.AzamiBasarisizGiris - 1; i++)
        {
            using var yanit = await ortam.IstekAsync(
                HttpMethod.Post, ParolaYolu, belirtec,
                new { mevcutParola = $"yanlis-eski-{i}", yeniParola = "yeni-at-pil-zimba" });
            await GenelKimlikHatasiDogrulaAsync(yanit);
        }

        Assert.Equal(
            (Kullanici.AzamiBasarisizGiris - 1, (DateTimeOffset?)null),
            await KilitDurumuAsync(ortam.BaglantiDizesi));

        using var basarili = await ortam.IstekAsync(
            HttpMethod.Post, ParolaYolu, belirtec,
            new { mevcutParola = Parola, yeniParola = "yeni-at-pil-zimba" });
        Assert.Equal(HttpStatusCode.OK, basarili.StatusCode);
        Assert.Equal((0, (DateTimeOffset?)null), await KilitDurumuAsync(ortam.BaglantiDizesi));
    }

    [Theory]
    [InlineData("kisa12345")]
    [InlineData("")]
    public async Task ParolaDegistir_GecersizYeniParola_400VeParolaDegismez(string yeniParola)
    {
        await using var ortam = await OrtamOlusturAsync();
        await ortam.KullaniciEkleAsync("bayi", await ortam.TenantEkleAsync());
        var (_, belirtec) = await ortam.OturumAcAsync("bayi");

        using var yanit = await ortam.IstekAsync(
            HttpMethod.Post, ParolaYolu, belirtec, new { mevcutParola = Parola, yeniParola });

        await HataDogrulaAsync(yanit);
        Assert.Equal(HttpStatusCode.BadRequest, yanit.StatusCode);
        using var eskiGiris = await ortam.GirisAsync("bayi", Parola);
        Assert.Equal(HttpStatusCode.Created, eskiGiris.StatusCode);
    }

    [Fact]
    public async Task ParolaDegistir_NullAlanliGovde_400VeParolaDegismez()
    {
        await using var ortam = await OrtamOlusturAsync();
        await ortam.KullaniciEkleAsync("bayi", await ortam.TenantEkleAsync());
        var (_, belirtec) = await ortam.OturumAcAsync("bayi");

        foreach (var json in new[]
        {
            """{"mevcutParola":null,"yeniParola":"yeni-at-pil-zimba"}""",
            """{"mevcutParola":"dogru-at-pil-zimba","yeniParola":null}""",
        })
        {
            using var istek = new HttpRequestMessage(HttpMethod.Post, ParolaYolu);
            istek.Headers.Authorization = new AuthenticationHeaderValue("Bearer", belirtec);
            istek.Content = new StringContent(json, Encoding.UTF8, "application/json");
            using var yanit = await ortam.Istemci.SendAsync(istek);
            Assert.Equal(HttpStatusCode.BadRequest, yanit.StatusCode);
        }

        using var eskiGiris = await ortam.GirisAsync("bayi", Parola);
        Assert.Equal(HttpStatusCode.Created, eskiGiris.StatusCode);
    }

    [Fact]
    public async Task ParolaDegistir_Basarili_DigerOturumlarIptalMevcutYasarEskiParolaKapanir()
    {
        await using var ortam = await OrtamOlusturAsync();
        await ortam.KullaniciEkleAsync("bayi", await ortam.TenantEkleAsync());
        var (oturumA, belirtecA) = await ortam.OturumAcAsync("bayi");
        var (oturumB, belirtecB) = await ortam.OturumAcAsync("bayi");

        using var yanit = await ortam.IstekAsync(
            HttpMethod.Post, ParolaYolu, belirtecA, new { mevcutParola = Parola, yeniParola = "yeni-at-pil-zimba" });

        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        Assert.True(yanit.Headers.CacheControl?.NoStore);
        var govde = await GovdeAsync(yanit);
        Assert.Equal(["degistirmeZamaniUtc"], AlanAdlari(govde));
        Assert.Equal(ortam.Saat.GetUtcNow(), govde.GetProperty("degistirmeZamaniUtc").GetDateTimeOffset());

        // Cagiran oturum yasar; digeri iptal edildi.
        Assert.Null(await IptalZamaniAsync(ortam.BaglantiDizesi, oturumA));
        Assert.NotNull(await IptalZamaniAsync(ortam.BaglantiDizesi, oturumB));
        using var iptalEdilen = await ortam.IstekAsync(HttpMethod.Get, MevcutOturumYolu, belirtecB);
        await GenelKimlikHatasiDogrulaAsync(iptalEdilen);
        using var yasayan = await ortam.IstekAsync(HttpMethod.Get, MevcutOturumYolu, belirtecA);
        Assert.Equal(HttpStatusCode.OK, yasayan.StatusCode);

        using var eskiGiris = await ortam.GirisAsync("bayi", Parola);
        await GenelKimlikHatasiDogrulaAsync(eskiGiris);
        using var yeniGiris = await ortam.GirisAsync("bayi", "yeni-at-pil-zimba");
        Assert.Equal(HttpStatusCode.Created, yeniGiris.StatusCode);
    }

    [Fact]
    public async Task OturumlariListele_YalnizKendiAcikOturumlariMevcutIsaretli()
    {
        await using var ortam = await OrtamOlusturAsync();
        var tenantA = await ortam.TenantEkleAsync();
        await ortam.KullaniciEkleAsync("bayi.a", tenantA);
        await ortam.KullaniciEkleAsync("bayi.b", await ortam.TenantEkleAsync());
        var (oturumA1, belirtecA1) = await ortam.OturumAcAsync("bayi.a");
        ortam.Saat.Ilerlet(TimeSpan.FromMinutes(1));
        var (oturumA2, _) = await ortam.OturumAcAsync("bayi.a");
        await ortam.OturumAcAsync("bayi.b");

        using var yanit = await ortam.IstekAsync(HttpMethod.Get, OturumlarYolu, belirtecA1);

        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        Assert.True(yanit.Headers.CacheControl?.NoStore);
        var govde = await GovdeAsync(yanit);
        Assert.Equal(["data", "pagination"], AlanAdlari(govde));
        var data = govde.GetProperty("data").EnumerateArray().ToArray();
        Assert.Equal(2, data.Length);
        Assert.Equal(oturumA2, data[0].GetProperty("oturumId").GetGuid());
        Assert.False(data[0].GetProperty("mevcutMu").GetBoolean());
        Assert.Equal(oturumA1, data[1].GetProperty("oturumId").GetGuid());
        Assert.True(data[1].GetProperty("mevcutMu").GetBoolean());
        var pagination = govde.GetProperty("pagination");
        Assert.Equal(1, pagination.GetProperty("page").GetInt32());
        Assert.Equal(2, pagination.GetProperty("totalItems").GetInt32());
        Assert.Equal(1, pagination.GetProperty("totalPages").GetInt32());
    }

    [Fact]
    public async Task OturumlariListele_IkinciSayfaVeBoyutSinirlari()
    {
        await using var ortam = await OrtamOlusturAsync();
        await ortam.KullaniciEkleAsync("bayi", await ortam.TenantEkleAsync());
        var (_, belirtec) = await ortam.OturumAcAsync("bayi");
        for (var i = 0; i < 2; i++)
        {
            await ortam.OturumAcAsync("bayi");
        }

        using var sayfa2 = await ortam.IstekAsync(HttpMethod.Get, $"{OturumlarYolu}?page=2&pageSize=2", belirtec);
        Assert.Equal(HttpStatusCode.OK, sayfa2.StatusCode);
        var govde = await GovdeAsync(sayfa2);
        Assert.Single(govde.GetProperty("data").EnumerateArray());
        var pagination = govde.GetProperty("pagination");
        Assert.Equal(2, pagination.GetProperty("page").GetInt32());
        Assert.Equal(2, pagination.GetProperty("totalPages").GetInt32());

        foreach (var yol in new[] { $"{OturumlarYolu}?page=0", $"{OturumlarYolu}?pageSize=0", $"{OturumlarYolu}?pageSize=101" })
        {
            using var kotu = await ortam.IstekAsync(HttpMethod.Get, yol, belirtec);
            Assert.Equal(HttpStatusCode.BadRequest, kotu.StatusCode);
        }

        // int.MaxValue yakininda sayfa: offset tasmaz, bos sayfa doner.
        using var devasaSayfa = await ortam.IstekAsync(HttpMethod.Get, $"{OturumlarYolu}?page=2147483647", belirtec);
        Assert.Equal(HttpStatusCode.OK, devasaSayfa.StatusCode);
        Assert.Empty((await GovdeAsync(devasaSayfa)).GetProperty("data").EnumerateArray());
    }

    [Fact]
    public async Task OturumlariListele_Kimliksiz_401()
    {
        await using var ortam = await OrtamOlusturAsync();

        using var yanit = await ortam.IstekAsync(HttpMethod.Get, OturumlarYolu, belirtec: null);

        await GenelKimlikHatasiDogrulaAsync(yanit);
    }

    [Fact]
    public async Task TenantBaglamiYetkilendirilmisIstekte_CozulmusTenantErisilebilir()
    {
        await using var ortam = await OrtamOlusturAsync();
        var tenantId = await ortam.TenantEkleAsync();
        await ortam.KullaniciEkleAsync("bayi", tenantId);
        var (_, belirtec) = await ortam.OturumAcAsync("bayi");

        // Gercek pipeline sonrasinda endpoint'in gorecegi tek erisim yuzu: statik erisici.
        DogrulanmisTenantBaglami? erisilen = null;
        using var istemci = ortam.Fabrika.WithWebHostBuilder(builder => builder.ConfigureTestServices(servisler =>
            servisler.AddSingleton<IStartupFilter>(new TenantBaglamiErisimFiltresi(t => erisilen = t))))
            .CreateClient();
        using var istek = new HttpRequestMessage(HttpMethod.Get, MevcutOturumYolu);
        istek.Headers.Authorization = new AuthenticationHeaderValue("Bearer", belirtec);
        using var yanit = await istemci.SendAsync(istek);

        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        Assert.NotNull(erisilen);
        Assert.Equal(tenantId, erisilen!.TenantId);
    }

    [Fact]
    public void TenantBaglamiErisicisi_OzellikYoksa_FailFast()
    {
        var baglam = new DefaultHttpContext();

        Assert.Throws<InvalidOperationException>(() =>
        {
            _ = OturumKimlikDogrulamaIsleyicisi.TenantBaglami(baglam);
        });
        Assert.Throws<InvalidOperationException>(() =>
        {
            _ = OturumKimlikDogrulamaIsleyicisi.Oturum(baglam);
        });
    }

    // TBP-82 negatif paketi: istemcinin tenant beyani (header, query, govde)
    // routing otoritesi degildir; baglam yalniz sunucuda oturumdan cozulur.
    [Fact]
    public async Task TenantBaglami_IstemciTenantBeyani_YoksayilirOturumTenantiCozulur()
    {
        await using var ortam = await OrtamOlusturAsync();
        var tenantA = await ortam.TenantEkleAsync();
        var tenantB = await ortam.TenantEkleAsync();
        await ortam.KullaniciEkleAsync("bayi.a", tenantA);
        var (_, belirtec) = await ortam.OturumAcAsync("bayi.a");
        var gozlem = new TenantBaglamiGozlemi();
        using var istemci = ortam.GozlemliIstemci(gozlem);

        using var istek = new HttpRequestMessage(HttpMethod.Get, $"{MevcutOturumYolu}?tenantId={tenantB}");
        istek.Headers.Authorization = new AuthenticationHeaderValue("Bearer", belirtec);
        istek.Headers.TryAddWithoutValidation("X-Tenant-Id", tenantB.ToString());
        using var yanit = await istemci.SendAsync(istek);

        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        Assert.Equal([tenantA], gozlem.Al());
    }

    // Suresi dolmus belirtec okuma ucu disindaki uclarda da ayni genel 401'i
    // doner ve hicbir yan etki birakmaz.
    [Fact]
    public async Task Bearer_SuresiDolmus_DigerUclar401VeYanEtkisiz()
    {
        await using var ortam = await OrtamOlusturAsync();
        await ortam.KullaniciEkleAsync("bayi", await ortam.TenantEkleAsync());
        var (hedefId, _) = await ortam.OturumAcAsync("bayi");
        var (_, belirtec) = await ortam.OturumAcAsync("bayi");
        var parolaOzeti = await SkalerAsync<string>(
            ortam.BaglantiDizesi, "SELECT parola_ozeti FROM master.kullanici");

        ortam.Saat.Ilerlet(TimeSpan.FromHours(8));
        using var parola = await ortam.IstekAsync(
            HttpMethod.Post, ParolaYolu, belirtec,
            new { mevcutParola = Parola, yeniParola = "yeni-at-pil-zimba" });
        using var liste = await ortam.IstekAsync(HttpMethod.Get, OturumlarYolu, belirtec);
        using var iptal = await ortam.IstekAsync(HttpMethod.Delete, $"{OturumlarYolu}/{hedefId}", belirtec);

        foreach (var yanit in new[] { parola, liste, iptal })
        {
            await GenelKimlikHatasiDogrulaAsync(yanit);
        }

        Assert.Equal(parolaOzeti, await SkalerAsync<string>(
            ortam.BaglantiDizesi, "SELECT parola_ozeti FROM master.kullanici"));
        Assert.Null(await IptalZamaniAsync(ortam.BaglantiDizesi, hedefId));
    }

    // Iptal edilen oturumun belirteci yalniz kendi ucunda degil tum uclarda
    // olur: okuma, yazma ve baska bir oturumun iptali.
    [Fact]
    public async Task Revoke_IptalEdilmisBelirtec_TumUclarda401()
    {
        await using var ortam = await OrtamOlusturAsync();
        await ortam.KullaniciEkleAsync("bayi", await ortam.TenantEkleAsync());
        var (cagiranId, cagiranBelirtec) = await ortam.OturumAcAsync("bayi");
        var (hedefId, hedefBelirtec) = await ortam.OturumAcAsync("bayi");

        using var iptal = await ortam.IstekAsync(HttpMethod.Delete, $"{OturumlarYolu}/{hedefId}", cagiranBelirtec);
        Assert.Equal(HttpStatusCode.OK, iptal.StatusCode);

        using var mevcut = await ortam.IstekAsync(HttpMethod.Get, MevcutOturumYolu, hedefBelirtec);
        using var liste = await ortam.IstekAsync(HttpMethod.Get, OturumlarYolu, hedefBelirtec);
        using var parola = await ortam.IstekAsync(
            HttpMethod.Post, ParolaYolu, hedefBelirtec,
            new { mevcutParola = Parola, yeniParola = "yeni-at-pil-zimba" });
        using var baskaIptal = await ortam.IstekAsync(
            HttpMethod.Delete, $"{OturumlarYolu}/{cagiranId}", hedefBelirtec);

        foreach (var yanit in new[] { mevcut, liste, parola, baskaIptal })
        {
            await GenelKimlikHatasiDogrulaAsync(yanit);
        }
    }

    private static async Task GenelKimlikHatasiDogrulaAsync(HttpResponseMessage yanit)
    {
        Assert.Equal(HttpStatusCode.Unauthorized, yanit.StatusCode);
        var hata = await HataDogrulaAsync(yanit);
        Assert.Equal(("UNAUTHENTICATED", "Kimlik dogrulanamadi."), (hata.Kod, hata.Mesaj));
    }

    // Ortak Hata semasi: yalniz code/message/traceId; traceId TraceId header'iyla aynidir.
    private static async Task<HataGovdesi> HataDogrulaAsync(HttpResponseMessage yanit)
    {
        var govde = await GovdeAsync(yanit);
        Assert.Equal(["code", "message", "traceId"], AlanAdlari(govde));
        var izKimligi = govde.GetProperty("traceId").GetString();
        Assert.False(string.IsNullOrWhiteSpace(izKimligi));
        Assert.Equal(izKimligi, Assert.Single(yanit.Headers.GetValues("TraceId")));
        return new(govde.GetProperty("code").GetString()!, govde.GetProperty("message").GetString()!);
    }

    private static async Task<JsonElement> GovdeAsync(HttpResponseMessage yanit)
    {
        Assert.Equal("application/json", yanit.Content.Headers.ContentType?.MediaType);
        using var belge = JsonDocument.Parse(await yanit.Content.ReadAsStringAsync());
        return belge.RootElement.Clone();
    }

    private static string[] AlanAdlari(JsonElement govde) =>
        [.. govde.EnumerateObject().Select(alan => alan.Name).Order(StringComparer.Ordinal)];

    private async Task<Ortam> OrtamOlusturAsync()
    {
        var baglantiDizesi = await postgreSql.BosVeritabaniOlusturAsync();
        await using (var tenancy = PostgreSqlKonteyneri.BaglamOlustur(baglantiDizesi))
        {
            await tenancy.Database.MigrateAsync();
        }

        await using (var identity = PostgreSqlKonteyneri.IdentityBaglamiOlustur(baglantiDizesi))
        {
            await identity.Database.MigrateAsync();
        }

        var saat = new AyarlanabilirSaat(new DateTimeOffset(2026, 10, 11, 9, 0, 0, TimeSpan.Zero));
        var fabrika = new OturumApiFabrikasi(baglantiDizesi, saat);
        return new Ortam(baglantiDizesi, saat, fabrika, fabrika.CreateClient());
    }

    private static Task<long> OturumSayisiAsync(string baglantiDizesi) =>
        SkalerAsync<long>(baglantiDizesi, "SELECT count(*) FROM master.kullanici_oturumu");

    private static async Task<DateTimeOffset?> IptalZamaniAsync(string baglantiDizesi, Guid oturumId)
    {
        await using var baglam = PostgreSqlKonteyneri.IdentityBaglamiOlustur(baglantiDizesi);
        return await baglam.Set<KullaniciOturumu>().Where(o => o.Id == oturumId).Select(o => o.IptalZamani).SingleAsync();
    }

    private static async Task<(int Sayac, DateTimeOffset? Kilit)> KilitDurumuAsync(string baglantiDizesi)
    {
        await using var baglam = PostgreSqlKonteyneri.IdentityBaglamiOlustur(baglantiDizesi);
        var kullanici = await baglam.Set<Kullanici>().AsNoTracking().SingleAsync();
        return (kullanici.BasarisizGirisSayisi, kullanici.GirisKilidiBitisZamani);
    }

    private static async Task<T> SkalerAsync<T>(string baglantiDizesi, string sql, params object?[] parametreler)
    {
        await using var baglanti = new NpgsqlConnection(baglantiDizesi);
        await baglanti.OpenAsync();
        await using var komut = KomutOlustur(baglanti, sql, parametreler);
        var sonuc = await komut.ExecuteScalarAsync();
        return sonuc is DBNull ? default! : (T)sonuc!;
    }

    private static async Task KomutCalistirAsync(string baglantiDizesi, string sql, params object?[] parametreler)
    {
        await using var baglanti = new NpgsqlConnection(baglantiDizesi);
        await baglanti.OpenAsync();
        await using var komut = KomutOlustur(baglanti, sql, parametreler);
        await komut.ExecuteNonQueryAsync();
    }

    private static NpgsqlCommand KomutOlustur(NpgsqlConnection baglanti, string sql, object?[] parametreler)
    {
        var komut = new NpgsqlCommand(sql, baglanti);
        foreach (var parametre in parametreler)
        {
            komut.Parameters.Add(new NpgsqlParameter { Value = parametre ?? DBNull.Value });
        }

        return komut;
    }

    private sealed record HataGovdesi(string Kod, string Mesaj);

    private sealed class TenantDogrulamaBariyeri
    {
        private int _kullanildi;

        public TaskCompletionSource Girildi { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Birak { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool IlkCagriMi() => Interlocked.Exchange(ref _kullanildi, 1) == 0;
    }

    // Gercek Tenancy dogrulayicisini sarar; yalniz ilk cagri test bariyeri birakana dek bekler.
    private sealed class BariyerliTenantDogrulayici(ITenantKaydiDogrulayici gercek, TenantDogrulamaBariyeri bariyer)
        : ITenantKaydiDogrulayici
    {
        public async Task<bool> TenantKaydiVarMiAsync(Guid tenantId, CancellationToken cancellationToken = default)
        {
            if (bariyer.IlkCagriMi())
            {
                bariyer.Girildi.SetResult();
                await bariyer.Birak.Task.WaitAsync(cancellationToken);
            }

            return await gercek.TenantKaydiVarMiAsync(tenantId, cancellationToken);
        }
    }

    // Her istegin sonunda request'e kurulan tenant baglamini ve ITenantKaydiDogrulayici cagri sayisini toplar.
    private sealed class TenantBaglamiGozlemi
    {
        private readonly ConcurrentQueue<Guid?> _baglamlar = new();
        private int _tenantKaydiSorgusu;

        public int TenantKaydiSorgusu => Volatile.Read(ref _tenantKaydiSorgusu);

        public void Kaydet(Guid? tenantId) => _baglamlar.Enqueue(tenantId);

        public void TenantKaydiSorgulandi() => Interlocked.Increment(ref _tenantKaydiSorgusu);

        public Guid?[] Al()
        {
            var alinan = new List<Guid?>();
            while (_baglamlar.TryDequeue(out var tenantId))
            {
                alinan.Add(tenantId);
            }

            return [.. alinan];
        }
    }

    // Gercek pipeline'in en disina sarilir; auth ve uc tamamlandiktan sonra request feature'ini okur.
    private sealed class TenantBaglamiGozlemFiltresi(TenantBaglamiGozlemi gozlem) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> sonraki) => uygulama =>
        {
            uygulama.Use(async (baglam, devam) =>
            {
                await devam(baglam);
                gozlem.Kaydet(baglam.Features.Get<DogrulanmisTenantBaglami>()?.TenantId);
            });
            sonraki(uygulama);
        };
    }

    private sealed class SayanTenantDogrulayici(ITenantKaydiDogrulayici gercek, TenantBaglamiGozlemi gozlem)
        : ITenantKaydiDogrulayici
    {
        public Task<bool> TenantKaydiVarMiAsync(Guid tenantId, CancellationToken cancellationToken = default)
        {
            gozlem.TenantKaydiSorgulandi();
            return gercek.TenantKaydiVarMiAsync(tenantId, cancellationToken);
        }
    }

    // Auth sonrasi endpoint'in gordugu erisiciyle ayni cagriyı dis gozlemden dogrular.
    private sealed class TenantBaglamiErisimFiltresi(Action<DogrulanmisTenantBaglami> kaydet) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> sonraki) => uygulama =>
        {
            uygulama.Use(async (baglam, devam) =>
            {
                await devam(baglam);
                kaydet(OturumKimlikDogrulamaIsleyicisi.TenantBaglami(baglam));
            });
            sonraki(uygulama);
        };
    }

    // CanSeek false: StreamContent Content-Length hesaplayamaz, govde uzunlugu bildirilmeden akar.
    private sealed class UzunluksuzAkis(byte[] veri) : MemoryStream(veri)
    {
        public override bool CanSeek => false;
    }

    private sealed class Ortam(string baglantiDizesi, AyarlanabilirSaat saat, OturumApiFabrikasi fabrika, HttpClient istemci)
        : IAsyncDisposable
    {
        public string BaglantiDizesi { get; } = baglantiDizesi;

        public AyarlanabilirSaat Saat { get; } = saat;

        public OturumApiFabrikasi Fabrika { get; } = fabrika;

        public HttpClient Istemci { get; } = istemci;

        public async Task<Guid> TenantEkleAsync()
        {
            var tenant = Tenant.Olustur();
            await using var baglam = PostgreSqlKonteyneri.BaglamOlustur(BaglantiDizesi);
            baglam.Add(tenant);
            await baglam.SaveChangesAsync();
            return tenant.Id;
        }

        public async Task<Guid> KullaniciEkleAsync(string kullaniciAdi, Guid tenantId)
        {
            await using var baglam = PostgreSqlKonteyneri.IdentityBaglamiOlustur(BaglantiDizesi);
            var kullanici = Kullanici.Olustur(tenantId, kullaniciAdi, Parola);
            baglam.Add(kullanici);
            await baglam.SaveChangesAsync();
            return kullanici.Id;
        }

        // TBP-79: revoke yayilim primitifi gercek DI kapsamindan cagrilir (endpoint henuz yok).
        public async Task<DateTimeOffset?> KullaniciPasiflestirAsync(Guid kullaniciId)
        {
            await using var kapsam = Fabrika.Services.CreateAsyncScope();
            var servis = kapsam.ServiceProvider.GetRequiredService<OturumServisi>();
            return await servis.KullaniciPasiflestirAsync(kullaniciId, CancellationToken.None);
        }

        public Task<HttpResponseMessage> GirisAsync(string kullaniciAdi, string parola) =>
            Istemci.PostAsJsonAsync(OturumlarYolu, new { kullaniciAdi, parola });

        public async Task<(Guid OturumId, string Belirtec)> OturumAcAsync(string kullaniciAdi)
        {
            using var yanit = await GirisAsync(kullaniciAdi, Parola);
            Assert.Equal(HttpStatusCode.Created, yanit.StatusCode);
            var govde = await GovdeAsync(yanit);
            return (govde.GetProperty("oturumId").GetGuid(), govde.GetProperty("accessToken").GetString()!);
        }

        public HttpClient GozlemliIstemci(TenantBaglamiGozlemi gozlem) =>
            Fabrika.WithWebHostBuilder(builder => builder.ConfigureTestServices(servisler =>
            {
                servisler.AddSingleton<IStartupFilter>(new TenantBaglamiGozlemFiltresi(gozlem));
                servisler.AddScoped<ITenantKaydiDogrulayici>(sp => new SayanTenantDogrulayici(
                    new TenantKaydiDogrulayici(sp.GetRequiredService<MasterVeritabaniBaglami>()), gozlem));
            })).CreateClient();

        public async Task<HttpResponseMessage> IstekAsync(
            HttpMethod yontem, string yol, string? belirtec, object? govde = null)
        {
            using var istek = new HttpRequestMessage(yontem, yol);
            if (belirtec is not null)
            {
                istek.Headers.Authorization = new AuthenticationHeaderValue("Bearer", belirtec);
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
            await Fabrika.DisposeAsync();

            // Her test ayri veritabani kullanir; bosta kalan havuz baglantilari paylasilan konteynerin
            // baglanti sinirini sonraki testler icin tuketmesin.
            NpgsqlConnection.ClearAllPools();
        }
    }
}
