using System.Net;
using System.Net.Security;
using System.Security.Authentication;
using System.Text.Json;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using Xunit;

namespace TupBayiProje.EntegrasyonTests;

// Uretim siniflari (AppRole giris, token saglayici, tenant secret okuyucu, TLS handler) gercek OpenBao'ya karsi.
// Assert mesajlari yalniz kategori/durum yazar; secret, token, SecretID, RoleID veya ham audit hicbir ciktiya gitmez.
public sealed class OpenBaoGercekEntegrasyonTests(OpenBaoKonteyneri openBao) : IClassFixture<OpenBaoKonteyneri>
{
    [Fact]
    public async Task NonDevRaftSunucuKurulduktanSonraRootTokenRevokeEdilir()
    {
        var seal = openBao.SealDurumu;
        Assert.True(seal.GetProperty("initialized").GetBoolean());
        Assert.False(seal.GetProperty("sealed").GetBoolean());
        Assert.Equal("shamir", seal.GetProperty("type").GetString());
        Assert.Equal("raft", seal.GetProperty("storage_type").GetString());

        Assert.Equal(HttpStatusCode.Forbidden,
            await openBao.DurumAsync(HttpMethod.Get, "v1/auth/token/lookup-self", openBao.RootToken));
        Assert.Equal(HttpStatusCode.Forbidden,
            await openBao.DurumAsync(HttpMethod.Get, "v1/sys/mounts", openBao.RootToken));
    }

    [Fact]
    public async Task ListenerYalnizTls12Ve13IleOpenbaoHostnameVeOzelRootDogrulanir()
    {
        foreach (var protokol in new[] { SslProtocols.Tls12, SslProtocols.Tls12 | SslProtocols.Tls13 })
        {
            await using var tcp = await openBao.TcpAcAsync(CancellationToken.None);
            await using var tls = new SslStream(tcp, leaveInnerStreamOpen: false);
            await tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions
            {
                TargetHost = "openbao",
                EnabledSslProtocols = protokol,
                CertificateChainPolicy = OpenBaoKonteyneri.ZincirPolitikasi(openBao.Ca),
            });
            Assert.True(tls.SslProtocol is SslProtocols.Tls12 or SslProtocols.Tls13);
            if (protokol == SslProtocols.Tls12) Assert.Equal(SslProtocols.Tls12, tls.SslProtocol);
        }

        using var dogru = new HttpClient(openBao.HandlerOlustur(openBao.Ca));
        using var saglik = await dogru.GetAsync(new Uri(OpenBaoKonteyneri.KokAdres, "v1/sys/health"));
        Assert.Equal(HttpStatusCode.OK, saglik.StatusCode);
    }

    [Fact]
    public async Task YanlisCaVeYanlisHostnameTlsDogrulamasindaReddedilir()
    {
        using (var yanlisCa = new HttpClient(openBao.HandlerOlustur(openBao.YanlisCa)))
        {
            var hata = await Assert.ThrowsAsync<HttpRequestException>(
                () => yanlisCa.GetAsync(new Uri(OpenBaoKonteyneri.KokAdres, "v1/sys/health")));
            Assert.IsType<AuthenticationException>(hata.InnerException);
        }

        using (var yanlisAd = new HttpClient(openBao.HandlerOlustur(openBao.Ca)))
        {
            var hata = await Assert.ThrowsAsync<HttpRequestException>(
                () => yanlisAd.GetAsync(new Uri("https://baska-openbao:8200/v1/sys/health")));
            Assert.IsType<AuthenticationException>(hata.InnerException);
        }

        using var okuyucu = openBao.OkuyucuOlustur(openBao.YanlisCa);
        var okumaHatasi = await Assert.ThrowsAsync<OpenBaoOkumaHatasi>(() => okuyucu.OkuAsync(
            OpenBaoKonteyneri.Metadata(openBao.TenantA), new OpenBaoOkumaTokeni("tbp-sentetik-gecersiz-token")));
        Assert.Equal(OpenBaoOkumaHataSinifi.SaglayiciErisilemedi, okumaHatasi.Sinif);
        Assert.Null(okumaHatasi.InnerException);

        using var giris = openBao.GirisOlustur(openBao.YanlisCa);
        var girisHatasi = await Assert.ThrowsAsync<OpenBaoAppRoleHatasi>(
            () => giris.GirisAsync("tbp-sentetik-role", "tbp-sentetik-secret"));
        Assert.Equal(OpenBaoAppRoleHataSinifi.SaglayiciErisilemedi, girisHatasi.Sinif);
        Assert.Null(girisHatasi.InnerException);
    }

    [Fact]
    public async Task WrappedSecretIdBirKezCozulurReplayReddedilirVeIkiGirisSonrasiUcuncusuReddedilir()
    {
        using var giris = openBao.GirisOlustur();
        var wrapped = openBao.WrappedSecretIdAl();

        var secretId = await giris.WrappedSecretIdCozAsync(wrapped);
        openBao.HassasDegerEkle("secret-id", secretId);
        Assert.False(string.Equals(secretId, wrapped, StringComparison.Ordinal), "Wrapped token SecretID olarak donmemeli.");

        var replay = await Assert.ThrowsAsync<OpenBaoAppRoleHatasi>(() => giris.WrappedSecretIdCozAsync(wrapped));
        Assert.Null(replay.InnerException);
        Assert.False(replay.ToString().Contains(wrapped, StringComparison.Ordinal), "Replay hatasi wrapped token tasimamali.");
        Assert.True((int)await openBao.UnwrapDurumuAsync(wrapped) is >= 400 and < 500, "Replay unwrap istemci hatasi olmali.");

        var ilk = await giris.GirisAsync(openBao.RoleId, secretId);
        openBao.HassasDegerEkle("approle-token", ilk.Deger);
        var ikinci = await giris.GirisAsync(openBao.RoleId, secretId);
        openBao.HassasDegerEkle("approle-token", ikinci.Deger);
        Assert.False(string.Equals(ilk.Deger, ikinci.Deger, StringComparison.Ordinal), "Iki giris ayri token uretmeli.");
        foreach (var token in new[] { ilk, ikinci })
        {
            Assert.NotNull(token.SonKullanmaUtc);
            Assert.InRange(token.SonKullanmaUtc!.Value, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddMinutes(2).AddSeconds(5));
        }

        var ucuncu = await Assert.ThrowsAsync<OpenBaoAppRoleHatasi>(() => giris.GirisAsync(openBao.RoleId, secretId));
        Assert.Null(ucuncu.InnerException);
        Assert.False(ucuncu.ToString().Contains(secretId, StringComparison.Ordinal), "Giris hatasi SecretID tasimamali.");
        Assert.True((int)await openBao.GirisDurumuAsync(secretId) is >= 400 and < 500, "Tukenen SecretID istemci hatasi olmali.");
        await AuditHassasDegerTaramasiAsync();
    }

    [Fact]
    public async Task AppRoleTokeniYalnizIkiTenantinExactDataPathiniOkur()
    {
        using var giris = openBao.GirisOlustur();
        var secretId = await giris.WrappedSecretIdCozAsync(openBao.WrappedSecretIdAl());
        openBao.HassasDegerEkle("secret-id", secretId);
        using var saglayici = new OpenBaoAppRoleTokenSaglayici(giris, openBao.RoleId, secretId);
        using var okuyucu = openBao.OkuyucuOlustur();

        var a = await okuyucu.OkuAsync(OpenBaoKonteyneri.Metadata(openBao.TenantA), saglayici);
        var b = await okuyucu.OkuAsync(OpenBaoKonteyneri.Metadata(openBao.TenantB), saglayici);
        Assert.True(string.Equals(a.Deger, openBao.GuncelParola(openBao.TenantA), StringComparison.Ordinal), "Tenant A parolasi eslesmedi.");
        Assert.True(string.Equals(b.Deger, openBao.GuncelParola(openBao.TenantB), StringComparison.Ordinal), "Tenant B parolasi eslesmedi.");
        Assert.False(string.Equals(a.Deger, b.Deger, StringComparison.Ordinal), "Tenant parolalari ayri olmali.");

        var ucuncuTenant = await Assert.ThrowsAsync<OpenBaoOkumaHatasi>(
            () => okuyucu.OkuAsync(OpenBaoKonteyneri.Metadata(openBao.TenantC), saglayici));
        Assert.Equal(OpenBaoOkumaHataSinifi.YetkiReddedildi, ucuncuTenant.Sinif);

        var token = (await saglayici.AlAsync()).Deger;
        openBao.HassasDegerEkle("approle-token", token);
        var reddedilecekParola = OpenBaoKonteyneri.YeniParola();
        openBao.HassasDegerEkle("reddedilen-yazma-parolasi", reddedilecekParola);
        var tenantA = $"{openBao.TenantA:D}";
        var istekler = new (HttpMethod Yontem, string Yol, object? Govde)[]
        {
            (HttpMethod.Get, $"v1/tenant-db/metadata/tenants/{tenantA}/db", null),
            (HttpMethod.Get, "v1/tenant-db/metadata/tenants/?list=true", null),
            (new HttpMethod("LIST"), "v1/tenant-db/metadata/tenants/", null),
            (HttpMethod.Post, $"v1/tenant-db/data/tenants/{tenantA}/db", new { data = new { password = reddedilecekParola } }),
            (HttpMethod.Delete, $"v1/tenant-db/data/tenants/{tenantA}/db", null),
            (HttpMethod.Delete, $"v1/tenant-db/metadata/tenants/{tenantA}/db", null),
            (HttpMethod.Get, $"v1/tenant-db/data/tenants/{openBao.TenantC:D}/db", null),
            (HttpMethod.Get, "v1/tenant-db/config", null),
            // default policy bagli olsaydi lookup-self izinli olurdu.
            (HttpMethod.Get, "v1/auth/token/lookup-self", null),
        };
        foreach (var (yontem, yol, govde) in istekler)
        {
            var durum = await openBao.DurumAsync(yontem, yol, token, govde);
            Assert.True(durum == HttpStatusCode.Forbidden, $"Runtime token {yontem} istegi 403 almadi: {(int)durum}.");
        }

        var tekrar = await okuyucu.OkuAsync(OpenBaoKonteyneri.Metadata(openBao.TenantA), saglayici);
        Assert.True(string.Equals(tekrar.Deger, openBao.GuncelParola(openBao.TenantA), StringComparison.Ordinal), "Reddedilen yazma parolayi degistirmemeli.");
        await AuditHassasDegerTaramasiAsync();
    }

    [Fact]
    public void RuntimePolitikasiVeAppRoleSiniriKatidir()
    {
        var politika = openBao.OkunanOkumaPolitikasi;
        var satirlar = politika.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var yollar = satirlar.Where(s => s.StartsWith("path ", StringComparison.Ordinal)).ToArray();
        Assert.Equal(
            [$"path \"tenant-db/data/tenants/{openBao.TenantA:D}/db\" {{", $"path \"tenant-db/data/tenants/{openBao.TenantB:D}/db\" {{"],
            yollar);
        Assert.All(satirlar.Where(s => s.StartsWith("capabilities", StringComparison.Ordinal)),
            s => Assert.Equal("capabilities = [\"read\"]", s));
        Assert.Equal(2, satirlar.Count(s => s.StartsWith("capabilities", StringComparison.Ordinal)));
        foreach (var yasak in new[] { "*", "+", "metadata", "list", "create", "update", "delete", "patch", "sudo", $"{openBao.TenantC:D}" })
            Assert.False(politika.Contains(yasak, StringComparison.Ordinal), $"Runtime politikasi yasak oge iceriyor: {yasak}");

        var rol = openBao.RolYapilandirmasi;
        Assert.True(rol.GetProperty("bind_secret_id").GetBoolean());
        Assert.True(rol.GetProperty("token_no_default_policy").GetBoolean());
        Assert.Equal([OpenBaoKonteyneri.OkumaPolitikasi],
            rol.GetProperty("token_policies").EnumerateArray().Select(p => p.GetString()!).ToArray());
        Assert.Equal(2, rol.GetProperty("secret_id_num_uses").GetInt32());
        Assert.Equal(600, rol.GetProperty("secret_id_ttl").GetInt64());
        Assert.Equal(120, rol.GetProperty("token_ttl").GetInt64());
        Assert.Equal(300, rol.GetProperty("token_max_ttl").GetInt64());
        Assert.Equal(0, rol.GetProperty("token_num_uses").GetInt32());
        Assert.Equal("service", rol.GetProperty("token_type").GetString());
        Assert.All(openBao.WrapTtlSaniyeleri, ttl => Assert.Equal(300, ttl));
    }

    [Fact]
    public async Task FixtureYaziciRotasyonuCachesizOkunurSonraYaziciRevokeEdilir()
    {
        using var giris = openBao.GirisOlustur();
        var secretId = await giris.WrappedSecretIdCozAsync(openBao.WrappedSecretIdAl());
        openBao.HassasDegerEkle("secret-id", secretId);
        using var saglayici = new OpenBaoAppRoleTokenSaglayici(giris, openBao.RoleId, secretId);
        using var okuyucu = openBao.OkuyucuOlustur();
        var metadata = OpenBaoKonteyneri.Metadata(openBao.TenantA);
        var token = await saglayici.AlAsync();
        openBao.HassasDegerEkle("approle-token", token.Deger);

        var once = await okuyucu.OkuAsync(metadata, saglayici);
        Assert.True(string.Equals(once.Deger, openBao.GuncelParola(openBao.TenantA), StringComparison.Ordinal), "Rotasyon oncesi parola eslesmedi.");

        var yeni = OpenBaoKonteyneri.YeniParola();
        openBao.HassasDegerEkle("tenant-parolasi", yeni);
        Assert.Equal(HttpStatusCode.OK, await openBao.ParolaYazAsync(openBao.YaziciToken, openBao.TenantA, yeni));
        openBao.ParolaKaydet(openBao.TenantA, yeni);

        var sonra = await okuyucu.OkuAsync(metadata, saglayici);
        Assert.True(string.Equals(sonra.Deger, yeni, StringComparison.Ordinal), "Rotasyon sonrasi ayni okuyucu yeni parolayi okumadi.");
        Assert.Same(token, await saglayici.AlAsync());

        Assert.Equal(HttpStatusCode.NoContent,
            await openBao.DurumAsync(HttpMethod.Post, "v1/auth/token/revoke-self", openBao.YaziciToken));
        var reddedilen = OpenBaoKonteyneri.YeniParola();
        openBao.HassasDegerEkle("reddedilen-yazma-parolasi", reddedilen);
        Assert.Equal(HttpStatusCode.Forbidden, await openBao.ParolaYazAsync(openBao.YaziciToken, openBao.TenantA, reddedilen));

        var son = await okuyucu.OkuAsync(metadata, saglayici);
        Assert.True(string.Equals(son.Deger, yeni, StringComparison.Ordinal), "Revoke edilen yazici parolayi degistirmemeli.");
        await AuditHassasDegerTaramasiAsync();
    }

    [Fact]
    public async Task AuditKaydiHmacliDirVeHassasDuzMetinIcermez()
    {
        using var giris = openBao.GirisOlustur();
        var secretId = await giris.WrappedSecretIdCozAsync(openBao.WrappedSecretIdAl());
        openBao.HassasDegerEkle("secret-id", secretId);
        var token = await giris.GirisAsync(openBao.RoleId, secretId);
        openBao.HassasDegerEkle("approle-token", token.Deger);
        using var okuyucu = openBao.OkuyucuOlustur();
        var a = await okuyucu.OkuAsync(OpenBaoKonteyneri.Metadata(openBao.TenantA), token);
        Assert.True(a.Deger.Length > 0);
        var c = await Assert.ThrowsAsync<OpenBaoOkumaHatasi>(
            () => okuyucu.OkuAsync(OpenBaoKonteyneri.Metadata(openBao.TenantC), token));
        Assert.Equal(OpenBaoOkumaHataSinifi.YetkiReddedildi, c.Sinif);

        var cihaz = openBao.AuditCihazlari.GetProperty("tbp-audit/");
        Assert.Equal("file", cihaz.GetProperty("type").GetString());
        var secenekler = cihaz.GetProperty("options");
        Assert.Equal("false", secenekler.GetProperty("log_raw").GetString());
        Assert.Equal("true", secenekler.GetProperty("hmac_accessor").GetString());
        foreach (var tune in new[] { openBao.KvTune, openBao.AppRoleTune })
        {
            foreach (var anahtar in new[] { "audit_non_hmac_request_keys", "audit_non_hmac_response_keys" })
            {
                if (tune.TryGetProperty(anahtar, out var liste) && liste.ValueKind != JsonValueKind.Null)
                    Assert.Equal(0, liste.GetArrayLength());
            }
        }

        var metin = await AuditHassasDegerTaramasiAsync();

        var tenantlar = new[] { openBao.TenantA, openBao.TenantB, openBao.TenantC }.Select(t => t.ToString("D")).ToArray();
        var ihlaller = new SortedSet<string>(StringComparer.Ordinal);
        var satirSayisi = 0;
        var aOkumasiGoruldu = false;
        var cReddiGoruldu = false;
        var hmacliTokenGoruldu = false;
        foreach (var satir in metin.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            satirSayisi++;
            using var belge = JsonDocument.Parse(satir);
            var kok = belge.RootElement;
            Tara(kok, string.Empty, tenantlar, ihlaller);
            if (!kok.TryGetProperty("request", out var istek) || !istek.TryGetProperty("path", out var yol))
                continue;
            var tip = kok.GetProperty("type").GetString();
            aOkumasiGoruldu |= tip == "response" && yol.GetString() == $"tenant-db/data/tenants/{tenantlar[0]}/db"
                && istek.GetProperty("operation").GetString() == "read" && !kok.TryGetProperty("error", out _);
            cReddiGoruldu |= tip == "response" && yol.GetString() == $"tenant-db/data/tenants/{tenantlar[2]}/db"
                && kok.TryGetProperty("error", out _);
            hmacliTokenGoruldu |= kok.TryGetProperty("auth", out var auth)
                && auth.TryGetProperty("client_token", out var ct)
                && ct.GetString()?.StartsWith("hmac-sha256:", StringComparison.Ordinal) == true;
        }

        Assert.True(satirSayisi > 0, "Audit kaydi bos.");
        Assert.True(ihlaller.Count == 0, $"Tenant ref request.path disinda: {string.Join(", ", ihlaller)}");
        Assert.True(aOkumasiGoruldu, "Tenant A okumasi audit'te yok.");
        Assert.True(cReddiGoruldu, "Tenant C reddi audit'te yok.");
        Assert.True(hmacliTokenGoruldu, "HMAC'li client_token audit'te yok.");
    }

    // xUnit test sirasi belirsiz oldugundan hassas deger ureten her test, o ana kadar biriken tum degerleri
    // guncel audit dosyasinda yeniden tarar. Ham audit veya deger yazilmaz; mesaj yalniz kategori tasir.
    private async Task<string> AuditHassasDegerTaramasiAsync()
    {
        var metin = await openBao.AuditKaydiniOkuAsync();
        foreach (var (kategori, deger) in openBao.HassasDegerler())
            Assert.False(metin.Contains(deger, StringComparison.Ordinal), $"Audit kaydinda duz metin hassas deger var: {kategori}");
        return metin;
    }

    // Yalniz JSON yolu (anahtar adlari) toplanir; deger veya tenant ref ihlal metnine yazilmaz.
    private static void Tara(JsonElement oge, string yol, string[] tenantlar, SortedSet<string> ihlaller)
    {
        switch (oge.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var alan in oge.EnumerateObject())
                {
                    var altYol = yol.Length == 0 ? alan.Name : $"{yol}.{alan.Name}";
                    if (tenantlar.Any(t => alan.Name.Contains(t, StringComparison.OrdinalIgnoreCase)))
                        ihlaller.Add($"{yol}.<anahtar>");
                    else
                        Tara(alan.Value, altYol, tenantlar, ihlaller);
                }
                break;
            case JsonValueKind.Array:
                foreach (var eleman in oge.EnumerateArray())
                    Tara(eleman, $"{yol}[]", tenantlar, ihlaller);
                break;
            case JsonValueKind.String:
                var deger = oge.GetString()!;
                if (yol != "request.path" && tenantlar.Any(t => deger.Contains(t, StringComparison.OrdinalIgnoreCase)))
                    ihlaller.Add(yol);
                break;
        }
    }
}
