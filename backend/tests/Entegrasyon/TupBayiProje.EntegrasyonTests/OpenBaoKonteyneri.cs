using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Configurations;
using DotNet.Testcontainers.Containers;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using Xunit;

namespace TupBayiProje.EntegrasyonTests;

// Gercek OpenBao v2.7.1: non-dev server, Raft storage, TLS 1.2/1.3 listener ve file audit device. Docker yoksa
// testler atlanmaz, hata verir. Sertifikalar test prosesinde uretilir ve yalniz byte[] resource mapping ile konteynere
// gider; host'ta gecici dosya yoktur. Root token, unseal key ve tum sentetik secret'lar yalniz bu proses belleginde
// yasar; CLI argumani, env, log veya dosyaya yazilmaz. Kurulum hatalari yanit govdesi degil yalniz adim+durum yazar.
#pragma warning disable CA1001 // Yasam dongusu xUnit IAsyncLifetime.DisposeAsync ile yonetilir.
public sealed class OpenBaoKonteyneri : IAsyncLifetime
#pragma warning restore CA1001
{
    internal const string Imaj =
        "openbao/openbao@sha256:6d2b93856e3fcf7b18ad855a0b51eaba474dc8b79cf554379ea32034797d2acf";
    internal const string OkumaPolitikasi = "tbp-tenant-db-okuma";
    internal const string YaziciPolitikasi = "tbp-tenant-db-fixture-yazici";
    internal const string IptalciPolitikasi = "tbp-fixture-token-iptalci";
    internal const string AppRoleAdi = "tbp-tenant-db-okuyucu";
    internal const string KisaAppRoleAdi = "tbp-tenant-db-okuyucu-kisa";
    // Saglayicinin 5 sn guvenlik payindan sonra token yerelde ~7 sn gecerli kalir; expiry reauth'u dakika beklemeden gorulur.
    internal const int KisaTokenTtlSaniye = 12;
    internal static readonly Uri KokAdres = new("https://openbao:8200/");
    private const string AuditDosyasi = "/openbao/audit/audit.log";
    private const ushort ApiPortu = 8200;
    private const uint OpenBaoUid = 100;
    private const uint OpenBaoGid = 1000;
    private const int WrappedSecretIdSayisi = 5;
    private static readonly TimeSpan IstekButcesi = TimeSpan.FromSeconds(15);

    private readonly Dictionary<Guid, string> _guncelParolalar = [];
    private readonly Queue<string> _wrappedSecretIdler = new();
    private readonly List<(string Kategori, string Deger)> _hassasDegerler = [];
    private readonly IContainer _konteyner;
    private readonly X509Certificate2 _ca;
    private readonly X509Certificate2 _yanlisCa;
    private HttpClient? _operator;

    public OpenBaoKonteyneri()
    {
        using var caAnahtari = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var caImzaci = CaOlustur("CN=tbp-openbao-test-ca", caAnahtari);
        using var sunucuAnahtari = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var sunucu = SunucuSertifikasiOlustur(caImzaci, sunucuAnahtari);
        _ca = X509CertificateLoader.LoadCertificate(caImzaci.RawData);
        using (var yanlisAnahtar = ECDsa.Create(ECCurve.NamedCurves.nistP256))
        using (var yanlisImzaci = CaOlustur("CN=tbp-openbao-test-ca", yanlisAnahtar))
        {
            // Ayni subject, farkli anahtar: yalniz isim eslesmesi degil gercek imza zinciri dogrulanir.
            _yanlisCa = X509CertificateLoader.LoadCertificate(yanlisImzaci.RawData);
        }

        // Dosyalar imajin openbao kullanicisina (uid 100, gid 1000) ait ve yalniz sahibince okunur kopyalanir.
        var yalnizSahip = UnixFileModes.UserRead | UnixFileModes.UserWrite;
        _konteyner = new ContainerBuilder(Imaj)
            // Entrypoint'in "server" kisayolu -dev-* bayraklari ekler; dogrudan bao server ile yalniz bu config yuklenir.
            .WithCommand("bao", "server", "-config=/openbao/config/tbp.hcl")
            .WithPortBinding(ApiPortu, assignRandomHostPort: true)
            .WithTmpfsMount("/openbao/data")
            .WithTmpfsMount("/openbao/audit")
            .WithResourceMapping(Encoding.UTF8.GetBytes(SunucuYapilandirmasi), "/openbao/config/tbp.hcl", OpenBaoUid, OpenBaoGid, yalnizSahip)
            .WithResourceMapping(Encoding.ASCII.GetBytes(sunucu.ExportCertificatePem()), "/openbao/config/tls/server.crt", OpenBaoUid, OpenBaoGid, yalnizSahip)
            .WithResourceMapping(Encoding.ASCII.GetBytes(sunucuAnahtari.ExportPkcs8PrivateKeyPem()), "/openbao/config/tls/server.key", OpenBaoUid, OpenBaoGid, yalnizSahip)
            .Build();
    }

    internal X509Certificate2 Ca => _ca;
    internal X509Certificate2 YanlisCa => _yanlisCa;
    internal Guid TenantA { get; } = Guid.CreateVersion7();
    internal Guid TenantB { get; } = Guid.CreateVersion7();
    internal Guid TenantC { get; } = Guid.CreateVersion7();
    internal string RoleId { get; private set; } = string.Empty;
    internal string RootToken { get; private set; } = string.Empty;
    internal string YaziciToken { get; private set; } = string.Empty;
    internal string IptalciToken { get; private set; } = string.Empty;
    internal string KisaRoleId { get; private set; } = string.Empty;
    internal string KisaWrappedSecretId { get; private set; } = string.Empty;
    internal string OkunanOkumaPolitikasi { get; private set; } = string.Empty;
    internal JsonElement SealDurumu { get; private set; }
    internal JsonElement RolYapilandirmasi { get; private set; }
    internal JsonElement AuditCihazlari { get; private set; }
    internal JsonElement KvTune { get; private set; }
    internal JsonElement AppRoleTune { get; private set; }
    internal IReadOnlyList<long> WrapTtlSaniyeleri { get; private set; } = [];

    public async Task InitializeAsync()
    {
        await _konteyner.StartAsync();
        _operator = new HttpClient(HandlerOlustur(_ca), disposeHandler: true) { Timeout = IstekButcesi };
        await BaslatilmamisOlanaKadarBekleAsync();

        var init = await BeklenenAsync("init", HttpStatusCode.OK, HttpMethod.Put, "v1/sys/init", null,
            new { secret_shares = 1, secret_threshold = 1 });
        RootToken = Metin(init, "root_token");
        HassasDegerEkle("root-token", RootToken);
        var unsealAnahtari = init.GetProperty("keys_base64")[0].GetString()!;
        HassasDegerEkle("unseal-key", unsealAnahtari);
        HassasDegerEkle("unseal-key-hex", init.GetProperty("keys")[0].GetString()!);

        var unseal = await BeklenenAsync("unseal", HttpStatusCode.OK, HttpMethod.Put, "v1/sys/unseal", null,
            new { key = unsealAnahtari });
        if (unseal.GetProperty("sealed").GetBoolean())
            throw new InvalidOperationException("OpenBao kurulum adimi basarisiz: unseal.");
        await AktifOlanaKadarBekleAsync();
        SealDurumu = await BeklenenAsync("seal-status", HttpStatusCode.OK, HttpMethod.Get, "v1/sys/seal-status", null);

        await BeklenenAsync("kv-mount", HttpStatusCode.NoContent, HttpMethod.Post, "v1/sys/mounts/tenant-db", RootToken,
            new { type = "kv", options = new Dictionary<string, string> { ["version"] = "2" } });
        await BeklenenAsync("okuma-politikasi", HttpStatusCode.NoContent, HttpMethod.Put,
            $"v1/sys/policies/acl/{OkumaPolitikasi}", RootToken, new { policy = OkumaPolitikasiMetni() });
        var politika = await BeklenenAsync("okuma-politikasi-oku", HttpStatusCode.OK, HttpMethod.Get,
            $"v1/sys/policies/acl/{OkumaPolitikasi}", RootToken);
        OkunanOkumaPolitikasi = politika.GetProperty("data").GetProperty("policy").GetString()!;
        await BeklenenAsync("yazici-politikasi", HttpStatusCode.NoContent, HttpMethod.Put,
            $"v1/sys/policies/acl/{YaziciPolitikasi}", RootToken, new { policy = YaziciPolitikasiMetni() });

        // Orphan: root revoke-self cocuk token'lari da iptal eder; fixture yazicisi rotation testine kadar yasamalidir.
        var yazici = await BeklenenAsync("yazici-token", HttpStatusCode.OK, HttpMethod.Post,
            "v1/auth/token/create-orphan", RootToken, new
            {
                policies = new[] { YaziciPolitikasi },
                no_default_policy = true,
                renewable = false,
                ttl = "10m",
                explicit_max_ttl = "15m",
                display_name = "tbp-fixture-yazici",
            });
        YaziciToken = yazici.GetProperty("auth").GetProperty("client_token").GetString()!;
        HassasDegerEkle("yazici-token", YaziciToken);
        HassasDegerEkle("yazici-accessor", yazici.GetProperty("auth").GetProperty("accessor").GetString()!);

        // Runtime token'in revoke-self/lookup-self yetkisi yoktur; sunucu tarafi token gecersizlestirme yalniz bu
        // fixture token'i ile yapilir. Yalniz auth/token/revoke update; okuma, yazma veya AppRole yetkisi yoktur.
        await BeklenenAsync("iptalci-politikasi", HttpStatusCode.NoContent, HttpMethod.Put,
            $"v1/sys/policies/acl/{IptalciPolitikasi}", RootToken,
            new { policy = "path \"auth/token/revoke\" {\n  capabilities = [\"update\"]\n}\n" });
        var iptalci = await BeklenenAsync("iptalci-token", HttpStatusCode.OK, HttpMethod.Post,
            "v1/auth/token/create-orphan", RootToken, new
            {
                policies = new[] { IptalciPolitikasi },
                no_default_policy = true,
                renewable = false,
                ttl = "10m",
                explicit_max_ttl = "15m",
                display_name = "tbp-fixture-iptalci",
            });
        IptalciToken = iptalci.GetProperty("auth").GetProperty("client_token").GetString()!;
        HassasDegerEkle("iptalci-token", IptalciToken);
        HassasDegerEkle("iptalci-accessor", iptalci.GetProperty("auth").GetProperty("accessor").GetString()!);

        foreach (var tenant in new[] { TenantA, TenantB, TenantC })
        {
            var parola = YeniParola();
            var durum = await ParolaYazAsync(YaziciToken, tenant, parola);
            if (durum != HttpStatusCode.OK)
                throw new InvalidOperationException($"OpenBao kurulum adimi basarisiz: tenant-secret ({(int)durum}).");
            ParolaKaydet(tenant, parola);
        }

        await BeklenenAsync("approle-auth", HttpStatusCode.NoContent, HttpMethod.Post, "v1/sys/auth/approle", RootToken,
            new { type = "approle" });
        await BeklenenAsync("approle-rol", HttpStatusCode.NoContent, HttpMethod.Post,
            $"v1/auth/approle/role/{AppRoleAdi}", RootToken, new
            {
                bind_secret_id = true,
                secret_id_num_uses = 2,
                secret_id_ttl = "10m",
                token_policies = new[] { OkumaPolitikasi },
                token_no_default_policy = true,
                token_type = "service",
                token_ttl = "2m",
                token_max_ttl = "5m",
                token_num_uses = 0,
            });
        RolYapilandirmasi = (await BeklenenAsync("approle-rol-oku", HttpStatusCode.OK, HttpMethod.Get,
            $"v1/auth/approle/role/{AppRoleAdi}", RootToken)).GetProperty("data").Clone();
        RoleId = Metin((await BeklenenAsync("role-id", HttpStatusCode.OK, HttpMethod.Get,
            $"v1/auth/approle/role/{AppRoleAdi}/role-id", RootToken)).GetProperty("data"), "role_id");
        HassasDegerEkle("role-id", RoleId);

        var ttller = new List<long>();
        for (var i = 0; i < WrappedSecretIdSayisi; i++)
        {
            var wrap = (await BeklenenAsync("wrapped-secret-id", HttpStatusCode.OK, HttpMethod.Post,
                $"v1/auth/approle/role/{AppRoleAdi}/secret-id", RootToken, new { }, wrapTtl: "300s"))
                .GetProperty("wrap_info");
            var token = Metin(wrap, "token");
            HassasDegerEkle("wrapped-secret-id", token);
            HassasDegerEkle("wrap-accessor", Metin(wrap, "accessor"));
            ttller.Add(wrap.GetProperty("ttl").GetInt64());
            _wrappedSecretIdler.Enqueue(token);
        }

        // Ayni okuma politikasi ve iki kullanimlik SecretID; yalniz token omru kisadir.
        await BeklenenAsync("kisa-approle-rol", HttpStatusCode.NoContent, HttpMethod.Post,
            $"v1/auth/approle/role/{KisaAppRoleAdi}", RootToken, new
            {
                bind_secret_id = true,
                secret_id_num_uses = 2,
                secret_id_ttl = "10m",
                token_policies = new[] { OkumaPolitikasi },
                token_no_default_policy = true,
                token_type = "service",
                token_ttl = $"{KisaTokenTtlSaniye}s",
                token_max_ttl = $"{KisaTokenTtlSaniye}s",
                token_num_uses = 0,
            });
        KisaRoleId = Metin((await BeklenenAsync("kisa-role-id", HttpStatusCode.OK, HttpMethod.Get,
            $"v1/auth/approle/role/{KisaAppRoleAdi}/role-id", RootToken)).GetProperty("data"), "role_id");
        HassasDegerEkle("role-id", KisaRoleId);
        var kisaWrap = (await BeklenenAsync("kisa-wrapped-secret-id", HttpStatusCode.OK, HttpMethod.Post,
            $"v1/auth/approle/role/{KisaAppRoleAdi}/secret-id", RootToken, new { }, wrapTtl: "300s"))
            .GetProperty("wrap_info");
        KisaWrappedSecretId = Metin(kisaWrap, "token");
        HassasDegerEkle("wrapped-secret-id", KisaWrappedSecretId);
        HassasDegerEkle("wrap-accessor", Metin(kisaWrap, "accessor"));
        ttller.Add(kisaWrap.GetProperty("ttl").GetInt64());

        WrapTtlSaniyeleri = ttller;
        AuditCihazlari = (await BeklenenAsync("audit-listesi", HttpStatusCode.OK, HttpMethod.Get, "v1/sys/audit", RootToken))
            .GetProperty("data").Clone();
        KvTune = (await BeklenenAsync("kv-tune", HttpStatusCode.OK, HttpMethod.Get, "v1/sys/mounts/tenant-db/tune", RootToken))
            .GetProperty("data").Clone();
        AppRoleTune = (await BeklenenAsync("approle-tune", HttpStatusCode.OK, HttpMethod.Get, "v1/sys/auth/approle/tune", RootToken))
            .GetProperty("data").Clone();

        await BeklenenAsync("root-revoke", HttpStatusCode.NoContent, HttpMethod.Post, "v1/auth/token/revoke-self", RootToken);
    }

    public async Task DisposeAsync()
    {
        _operator?.Dispose();
        await _konteyner.DisposeAsync();
        _ca.Dispose();
        _yanlisCa.Dispose();
    }

    // Urun TLS handler'i aynen kullanilir; yalniz TCP hedefi yayinlanan porta yonlenir. SNI, hostname ve
    // custom-root zinciri istek URI'sindeki host ile (urun sozlesmesi: openbao) gercekten dogrulanir.
    internal SocketsHttpHandler HandlerOlustur(X509Certificate2 guvenilirCa)
    {
        var handler = OpenBaoTenantSecretOkuyucu.TlsHandlerOlustur(guvenilirCa);
        handler.ConnectCallback = async (baglam, iptal) =>
        {
            if (baglam.DnsEndPoint.Port != ApiPortu)
                throw new HttpRequestException("Beklenmeyen OpenBao portu.");
            return await TcpAcAsync(iptal);
        };
        return handler;
    }

    internal async Task<Stream> TcpAcAsync(CancellationToken iptal)
    {
        var soket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await soket.ConnectAsync(_konteyner.Hostname, _konteyner.GetMappedPublicPort(ApiPortu), iptal);
            return new NetworkStream(soket, ownsSocket: true);
        }
        catch
        {
            soket.Dispose();
            throw;
        }
    }

    internal static X509ChainPolicy ZincirPolitikasi(X509Certificate2 guvenilirCa)
    {
        using var handler = OpenBaoTenantSecretOkuyucu.TlsHandlerOlustur(guvenilirCa);
        return handler.SslOptions.CertificateChainPolicy!.Clone();
    }

    internal OpenBaoAppRoleGiris GirisOlustur(X509Certificate2? ca = null) =>
        OpenBaoAppRoleGiris.TestIcinOlustur(HandlerOlustur(ca ?? _ca), KokAdres);

    internal OpenBaoTenantSecretOkuyucu OkuyucuOlustur(X509Certificate2? ca = null) =>
        OpenBaoTenantSecretOkuyucu.TestIcinOlustur(HandlerOlustur(ca ?? _ca), KokAdres);

    internal static TenantVeritabaniMetadatasi Metadata(Guid tenantId) =>
        new(tenantId, "tenant-db", 5432, "tenant_db", "tenant_runtime", $"tenants/{tenantId:D}/db");

    internal string WrappedSecretIdAl()
    {
        lock (_wrappedSecretIdler)
        {
            return _wrappedSecretIdler.Count > 0
                ? _wrappedSecretIdler.Dequeue()
                : throw new InvalidOperationException("Fixture wrapped SecretID havuzu tukendi.");
        }
    }

    internal string GuncelParola(Guid tenantId)
    {
        lock (_guncelParolalar) return _guncelParolalar[tenantId];
    }

    internal void ParolaKaydet(Guid tenantId, string parola)
    {
        HassasDegerEkle("tenant-parolasi", parola);
        lock (_guncelParolalar) _guncelParolalar[tenantId] = parola;
    }

    internal void HassasDegerEkle(string kategori, string deger)
    {
        ArgumentException.ThrowIfNullOrEmpty(deger);
        lock (_hassasDegerler) _hassasDegerler.Add((kategori, deger));
    }

    internal IReadOnlyList<(string Kategori, string Deger)> HassasDegerler()
    {
        lock (_hassasDegerler) return [.. _hassasDegerler];
    }

    internal static string YeniParola() => $"tbp-sentetik-{Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16))}";

    internal Task<HttpStatusCode> ParolaYazAsync(string token, Guid tenantId, string parola) =>
        DurumAsync(HttpMethod.Post, $"v1/tenant-db/data/tenants/{tenantId:D}/db", token,
            new { data = new { password = parola } });

    // Tuketilmis materyalin ham durum kodu; yalniz zaten kullanilmis wrapped token/SecretID ile cagrilir.
    internal Task<HttpStatusCode> UnwrapDurumuAsync(string wrappedToken) =>
        DurumAsync(HttpMethod.Post, "v1/sys/wrapping/unwrap", wrappedToken);

    internal Task<HttpStatusCode> TokenIptalEtAsync(string token) =>
        DurumAsync(HttpMethod.Post, "v1/auth/token/revoke", IptalciToken, new { token });

    internal Task<HttpStatusCode> GirisDurumuAsync(string secretId, string? roleId = null) =>
        DurumAsync(HttpMethod.Post, "v1/auth/approle/login", null, new { role_id = roleId ?? RoleId, secret_id = secretId });

    // Ham audit yalniz test belleginde doner; stdout'a veya artefakta yazilmaz. Docker archive API tmpfs icini
    // goremedigi icin dosya exec stdout'u ile (Docker API uzerinden dogrudan bellege) okunur.
    internal async Task<string> AuditKaydiniOkuAsync()
    {
        var sonuc = await _konteyner.ExecAsync(["cat", AuditDosyasi]);
        return sonuc.ExitCode == 0
            ? sonuc.Stdout
            : throw new InvalidOperationException($"Audit kaydi okunamadi ({sonuc.ExitCode}).");
    }

    internal async Task<HttpStatusCode> DurumAsync(HttpMethod yontem, string yol, string? token, object? govde = null) =>
        (await ApiAsync(yontem, yol, token, govde)).Durum;

    internal async Task<(HttpStatusCode Durum, JsonElement Govde)> ApiAsync(
        HttpMethod yontem, string yol, string? token, object? govde = null, string? wrapTtl = null)
    {
        using var istek = new HttpRequestMessage(yontem, new Uri(KokAdres, yol));
        if (token is not null) istek.Headers.TryAddWithoutValidation("X-Vault-Token", token);
        if (wrapTtl is not null) istek.Headers.TryAddWithoutValidation("X-Vault-Wrap-TTL", wrapTtl);
        if (govde is not null)
            istek.Content = new StringContent(JsonSerializer.Serialize(govde), Encoding.UTF8, "application/json");
        using var yanit = await _operator!.SendAsync(istek);
        var baytlar = await yanit.Content.ReadAsByteArrayAsync();
        if (baytlar.Length == 0) return (yanit.StatusCode, default);
        try
        {
            using var belge = JsonDocument.Parse(baytlar);
            return (yanit.StatusCode, belge.RootElement.Clone());
        }
        catch (JsonException)
        {
            return (yanit.StatusCode, default);
        }
    }

    private async Task<JsonElement> BeklenenAsync(
        string adim, HttpStatusCode beklenen, HttpMethod yontem, string yol, string? token,
        object? govde = null, string? wrapTtl = null)
    {
        var (durum, json) = await ApiAsync(yontem, yol, token, govde, wrapTtl);
        if (durum != beklenen)
            throw new InvalidOperationException($"OpenBao kurulum adimi basarisiz: {adim} ({(int)durum}).");
        return json;
    }

    // 501 = baslatilmamis non-dev server; listener TLS ile ayakta. Dev-mode olsaydi init edilmis donerdi.
    private async Task BaslatilmamisOlanaKadarBekleAsync()
    {
        var son = DateTime.UtcNow.AddSeconds(60);
        while (true)
        {
            try
            {
                var durum = await DurumAsync(HttpMethod.Get, "v1/sys/health", null);
                if (durum == HttpStatusCode.NotImplemented) return;
                throw new InvalidOperationException($"OpenBao beklenmeyen ilk durum: {(int)durum}.");
            }
            catch (HttpRequestException) when (DateTime.UtcNow < son)
            {
                await Task.Delay(250);
            }
        }
    }

    private async Task AktifOlanaKadarBekleAsync()
    {
        var son = DateTime.UtcNow.AddSeconds(60);
        while (await DurumAsync(HttpMethod.Get, "v1/sys/health", null) != HttpStatusCode.OK)
        {
            if (DateTime.UtcNow >= son)
                throw new InvalidOperationException("OpenBao Raft lideri aktif olmadi.");
            await Task.Delay(250);
        }
    }

    private static string Metin(JsonElement json, string ad) =>
        json.TryGetProperty(ad, out var deger) && deger.ValueKind == JsonValueKind.String && deger.GetString() is { Length: > 0 } metin
            ? metin
            : throw new InvalidOperationException($"OpenBao kurulum yaniti eksik: {ad}.");

    private string OkumaPolitikasiMetni() => $$"""
        path "tenant-db/data/tenants/{{TenantA:D}}/db" {
          capabilities = ["read"]
        }
        path "tenant-db/data/tenants/{{TenantB:D}}/db" {
          capabilities = ["read"]
        }
        """;

    private string YaziciPolitikasiMetni() => $$"""
        path "tenant-db/data/tenants/{{TenantA:D}}/db" {
          capabilities = ["create", "update"]
        }
        path "tenant-db/data/tenants/{{TenantB:D}}/db" {
          capabilities = ["create", "update"]
        }
        path "tenant-db/data/tenants/{{TenantC:D}}/db" {
          capabilities = ["create", "update"]
        }
        path "auth/token/revoke-self" {
          capabilities = ["update"]
        }
        """;

    // Non-dev server: Raft storage tmpfs'te, listener yalniz TLS 1.2-1.3. Audit device declarative tanimlidir;
    // log_raw kapali, accessor'lar HMAC'li. disable_mlock konteynerde IPC_LOCK gerektirmemek icindir.
    private const string SunucuYapilandirmasi = """
        ui = false
        disable_mlock = true
        log_level = "warn"
        api_addr = "https://openbao:8200"
        cluster_addr = "https://127.0.0.1:8201"

        storage "raft" {
          path = "/openbao/data"
          node_id = "tbp-openbao-test-1"
        }

        listener "tcp" {
          address = "0.0.0.0:8200"
          cluster_address = "127.0.0.1:8201"
          tls_disable = false
          tls_cert_file = "/openbao/config/tls/server.crt"
          tls_key_file = "/openbao/config/tls/server.key"
          tls_min_version = "tls12"
          tls_max_version = "tls13"
        }

        audit "file" "tbp-audit" {
          options {
            file_path = "/openbao/audit/audit.log"
            log_raw = "false"
            hmac_accessor = "true"
          }
        }
        """;

    private static X509Certificate2 CaOlustur(string ad, ECDsa anahtar)
    {
        var istek = new CertificateRequest(ad, anahtar, HashAlgorithmName.SHA256);
        istek.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, true, 0, true));
        istek.CertificateExtensions.Add(new X509KeyUsageExtension(
            X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
        istek.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(istek.PublicKey, false));
        return istek.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddDays(1));
    }

    private static X509Certificate2 SunucuSertifikasiOlustur(X509Certificate2 ca, ECDsa anahtar)
    {
        var istek = new CertificateRequest("CN=openbao", anahtar, HashAlgorithmName.SHA256);
        istek.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        istek.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
        istek.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], false));
        var san = new SubjectAlternativeNameBuilder();
        san.AddDnsName("openbao");
        istek.CertificateExtensions.Add(san.Build(true));
        istek.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(istek.PublicKey, false));
        istek.CertificateExtensions.Add(X509AuthorityKeyIdentifierExtension.CreateFromCertificate(ca, true, false));
        return istek.Create(ca, DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddHours(12),
            RandomNumberGenerator.GetBytes(16));
    }
}
