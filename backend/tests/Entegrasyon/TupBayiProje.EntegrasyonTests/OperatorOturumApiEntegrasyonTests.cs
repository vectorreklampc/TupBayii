using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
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

// TBP-77 operatorLogin/getCurrentOperatorSession/operatorLogout (contracts/openapi.json): gercek HTTP host +
// gercek PostgreSQL. Operator token'i tenant baglami uretmez ve tenant uclarinda 403 alir; tenant token'i
// operator uclarinda 403 alir. Iki yuzey tek bearer semasinda ayrilmis politikalardir.
[Collection(PostgreSqlKoleksiyonu.Ad)]
public sealed class OperatorOturumApiEntegrasyonTests(PostgreSqlKonteyneri postgreSql)
{
    private const string Parola = "dogru-at-pil-zimba";
    private const string OperatorOturumYolu = "/api/v1/operator-oturumlar";
    private const string MevcutOperatorYolu = "/api/v1/operator-oturumlar/mevcut";
    private const string MevcutTenantOturumYolu = "/api/v1/oturumlar/mevcut";

    [Fact]
    public async Task OperatorLogin_DogruKimlik_201VeIstemciyeYalnizBelirtecVerilirSunucudaOzetSaklanir()
    {
        await using var ortam = await OrtamOlusturAsync();
        await ortam.OperatorEkleAsync("saa.saha");

        using var yanit = await ortam.OperatorGirisAsync("  Saa.Saha ", Parola);

        Assert.Equal(HttpStatusCode.Created, yanit.StatusCode);
        Assert.True(yanit.Headers.CacheControl?.NoStore);
        var govde = await GovdeAsync(yanit);
        Assert.Equal(["accessToken", "oturumId", "sonaErmeZamaniUtc", "tokenType"], AlanAdlari(govde));
        var belirtec = govde.GetProperty("accessToken").GetString()!;
        Assert.Equal(ortam.Saat.GetUtcNow().AddHours(8), govde.GetProperty("sonaErmeZamaniUtc").GetDateTimeOffset());

        await using var baglam = PostgreSqlKonteyneri.IdentityBaglamiOlustur(ortam.BaglantiDizesi);
        var oturum = await baglam.Set<SaaSOperatoruOturumu>().SingleAsync();
        Assert.Equal(govde.GetProperty("oturumId").GetGuid(), oturum.Id);
        Assert.Equal(SaaSOperatoruOturumu.BelirtecOzetiHesapla(belirtec), oturum.BelirtecOzeti);
    }

    [Theory]
    [InlineData("saa.saha", "yanlis-parola-deneme")]
    [InlineData("olmayan.operator", Parola)]
    [InlineData("gecersiz kullanici adi", Parola)]
    public async Task OperatorLogin_KimlikHatasi_Genel401VeOturumAcilmaz(string kullaniciAdi, string parola)
    {
        await using var ortam = await OrtamOlusturAsync();
        await ortam.OperatorEkleAsync("saa.saha");

        using var yanit = await ortam.OperatorGirisAsync(kullaniciAdi, parola);

        await HataDogrulaAsync(yanit, HttpStatusCode.Unauthorized, "UNAUTHENTICATED");
        Assert.Equal(0L, await OperatorOturumSayisiAsync(ortam.BaglantiDizesi));
    }

    [Fact]
    public async Task OperatorLogin_BesBasarisizDeneme_KilitlenirVeDogruParolaBile401Doner()
    {
        await using var ortam = await OrtamOlusturAsync();
        await ortam.OperatorEkleAsync("saa.saha");

        for (var i = 0; i < SaaSOperatoru.AzamiBasarisizGiris; i++)
        {
            using var hatali = await ortam.OperatorGirisAsync("saa.saha", "yanlis-parola-deneme");
            await HataDogrulaAsync(hatali, HttpStatusCode.Unauthorized, "UNAUTHENTICATED");
        }

        using var dogru = await ortam.OperatorGirisAsync("saa.saha", Parola);

        await HataDogrulaAsync(dogru, HttpStatusCode.Unauthorized, "UNAUTHENTICATED");
        Assert.Equal(0L, await OperatorOturumSayisiAsync(ortam.BaglantiDizesi));
    }

    [Fact]
    public async Task OperatorLogin_PasifOperator_Genel401()
    {
        await using var ortam = await OrtamOlusturAsync();
        var operatorId = await ortam.OperatorEkleAsync("saa.saha");
        await PasiflestirAsync(ortam.BaglantiDizesi, operatorId, ortam.Saat.GetUtcNow());

        using var yanit = await ortam.OperatorGirisAsync("saa.saha", Parola);

        await HataDogrulaAsync(yanit, HttpStatusCode.Unauthorized, "UNAUTHENTICATED");
    }

    [Fact]
    public async Task MevcutOperatorOturum_GecerliToken_200VeYalnizOperatorAlanlari()
    {
        await using var ortam = await OrtamOlusturAsync();
        var operatorId = await ortam.OperatorEkleAsync("saa.saha");
        var (oturumId, belirtec) = await ortam.OperatorOturumAcAsync("saa.saha");

        using var yanit = await ortam.IstekAsync(HttpMethod.Get, MevcutOperatorYolu, belirtec);

        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        var govde = await GovdeAsync(yanit);
        Assert.Equal(["operatorId", "oturumId", "sonaErmeZamaniUtc"], AlanAdlari(govde));
        Assert.Equal(oturumId, govde.GetProperty("oturumId").GetGuid());
        Assert.Equal(operatorId, govde.GetProperty("operatorId").GetGuid());
    }

    [Fact]
    public async Task MevcutOperatorOturum_PasiflestirilenOperator_Genel401()
    {
        await using var ortam = await OrtamOlusturAsync();
        var operatorId = await ortam.OperatorEkleAsync("saa.saha");
        var (_, belirtec) = await ortam.OperatorOturumAcAsync("saa.saha");
        await PasiflestirAsync(ortam.BaglantiDizesi, operatorId, ortam.Saat.GetUtcNow());

        using var yanit = await ortam.IstekAsync(HttpMethod.Get, MevcutOperatorYolu, belirtec);

        await HataDogrulaAsync(yanit, HttpStatusCode.Unauthorized, "UNAUTHENTICATED");
    }

    [Fact]
    public async Task OperatorLogout_200VeSonrakiIstekGenel401()
    {
        await using var ortam = await OrtamOlusturAsync();
        await ortam.OperatorEkleAsync("saa.saha");
        var (oturumId, belirtec) = await ortam.OperatorOturumAcAsync("saa.saha");

        using var cikis = await ortam.IstekAsync(HttpMethod.Delete, MevcutOperatorYolu, belirtec);
        Assert.Equal(HttpStatusCode.OK, cikis.StatusCode);
        var govde = await GovdeAsync(cikis);
        Assert.Equal(oturumId, govde.GetProperty("oturumId").GetGuid());

        using var sonraki = await ortam.IstekAsync(HttpMethod.Get, MevcutOperatorYolu, belirtec);
        await HataDogrulaAsync(sonraki, HttpStatusCode.Unauthorized, "UNAUTHENTICATED");
    }

    // INV-TEN kaniti: operator token'i tenant baglami uretmez ve tenant ucu 403 doner.
    [Fact]
    public async Task TenantUcu_OperatorTokeni_TenantBaglamiKurulmazVe403()
    {
        await using var ortam = await OrtamOlusturAsync();
        await ortam.OperatorEkleAsync("saa.saha");
        var (_, belirtec) = await ortam.OperatorOturumAcAsync("saa.saha");
        var gozlem = new TenantBaglamiGozlemi();
        using var istemci = ortam.GozlemliIstemci(gozlem);

        using var istek = new HttpRequestMessage(HttpMethod.Get, MevcutTenantOturumYolu);
        istek.Headers.Authorization = new AuthenticationHeaderValue("Bearer", belirtec);
        using var yanit = await istemci.SendAsync(istek);

        await HataDogrulaAsync(yanit, HttpStatusCode.Forbidden, "FORBIDDEN");
        Assert.Equal([(Guid?)null], gozlem.Al());
    }

    [Fact]
    public async Task OperatorUcu_TenantTokeni_403()
    {
        await using var ortam = await OrtamOlusturAsync();
        var tenantId = await ortam.TenantEkleAsync();
        await ortam.KullaniciEkleAsync("bayi", tenantId);
        var (_, belirtec) = await ortam.TenantOturumAcAsync("bayi");

        using var yanit = await ortam.IstekAsync(HttpMethod.Get, MevcutOperatorYolu, belirtec);

        await HataDogrulaAsync(yanit, HttpStatusCode.Forbidden, "FORBIDDEN");
    }

    // TBP-82: tenant belirteci operator yazma ucunda da 403; operator oturumu
    // ve tenant oturumu dokunulmamis kalir.
    [Fact]
    public async Task OperatorUcu_TenantTokeni_Logout403VeOperatorOturumuYasar()
    {
        await using var ortam = await OrtamOlusturAsync();
        var tenantId = await ortam.TenantEkleAsync();
        await ortam.KullaniciEkleAsync("bayi", tenantId);
        var (tenantOturumId, tenantBelirtec) = await ortam.TenantOturumAcAsync("bayi");
        await ortam.OperatorEkleAsync("saa.saha");
        var (operatorOturumId, _) = await ortam.OperatorOturumAcAsync("saa.saha");

        using var yanit = await ortam.IstekAsync(HttpMethod.Delete, MevcutOperatorYolu, tenantBelirtec);

        await HataDogrulaAsync(yanit, HttpStatusCode.Forbidden, "FORBIDDEN");
        // Her iki oturum kaydi da duruyor ve iptal edilmemis (silinme de yan etki sayilir).
        Assert.Equal(1L, await SkalerAsync<long>(ortam.BaglantiDizesi,
            $"SELECT count(*) FROM master.saas_operatoru_oturumu WHERE id = '{operatorOturumId}' AND iptal_zamani IS NULL"));
        Assert.Equal(1L, await SkalerAsync<long>(ortam.BaglantiDizesi,
            $"SELECT count(*) FROM master.kullanici_oturumu WHERE id = '{tenantOturumId}' AND iptal_zamani IS NULL"));
    }

    // TBP-82: operator belirteci tenant yuzeyinin tum uclarinda 403 (yalniz
    // okuma degil) ve iptal/parola gibi yan etki birakmaz.
    [Fact]
    public async Task TenantUclari_OperatorTokeni_TumUclar403VeYanEtkisiz()
    {
        await using var ortam = await OrtamOlusturAsync();
        var tenantId = await ortam.TenantEkleAsync();
        await ortam.KullaniciEkleAsync("bayi", tenantId);
        var (hedefId, _) = await ortam.TenantOturumAcAsync("bayi");
        await ortam.OperatorEkleAsync("saa.saha");
        var (_, operatorBelirtec) = await ortam.OperatorOturumAcAsync("saa.saha");
        var parolaOzeti = await SkalerAsync<string>(
            ortam.BaglantiDizesi, "SELECT parola_ozeti FROM master.kullanici");

        using var liste = await ortam.IstekAsync(HttpMethod.Get, "/api/v1/oturumlar", operatorBelirtec);
        using var mevcutOku = await ortam.IstekAsync(HttpMethod.Get, "/api/v1/oturumlar/mevcut", operatorBelirtec);
        using var mevcutKapat = await ortam.IstekAsync(
            HttpMethod.Delete, "/api/v1/oturumlar/mevcut", operatorBelirtec);
        using var iptal = await ortam.IstekAsync(
            HttpMethod.Delete, $"/api/v1/oturumlar/{hedefId}", operatorBelirtec);
        using var parolaIstek = new HttpRequestMessage(HttpMethod.Post, "/api/v1/oturumlar/mevcut/parola")
        {
            Content = JsonContent.Create(new { mevcutParola = "x", yeniParola = "yeni-at-pil-zimba" }),
        };
        parolaIstek.Headers.Authorization = new AuthenticationHeaderValue("Bearer", operatorBelirtec);
        using var parola = await ortam.Istemci.SendAsync(parolaIstek);

        foreach (var yanit in new[] { liste, mevcutOku, mevcutKapat, iptal, parola })
        {
            await HataDogrulaAsync(yanit, HttpStatusCode.Forbidden, "FORBIDDEN");
        }

        Assert.Equal(parolaOzeti, await SkalerAsync<string>(
            ortam.BaglantiDizesi, "SELECT parola_ozeti FROM master.kullanici"));
        // Hedef oturum kaydi duruyor ve iptal edilmemis (silinme de yan etki sayilir).
        Assert.Equal(1L, await SkalerAsync<long>(ortam.BaglantiDizesi,
            $"SELECT count(*) FROM master.kullanici_oturumu WHERE id = '{hedefId}' AND iptal_zamani IS NULL"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Bearer")]
    [InlineData("Bearer kisa")]
    [InlineData("Bearer AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    public async Task MevcutOperatorOturum_EksikVeyaYanlisBelirtec_401(string? yetkilendirme)
    {
        await using var ortam = await OrtamOlusturAsync();
        await ortam.OperatorEkleAsync("saa.saha");
        using var istek = new HttpRequestMessage(HttpMethod.Get, MevcutOperatorYolu);
        if (yetkilendirme is not null)
        {
            istek.Headers.TryAddWithoutValidation("Authorization", yetkilendirme);
        }

        using var yanit = await ortam.Istemci.SendAsync(istek);

        await HataDogrulaAsync(yanit, HttpStatusCode.Unauthorized, "UNAUTHENTICATED");
        Assert.Equal("Bearer", Assert.Single(yanit.Headers.WwwAuthenticate).Scheme);
    }

    private static async Task PasiflestirAsync(string baglantiDizesi, Guid operatorId, DateTimeOffset simdi)
    {
        await using var baglam = PostgreSqlKonteyneri.IdentityBaglamiOlustur(baglantiDizesi);
        var operatoru = await baglam.Set<SaaSOperatoru>().SingleAsync(o => o.Id == operatorId);
        operatoru.Pasiflestir(simdi);
        await baglam.SaveChangesAsync();
    }

    private static async Task<JsonElement> GovdeAsync(HttpResponseMessage yanit)
    {
        Assert.Equal("application/json", yanit.Content.Headers.ContentType?.MediaType);
        using var belge = JsonDocument.Parse(await yanit.Content.ReadAsStringAsync());
        return belge.RootElement.Clone();
    }

    private static string[] AlanAdlari(JsonElement govde) =>
        [.. govde.EnumerateObject().Select(alan => alan.Name).Order(StringComparer.Ordinal)];

    private static async Task HataDogrulaAsync(HttpResponseMessage yanit, HttpStatusCode durum, string kod)
    {
        Assert.Equal(durum, yanit.StatusCode);
        var govde = await GovdeAsync(yanit);
        Assert.Equal(["code", "message", "traceId"], AlanAdlari(govde));
        Assert.Equal(kod, govde.GetProperty("code").GetString());
        var izKimligi = govde.GetProperty("traceId").GetString();
        Assert.Equal(izKimligi, Assert.Single(yanit.Headers.GetValues("TraceId")));
    }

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

    private static Task<long> OperatorOturumSayisiAsync(string baglantiDizesi) =>
        SkalerAsync<long>(baglantiDizesi, "SELECT count(*) FROM master.saas_operatoru_oturumu");

    private static async Task<T> SkalerAsync<T>(string baglantiDizesi, string sql)
    {
        await using var baglanti = new NpgsqlConnection(baglantiDizesi);
        await baglanti.OpenAsync();
        await using var komut = new NpgsqlCommand(sql, baglanti);
        return (T)(await komut.ExecuteScalarAsync())!;
    }

    // Her istegin sonunda request'e kurulan tenant baglamini toplar; operator isteklerinde null beklenir.
    private sealed class TenantBaglamiGozlemi
    {
        private readonly ConcurrentQueue<Guid?> _baglamlar = new();

        public void Kaydet(Guid? tenantId) => _baglamlar.Enqueue(tenantId);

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

        public async Task KullaniciEkleAsync(string kullaniciAdi, Guid tenantId)
        {
            await using var baglam = PostgreSqlKonteyneri.IdentityBaglamiOlustur(BaglantiDizesi);
            baglam.Add(Kullanici.Olustur(tenantId, kullaniciAdi, Parola));
            await baglam.SaveChangesAsync();
        }

        public async Task<Guid> OperatorEkleAsync(string kullaniciAdi)
        {
            await using var baglam = PostgreSqlKonteyneri.IdentityBaglamiOlustur(BaglantiDizesi);
            var operatoru = SaaSOperatoru.Olustur(kullaniciAdi, Parola);
            baglam.Add(operatoru);
            await baglam.SaveChangesAsync();
            return operatoru.Id;
        }

        public Task<HttpResponseMessage> OperatorGirisAsync(string kullaniciAdi, string parola) =>
            Istemci.PostAsJsonAsync(OperatorOturumYolu, new { kullaniciAdi, parola });

        public async Task<(Guid OturumId, string Belirtec)> OperatorOturumAcAsync(string kullaniciAdi)
        {
            using var yanit = await OperatorGirisAsync(kullaniciAdi, Parola);
            Assert.Equal(HttpStatusCode.Created, yanit.StatusCode);
            var govde = await GovdeAsync(yanit);
            return (govde.GetProperty("oturumId").GetGuid(), govde.GetProperty("accessToken").GetString()!);
        }

        public async Task<(Guid OturumId, string Belirtec)> TenantOturumAcAsync(string kullaniciAdi)
        {
            using var yanit = await Istemci.PostAsJsonAsync("/api/v1/oturumlar", new { kullaniciAdi, parola = Parola });
            Assert.Equal(HttpStatusCode.Created, yanit.StatusCode);
            var govde = await GovdeAsync(yanit);
            return (govde.GetProperty("oturumId").GetGuid(), govde.GetProperty("accessToken").GetString()!);
        }

        public HttpClient GozlemliIstemci(TenantBaglamiGozlemi gozlem) =>
            Fabrika.WithWebHostBuilder(builder => builder.ConfigureTestServices(servisler =>
                servisler.AddSingleton<IStartupFilter>(new TenantBaglamiGozlemFiltresi(gozlem))))
            .CreateClient();

        public async Task<HttpResponseMessage> IstekAsync(HttpMethod yontem, string yol, string belirtec)
        {
            using var istek = new HttpRequestMessage(yontem, yol);
            istek.Headers.Authorization = new AuthenticationHeaderValue("Bearer", belirtec);
            return await Istemci.SendAsync(istek);
        }

        public async ValueTask DisposeAsync()
        {
            Istemci.Dispose();
            await Fabrika.DisposeAsync();
            NpgsqlConnection.ClearAllPools();
        }
    }
}
