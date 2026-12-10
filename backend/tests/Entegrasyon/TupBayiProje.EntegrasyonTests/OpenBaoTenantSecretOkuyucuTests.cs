using System.Net;
using System.Net.Http.Headers;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using Xunit;

namespace TupBayiProje.EntegrasyonTests;

public sealed class OpenBaoTenantSecretOkuyucuTests
{
    private static readonly Guid TenantId = Guid.Parse("0192f0a0-0000-7000-8000-000000000001");
    private const string Parola = "sentetik-parola-7";
    private const string Govde = """{"data":{"data":{"password":"sentetik-parola-7"},"metadata":{"created_time":"t","deletion_time":"","destroyed":false,"version":1}}}""";

    [Fact]
    public async Task AppRoleGirisKanonikUctanTokenUretir()
    {
        var istek = 0;
        using var giris = OpenBaoAppRoleGiris.TestIcinOlustur(new Yanitlayici(request =>
        {
            istek++;
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("https://openbao:8200/v1/auth/approle/login", request.RequestUri!.AbsoluteUri);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"auth":{"client_token":"sentetik-token","lease_duration":120}}""", Encoding.UTF8, "application/json"),
            };
        }), new Uri("https://openbao:8200/"));

        var token = await giris.GirisAsync("sentetik-role", "sentetik-secret");

        Assert.Equal("sentetik-token", token.Deger);
        Assert.Equal(1, istek);
    }

    [Fact]
    public async Task WrappedSecretIdUnwrapEndpointindenBirKezCozulur()
    {
        using var giris = OpenBaoAppRoleGiris.TestIcinOlustur(new Yanitlayici(request =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("https://openbao:8200/v1/sys/wrapping/unwrap", request.RequestUri!.AbsoluteUri);
            Assert.Equal("wrapped-token", request.Headers.GetValues("X-Vault-Token").Single());
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"data\":{\"secret_id\":\"unwrapped-secret\"}}", Encoding.UTF8, "application/json"),
            };
        }), new Uri("https://openbao:8200/"));

        var secretId = await giris.WrappedSecretIdCozAsync("wrapped-token");

        Assert.Equal("unwrapped-secret", secretId);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"data\":{}}")]
    [InlineData("{\"data\":{\"secret_id\":null}}")]
    [InlineData("{bozuk-json")]
    public async Task WrappedSecretIdBozukUnwrapYanitiFailClosedOlur(string govde)
    {
        using var giris = OpenBaoAppRoleGiris.TestIcinOlustur(new Yanitlayici(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(govde, Encoding.UTF8, "application/json"),
        }), new Uri("https://openbao:8200/"));

        var hata = await Assert.ThrowsAsync<OpenBaoAppRoleHatasi>(
            () => giris.WrappedSecretIdCozAsync("wrapped-token"));

        Assert.Equal(OpenBaoAppRoleHataSinifi.YanitGecersiz, hata.Sinif);
        Assert.DoesNotContain("wrapped-token", hata.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AppRoleTokenSaglayiciEszamanliCagrilariTekGirisleBirleştirir()
    {
        var girisSayisi = 0;
        using var giris = OpenBaoAppRoleGiris.TestIcinOlustur(new Yanitlayici(_ =>
        {
            Interlocked.Increment(ref girisSayisi);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"auth":{"client_token":"token-1","lease_duration":120}}""", Encoding.UTF8, "application/json"),
            };
        }), new Uri("https://openbao:8200/"));
        using var saglayici = new OpenBaoAppRoleTokenSaglayici(giris, "sentetik-role", "sentetik-secret");

        var tokenler = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => saglayici.AlAsync()));

        Assert.Equal(1, girisSayisi);
        Assert.All(tokenler, token => Assert.Equal("token-1", token.Deger));
    }

    [Fact]
    public async Task Oku401SonrasiYalnizBirKezYenidenGirisYapar()
    {
        var girisSayisi = 0;
        using var giris = OpenBaoAppRoleGiris.TestIcinOlustur(new Yanitlayici(_ =>
        {
            var no = Interlocked.Increment(ref girisSayisi);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent($"{{\"auth\":{{\"client_token\":\"token-{no}\",\"lease_duration\":120}}}}", Encoding.UTF8, "application/json"),
            };
        }), new Uri("https://openbao:8200/"));
        using var saglayici = new OpenBaoAppRoleTokenSaglayici(giris, "sentetik-role", "sentetik-secret");
        var okumaSayisi = 0;
        using var okuyucu = OpenBaoTenantSecretOkuyucu.TestIcinOlustur(new Yanitlayici(istek =>
        {
            Assert.Equal($"token-{Math.Min(2, okumaSayisi + 1)}", istek.Headers.GetValues("X-Vault-Token").Single());
            if (Interlocked.Increment(ref okumaSayisi) == 1)
                return new HttpResponseMessage(HttpStatusCode.Unauthorized);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Govde, Encoding.UTF8, "application/json") };
        }), new Uri("https://openbao:8200/"));

        var parola = await okuyucu.OkuAsync(Metadata(), saglayici);

        Assert.Equal(Parola, parola.Deger);
        Assert.Equal(2, girisSayisi);
        Assert.Equal(2, okumaSayisi);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"auth\":null}")]
    [InlineData("{\"auth\":{}}")]
    [InlineData("{\"auth\":{\"client_token\":null}}")]
    [InlineData("{\"auth\":{\"client_token\":42}}")]
    [InlineData("{bozuk-json")]
    public async Task AppRoleGirisEksikVeyaBozukTokeniReddeder(string govde)
    {
        using var giris = OpenBaoAppRoleGiris.TestIcinOlustur(new Yanitlayici(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(govde, Encoding.UTF8, "application/json"),
        }), new Uri("https://openbao:8200/"));

        var hata = await Assert.ThrowsAsync<OpenBaoAppRoleHatasi>(() => giris.GirisAsync("sentetik-role", "sentetik-secret"));

        Assert.Equal(OpenBaoAppRoleHataSinifi.YanitGecersiz, hata.Sinif);
        Assert.Null(hata.InnerException);
        Assert.DoesNotContain("sentetik-secret", hata.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AppRoleGirisVeUnwrapTamOpenBaoZarfiniKabulEder()
    {
        const string girisGovdesi = """{"request_id":"r","lease_id":"","renewable":false,"lease_duration":0,"data":null,"wrap_info":null,"warnings":null,"auth":{"client_token":"sentetik-token","accessor":"a","policies":["default","tenant-db-read"],"token_policies":["default","tenant-db-read"],"identity_policies":null,"metadata":{"role_name":"r"},"lease_duration":1200,"renewable":true,"entity_id":"e","token_type":"service","orphan":true,"mfa_requirement":null,"num_uses":0},"mount_type":""}""";
        const string unwrapGovdesi = """{"request_id":"r","lease_id":"","renewable":false,"lease_duration":0,"data":{"secret_id":"unwrapped-secret","secret_id_accessor":"a","secret_id_num_uses":2,"secret_id_ttl":600},"wrap_info":null,"warnings":null,"auth":null,"mount_type":""}""";
        using var giris = OpenBaoAppRoleGiris.TestIcinOlustur(new Yanitlayici(istek => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(
                istek.RequestUri!.AbsolutePath.EndsWith("/unwrap", StringComparison.Ordinal) ? unwrapGovdesi : girisGovdesi,
                Encoding.UTF8,
                "application/json"),
        }), new Uri("https://openbao:8200/"));

        var secretId = await giris.WrappedSecretIdCozAsync("wrapped-token");
        var token = await giris.GirisAsync("sentetik-role", secretId);

        Assert.Equal("unwrapped-secret", secretId);
        Assert.Equal("sentetik-token", token.Deger);
        Assert.NotNull(token.SonKullanmaUtc);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("[]")]
    [InlineData("""{"auth":{"client_token":"t1","lease_duration":120},"auth":{"client_token":"sizinti","lease_duration":120}}""")]
    [InlineData("""{"auth":{"client_token":"t1","client_token":"sizinti","lease_duration":120}}""")]
    [InlineData("""{"auth":{"client_token":"t","lease_duration":120},"sizinti":"x"}""")]
    [InlineData("""{"auth":{"client_token":"t","lease_duration":120,"sizinti":1}}""")]
    [InlineData("""{"auth":{"client_token":"t","lease_duration":120},"wrap_info":{"token":"sizinti"}}""")]
    [InlineData("""{"auth":{"client_token":"t","lease_duration":120},"data":{"sizinti":"x"}}""")]
    [InlineData("""{"auth":{"client_token":"t","lease_duration":120,"renewable":"true"}}""")]
    [InlineData("""{"auth":{"client_token":"t","lease_duration":120,"policies":"sizinti"}}""")]
    [InlineData("""{"auth":{"client_token":"t"}}""")]
    [InlineData("""{"auth":{"client_token":"t","lease_duration":"120"}}""")]
    [InlineData("""{"auth":{"client_token":"t","lease_duration":0}}""")]
    [InlineData("""{"auth":{"client_token":"t","lease_duration":-1}}""")]
    [InlineData("""{"auth":{"client_token":"t","lease_duration":1.5}}""")]
    [InlineData("""{"auth":{"client_token":"t","lease_duration":2592001}}""")]
    [InlineData("""{"auth":{"client_token":"","lease_duration":120}}""")]
    [InlineData("""{"auth":{"client_token":"sizinti token","lease_duration":120}}""")]
    [InlineData("""{"auth":{"client_token":"sizinti\u0001","lease_duration":120}}""")]
    [InlineData("""{"auth":{"client_token":"\ud800","lease_duration":120}}""")]
    public async Task AppRoleGirisZarfiKatiSekildeDogrulanir(string govde)
    {
        using var giris = OpenBaoAppRoleGiris.TestIcinOlustur(new Yanitlayici(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(govde, Encoding.UTF8, "application/json"),
        }), new Uri("https://openbao:8200/"));

        var hata = await Assert.ThrowsAsync<OpenBaoAppRoleHatasi>(() => giris.GirisAsync("sentetik-role", "sentetik-secret"));

        Assert.Equal(OpenBaoAppRoleHataSinifi.YanitGecersiz, hata.Sinif);
        Assert.Null(hata.InnerException);
        Assert.DoesNotContain("sizinti", hata.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("sentetik-secret", hata.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("""{"data":null}""")]
    [InlineData("""{"data":{"secret_id":"s1","secret_id":"sizinti"}}""")]
    [InlineData("""{"data":{"secret_id":"s1"},"data":{"secret_id":"sizinti"}}""")]
    [InlineData("""{"data":{"secret_id":"s1","sizinti":"x"}}""")]
    [InlineData("""{"data":{"secret_id":"s1"},"sizinti":"x"}""")]
    [InlineData("""{"data":{"secret_id":"s1"},"auth":{"client_token":"sizinti"}}""")]
    [InlineData("""{"data":{"secret_id":"s1"},"wrap_info":{"token":"sizinti"}}""")]
    [InlineData("""{"data":{"secret_id":42}}""")]
    [InlineData("""{"data":{"secret_id":"s1","secret_id_ttl":"600"}}""")]
    [InlineData("""{"data":{"secret_id":"sizinti secret"}}""")]
    public async Task UnwrapZarfiKatiSekildeDogrulanir(string govde)
    {
        using var giris = OpenBaoAppRoleGiris.TestIcinOlustur(new Yanitlayici(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(govde, Encoding.UTF8, "application/json"),
        }), new Uri("https://openbao:8200/"));

        var hata = await Assert.ThrowsAsync<OpenBaoAppRoleHatasi>(() => giris.WrappedSecretIdCozAsync("wrapped-token"));

        Assert.Equal(OpenBaoAppRoleHataSinifi.YanitGecersiz, hata.Sinif);
        Assert.Null(hata.InnerException);
        Assert.DoesNotContain("sizinti", hata.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("wrapped-token", hata.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "YetkiReddedildi")]
    [InlineData(HttpStatusCode.Forbidden, "YetkiReddedildi")]
    [InlineData(HttpStatusCode.ServiceUnavailable, "SaglayiciErisilemedi")]
    [InlineData(HttpStatusCode.OK, "YanitGecersiz")]
    public async Task AppRoleGirisBasarisizsaSecretGetYapilmaz(HttpStatusCode durum, string beklenen)
    {
        using var giris = OpenBaoAppRoleGiris.TestIcinOlustur(new Yanitlayici(_ => new HttpResponseMessage(durum)
        {
            Content = new StringContent("""{"auth":{"client_token":"sizinti"}}""", Encoding.UTF8, "application/json"),
        }), new Uri("https://openbao:8200/"));
        using var saglayici = new OpenBaoAppRoleTokenSaglayici(giris, "sentetik-role", "sentetik-secret");
        var getSayisi = 0;
        using var okuyucu = OpenBaoTenantSecretOkuyucu.TestIcinOlustur(new Yanitlayici(_ =>
        {
            Interlocked.Increment(ref getSayisi);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Govde, Encoding.UTF8, "application/json") };
        }), new Uri("https://openbao:8200/"));

        var hata = await Assert.ThrowsAsync<OpenBaoAppRoleHatasi>(() => okuyucu.OkuAsync(Metadata(), saglayici));

        Assert.Equal(beklenen, hata.Sinif.ToString());
        Assert.Equal(0, getSayisi);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task AppRoleGirisKimlikReddiTerminalSinifaDonerVeGovdeSizdirmaz(HttpStatusCode durum)
    {
        using var giris = OpenBaoAppRoleGiris.TestIcinOlustur(new Yanitlayici(_ => new HttpResponseMessage(durum)
        {
            Content = new StringContent("""{"errors":["sizinti invalid role or secret ID"]}""", Encoding.UTF8, "application/json"),
        }), new Uri("https://openbao:8200/"));

        var hata = await Assert.ThrowsAsync<OpenBaoAppRoleHatasi>(() => giris.GirisAsync("sentetik-role", "sentetik-secret"));

        Assert.Equal(OpenBaoAppRoleHataSinifi.YetkiReddedildi, hata.Sinif);
        Assert.Null(hata.InnerException);
        foreach (var hassas in new[] { "sizinti", "sentetik-role", "sentetik-secret" })
            Assert.DoesNotContain(hassas, hata.ToString(), StringComparison.Ordinal);
    }

    // Tukenmis/iptal edilmis SecretID ayni instance'ta tek login ile ogrenilir; bekleyenler ve sonraki
    // AlAsync/YenileAsync cagrilari login endpoint'ine gitmeden ayni guvenli kategoriyle reddedilir.
    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task TokenSaglayiciKimlikReddiniMemoizeEderElliBekleyenTekGirisUretir(HttpStatusCode durum)
    {
        var girisSayisi = 0;
        using var kapi = new SemaphoreSlim(0);
        using var giris = OpenBaoAppRoleGiris.TestIcinOlustur(new AsenkronYanitlayici(async _ =>
        {
            // Yalniz ilk login bekletilir; boylece 50 cagri ayni ucusta kuyruklanir ve fix yoksa test asilmaz, sayimla duser.
            if (Interlocked.Increment(ref girisSayisi) == 1)
                await kapi.WaitAsync();
            return new HttpResponseMessage(durum) { Content = new StringContent("sizinti-govde") };
        }), new Uri("https://openbao:8200/"));
        using var saglayici = new OpenBaoAppRoleTokenSaglayici(giris, "sentetik-role", "sentetik-secret");

        var cagrilar = Enumerable.Range(0, 50).Select(_ => saglayici.AlAsync()).ToArray();
        while (Volatile.Read(ref girisSayisi) == 0) await Task.Yield();
        kapi.Release();
        var hatalar = await Task.WhenAll(cagrilar.Select(c => Assert.ThrowsAsync<OpenBaoAppRoleHatasi>(() => c)));

        Assert.Equal(1, girisSayisi);
        Assert.All(hatalar, h => Assert.Equal(OpenBaoAppRoleHataSinifi.YetkiReddedildi, h.Sinif));

        var sonrakiAl = await Assert.ThrowsAsync<OpenBaoAppRoleHatasi>(() => saglayici.AlAsync());
        var sonrakiYenile = await Assert.ThrowsAsync<OpenBaoAppRoleHatasi>(
            () => saglayici.YenileAsync(new OpenBaoOkumaTokeni("sentetik-eski-token")));

        Assert.Equal(1, girisSayisi);
        foreach (var hata in hatalar.Append(sonrakiAl).Append(sonrakiYenile))
        {
            Assert.Equal(OpenBaoAppRoleHataSinifi.YetkiReddedildi, hata.Sinif);
            Assert.Null(hata.InnerException);
            foreach (var hassas in new[] { "sizinti", "sentetik-role", "sentetik-secret", "sentetik-eski-token" })
                Assert.DoesNotContain(hassas, hata.ToString(), StringComparison.Ordinal);
        }
    }

    // Provider kesintisi, zaman asimi, 5xx/429 ve gecersiz yanit gecicidir; ayni instance'ta sonraki cagri yeniden login dener.
    [Theory]
    [InlineData("503", "SaglayiciErisilemedi")]
    [InlineData("500", "SaglayiciErisilemedi")]
    [InlineData("429", "SaglayiciErisilemedi")]
    [InlineData("tasima", "SaglayiciErisilemedi")]
    [InlineData("zaman-asimi", "SaglayiciErisilemedi")]
    [InlineData("gecersiz-yanit", "YanitGecersiz")]
    public async Task TokenSaglayiciGeciciGirisHatasiniMemoizeEtmez(string tur, string beklenen)
    {
        var girisSayisi = 0;
        using var giris = OpenBaoAppRoleGiris.TestIcinOlustur(new Yanitlayici(_ =>
        {
            Interlocked.Increment(ref girisSayisi);
            return tur switch
            {
                "tasima" => throw new HttpRequestException("sizinti tasima"),
                "zaman-asimi" => throw new TaskCanceledException("sizinti zaman asimi", new TimeoutException()),
                "gecersiz-yanit" => new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"auth":{"client_token":"sizinti"}}""", Encoding.UTF8, "application/json"),
                },
                _ => new HttpResponseMessage((HttpStatusCode)int.Parse(tur, System.Globalization.CultureInfo.InvariantCulture))
                {
                    Content = new StringContent("sizinti-govde"),
                },
            };
        }), new Uri("https://openbao:8200/"));
        using var saglayici = new OpenBaoAppRoleTokenSaglayici(giris, "sentetik-role", "sentetik-secret");

        var ilk = await Assert.ThrowsAsync<OpenBaoAppRoleHatasi>(() => saglayici.AlAsync());
        var ikinci = await Assert.ThrowsAsync<OpenBaoAppRoleHatasi>(
            () => saglayici.YenileAsync(new OpenBaoOkumaTokeni("sentetik-eski-token")));

        Assert.Equal(2, girisSayisi);
        foreach (var hata in new[] { ilk, ikinci })
        {
            Assert.Equal(beklenen, hata.Sinif.ToString());
            Assert.Null(hata.InnerException);
            Assert.DoesNotContain("sizinti", hata.ToString(), StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task AppRoleGirisBilinmeyenUzunluktaSinirAsanGovdeyiReddeder()
    {
        var govde = new string('x', 16 * 1024 + 1);
        using var giris = OpenBaoAppRoleGiris.TestIcinOlustur(new Yanitlayici(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamContent(new AranamazAkis(Encoding.UTF8.GetBytes(govde))),
        }), new Uri("https://openbao:8200/"));

        var hata = await Assert.ThrowsAsync<OpenBaoAppRoleHatasi>(() => giris.GirisAsync("sentetik-role", "sentetik-secret"));

        Assert.Equal(OpenBaoAppRoleHataSinifi.YanitGecersiz, hata.Sinif);
    }

    [Fact]
    public async Task KanonikYoluVeTokeniKullanir()
    {
        Uri? yol = null;
        string? token = null;
        var okuyucu = OpenBaoTenantSecretOkuyucu.TestIcinOlustur(new Yanitlayici(istek =>
        {
            yol = istek.RequestUri;
            token = istek.Headers.GetValues("X-Vault-Token").Single();
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Govde, Encoding.UTF8, "application/json") };
        }), new Uri("https://openbao:8200/"));

        var parola = await okuyucu.OkuAsync(Metadata(), new OpenBaoOkumaTokeni("sentetik-token"));

        Assert.Equal(Parola, parola.Deger);
        Assert.Equal($"https://openbao:8200/v1/tenant-db/data/tenants/{TenantId:D}/db", yol!.AbsoluteUri);
        Assert.Equal("sentetik-token", token);
        Assert.DoesNotContain("sentetik-token", new OpenBaoOkumaTokeni("sentetik-token").ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, "SecretBulunamadi")]
    [InlineData(HttpStatusCode.Unauthorized, "TokenGecersiz")]
    [InlineData(HttpStatusCode.Forbidden, "YetkiReddedildi")]
    [InlineData(HttpStatusCode.ServiceUnavailable, "SaglayiciErisilemedi")]
    [InlineData(HttpStatusCode.TooManyRequests, "SaglayiciErisilemedi")]
    [InlineData(HttpStatusCode.Redirect, "YanitGecersiz")]
    public async Task DurumlarGuvenliSinifaDoner(HttpStatusCode durum, string beklenen)
    {
        var okuyucu = OpenBaoTenantSecretOkuyucu.TestIcinOlustur(new Yanitlayici(_ => new HttpResponseMessage(durum)
        {
            Content = new StringContent("sentetik-hassas-govde"),
        }), new Uri("https://openbao:8200/"));

        var hata = await Assert.ThrowsAsync<OpenBaoOkumaHatasi>(
            () => okuyucu.OkuAsync(Metadata(), new OpenBaoOkumaTokeni("sentetik-token")));

        Assert.Equal(beklenen, hata.Sinif.ToString());
        Assert.Null(hata.InnerException);
        Assert.DoesNotContain("sentetik-hassas-govde", hata.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task BuyukGovdeyiVeYanlisIcerikTurunuReddeder()
    {
        foreach (var icerik in new HttpContent[]
        {
            new ByteArrayContent(new byte[TenantVeritabaniSecretYanitiAyristirici.AzamiGovdeBayti + 1]),
            new StringContent(Govde, Encoding.UTF8, "text/plain"),
        })
        {
            if (icerik.Headers.ContentType is null)
            {
                icerik.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            }

            var okuyucu = OpenBaoTenantSecretOkuyucu.TestIcinOlustur(new Yanitlayici(_ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = icerik,
            }), new Uri("https://openbao:8200/"));
            var hata = await Assert.ThrowsAsync<OpenBaoOkumaHatasi>(
                () => okuyucu.OkuAsync(Metadata(), new OpenBaoOkumaTokeni("sentetik-token")));
            Assert.Equal(OpenBaoOkumaHataSinifi.YanitGecersiz, hata.Sinif);
        }
    }

    [Fact]
    public async Task BilinmeyenUzunluktaSinirAsanAkisiReddeder_SinirdakiGovdeyiKabulEder()
    {
        var sinir = TenantVeritabaniSecretYanitiAyristirici.AzamiGovdeBayti;
        var tamam = Govde + new string(' ', sinir - Encoding.UTF8.GetByteCount(Govde));
        foreach (var uzunluk in new[] { sinir, sinir + 1 })
        {
            var icerik = new StreamContent(new AranamazAkis(Encoding.UTF8.GetBytes(
                uzunluk == sinir ? tamam : tamam + " ")));
            icerik.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            Assert.Null(icerik.Headers.ContentLength);
            var okuyucu = OpenBaoTenantSecretOkuyucu.TestIcinOlustur(new Yanitlayici(_ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = icerik,
            }), new Uri("https://openbao:8200/"));

            if (uzunluk == sinir)
            {
                Assert.Equal(Parola, (await okuyucu.OkuAsync(Metadata(), new OpenBaoOkumaTokeni("sentetik-token"))).Deger);
            }
            else
            {
                var hata = await Assert.ThrowsAsync<OpenBaoOkumaHatasi>(
                    () => okuyucu.OkuAsync(Metadata(), new OpenBaoOkumaTokeni("sentetik-token")));
                Assert.Equal(OpenBaoOkumaHataSinifi.YanitGecersiz, hata.Sinif);
            }
        }
    }

    [Fact]
    public async Task RefUyusmazligiProviderCagrisindanOnceReddedilir()
    {
        var cagri = 0;
        var okuyucu = OpenBaoTenantSecretOkuyucu.TestIcinOlustur(new Yanitlayici(_ =>
        {
            cagri++;
            return new HttpResponseMessage(HttpStatusCode.OK);
        }), new Uri("https://openbao:8200/"));

        var hata = await Assert.ThrowsAsync<OpenBaoOkumaHatasi>(() => okuyucu.OkuAsync(
            new TenantVeritabaniMetadatasi(TenantId, "db", 5432, "db_a", "role_a", "tenants/other/db"),
            new OpenBaoOkumaTokeni("sentetik-token")));

        Assert.Equal(OpenBaoOkumaHataSinifi.YetkiReddedildi, hata.Sinif);
        Assert.Equal(0, cagri);
    }

    [Fact]
    public void TlsHandler_YonlendirmeProxyVeSikistirmayiKapatir()
    {
        using var ca = SentetikCa();
        using var handler = OpenBaoTenantSecretOkuyucu.TlsHandlerOlustur(ca);
        using var okuyucu = OpenBaoTenantSecretOkuyucu.TlsIleOlustur(new Uri("https://openbao:8200/"), ca);

        Assert.False(handler.AllowAutoRedirect);
        Assert.False(handler.UseProxy);
        Assert.False(handler.UseCookies);
        Assert.Equal(DecompressionMethods.None, handler.AutomaticDecompression);
        Assert.Equal(SslProtocols.Tls12 | SslProtocols.Tls13, handler.SslOptions.EnabledSslProtocols);
        Assert.Null(handler.SslOptions.RemoteCertificateValidationCallback);
        Assert.Equal(X509ChainTrustMode.CustomRootTrust, handler.SslOptions.CertificateChainPolicy!.TrustMode);
        Assert.Equal(X509RevocationMode.NoCheck, handler.SslOptions.CertificateChainPolicy.RevocationMode);
        Assert.Equal(ca.RawData, Assert.Single(handler.SslOptions.CertificateChainPolicy.CustomTrustStore).RawData);
        Assert.Equal(TimeSpan.FromSeconds(4), handler.ConnectTimeout);
        Assert.Equal(8, handler.MaxResponseHeadersLength);
        Assert.Equal(TimeSpan.FromMinutes(1), handler.PooledConnectionLifetime);
    }

    [Fact]
    public void TlsFactory_GecersizCaVeAdresiReddeder()
    {
        using var anahtar = RSA.Create(2048);
        var sertifikaIstegi = new CertificateRequest("CN=leaf", anahtar, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        sertifikaIstegi.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        using var leaf = sertifikaIstegi.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        using var ca = SentetikCa();

        Assert.Throws<ArgumentException>(() => OpenBaoTenantSecretOkuyucu.TlsIleOlustur(new Uri("https://openbao:8200/"), leaf));
        Assert.Throws<ArgumentException>(() => OpenBaoTenantSecretOkuyucu.TlsIleOlustur(new Uri("http://openbao:8200/"), ca));
        Assert.Throws<ArgumentException>(() => OpenBaoTenantSecretOkuyucu.TlsIleOlustur(new Uri("https://other:8200/"), ca));
        Assert.Throws<ArgumentException>(() => OpenBaoTenantSecretOkuyucu.TlsIleOlustur(new Uri("https://openbao:8200/prefix/"), ca));
    }

    [Fact]
    public async Task IptalIstegiSaglayiciHatasinaDonusturulmez()
    {
        using var iptal = new CancellationTokenSource();
        var okuyucu = OpenBaoTenantSecretOkuyucu.TestIcinOlustur(new BekleyenYanitlayici(), new Uri("https://openbao:8200/"));
        var islem = okuyucu.OkuAsync(Metadata(), new OpenBaoOkumaTokeni("sentetik-token"), iptal.Token);
        await iptal.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => islem);
    }

    [Fact]
    public async Task TasimaHatasiHassasMetinSizdirmaz()
    {
        var okuyucu = OpenBaoTenantSecretOkuyucu.TestIcinOlustur(
            new Yanitlayici(_ => throw new HttpRequestException("sentetik-token tenants/hassas/db")),
            new Uri("https://openbao:8200/"));

        var hata = await Assert.ThrowsAsync<OpenBaoOkumaHatasi>(
            () => okuyucu.OkuAsync(Metadata(), new OpenBaoOkumaTokeni("sentetik-token")));

        Assert.Equal(OpenBaoOkumaHataSinifi.SaglayiciErisilemedi, hata.Sinif);
        Assert.Null(hata.InnerException);
        Assert.DoesNotContain("sentetik-token", hata.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("tenants/", hata.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"data":{"data":null,"metadata":{"created_time":"t","deletion_time":"2026-10-14T08:00:00Z","destroyed":false,"version":2}}}""", "SecretBulunamadi")]
    [InlineData("""{"data":{"data":{"password":" "},"metadata":{"created_time":"t","deletion_time":"","destroyed":false,"version":2}}}""", "YanitGecersiz")]
    public async Task SilinmisVeGecersizSecretGuvenliSinifaDoner(string govde, string beklenen)
    {
        var okuyucu = OpenBaoTenantSecretOkuyucu.TestIcinOlustur(new Yanitlayici(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(govde, Encoding.UTF8, "application/json"),
        }), new Uri("https://openbao:8200/"));

        var hata = await Assert.ThrowsAsync<OpenBaoOkumaHatasi>(
            () => okuyucu.OkuAsync(Metadata(), new OpenBaoOkumaTokeni("sentetik-token")));

        Assert.Equal(beklenen, hata.Sinif.ToString());
        Assert.Null(hata.InnerException);
    }

    private static TenantVeritabaniMetadatasi Metadata() => new(
        TenantId, "db", 5432, "db_a", "role_a", $"tenants/{TenantId:D}/db");

    private static X509Certificate2 SentetikCa()
    {
        using var anahtar = RSA.Create(2048);
        var istek = new CertificateRequest("CN=sentetik-ca", anahtar, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        istek.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        istek.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign, true));
        return istek.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
    }

    private sealed class Yanitlayici(Func<HttpRequestMessage, HttpResponseMessage> yanit) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(yanit(request));
    }

    private sealed class AsenkronYanitlayici(Func<HttpRequestMessage, Task<HttpResponseMessage>> yanit) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            yanit(request);
    }

    private sealed class BekleyenYanitlayici : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            throw new InvalidOperationException();
        }
    }

    private sealed class AranamazAkis(byte[] icerik) : Stream
    {
        private int _konum;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count)
        {
            var uzunluk = Math.Min(count, icerik.Length - _konum);
            icerik.AsSpan(_konum, uzunluk).CopyTo(buffer.AsSpan(offset, uzunluk));
            _konum += uzunluk;
            return uzunluk;
        }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
