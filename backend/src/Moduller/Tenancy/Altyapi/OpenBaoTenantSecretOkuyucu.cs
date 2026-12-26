using System.Buffers;
using System.Net;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;

namespace TupBayiProje.Moduller.Tenancy.Altyapi;

// Ham provider siniri; Api'ye acilmaz. Token'in uretimi/teslimi ve audit-before-release ayrica tamamlanmadan
// bu okuyucu bir urun akisina baglanamaz. URL ref'ten degil, dogrulanmis metadata'nin tenant kimliginden turetilir.
internal sealed class OpenBaoTenantSecretOkuyucu : IDisposable
{
    private static readonly TimeSpan OkumaButcesi = TimeSpan.FromSeconds(4);
    private readonly HttpClient _istemci;
    private readonly Uri _kokAdres;

    private OpenBaoTenantSecretOkuyucu(HttpClient istemci, Uri kokAdres)
    {
        _istemci = istemci;
        _kokAdres = kokAdres;
    }

    // Yalniz friend test assembly'sinin sahte handler'i icin; urun cagrisi mutlaka TLS factory'sinden gecmelidir.
    internal static OpenBaoTenantSecretOkuyucu TestIcinOlustur(HttpMessageHandler handler, Uri kokAdres)
    {
        KokAdresiDogrula(kokAdres);
        return new OpenBaoTenantSecretOkuyucu(new HttpClient(handler, disposeHandler: true), kokAdres);
    }

    internal static OpenBaoTenantSecretOkuyucu TlsIleOlustur(Uri kokAdres, X509Certificate2 guvenilirCa)
        => TlsIleOlustur(kokAdres, guvenilirCa, null);

    internal static OpenBaoTenantSecretOkuyucu TlsIleOlustur(
        Uri kokAdres,
        X509Certificate2 guvenilirCa,
        Func<SocketsHttpConnectionContext, CancellationToken, ValueTask<Stream>>? connectCallback)
    {
        KokAdresiDogrula(kokAdres);
        var handler = TlsHandlerOlustur(guvenilirCa);
        handler.ConnectCallback = connectCallback;
        return new OpenBaoTenantSecretOkuyucu(
            new HttpClient(handler, disposeHandler: true), kokAdres);
    }

    internal static SocketsHttpHandler TlsHandlerOlustur(X509Certificate2 guvenilirCa)
    {
        ArgumentNullException.ThrowIfNull(guvenilirCa);
        if (!guvenilirCa.Extensions.OfType<X509BasicConstraintsExtension>().Any(kisit => kisit.CertificateAuthority))
        {
            throw new ArgumentException("OpenBao CA sertifikasi gecersiz.", nameof(guvenilirCa));
        }

        var zincir = new X509ChainPolicy
        {
            TrustMode = X509ChainTrustMode.CustomRootTrust,
            // Yerel pilot CA'sinda CRL/OCSP yoktur; yalniz bu pinli root ve hostname zinciri kabul edilir.
            RevocationMode = X509RevocationMode.NoCheck,
        };
        zincir.CustomTrustStore.Add(X509CertificateLoader.LoadCertificate(guvenilirCa.RawData));
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseProxy = false,
            UseCookies = false,
            AutomaticDecompression = DecompressionMethods.None,
            ConnectTimeout = OkumaButcesi,
            MaxResponseHeadersLength = 8,
            MaxConnectionsPerServer = 50,
            PooledConnectionLifetime = TimeSpan.FromMinutes(1),
        };
        handler.SslOptions.EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13;
        handler.SslOptions.CertificateChainPolicy = zincir;
        return handler;
    }

    public void Dispose() => _istemci.Dispose();

    internal async Task<TenantVeritabaniParolasi> OkuAsync(
        TenantVeritabaniMetadatasi metadata,
        OpenBaoOkumaTokeni token,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(metadata);
        ArgumentNullException.ThrowIfNull(token);
        KokAdresiDogrula(_kokAdres);
        if (!string.Equals(metadata.SecretReferansi, $"tenants/{metadata.TenantId:D}/db", StringComparison.Ordinal))
        {
            throw new OpenBaoOkumaHatasi(OpenBaoOkumaHataSinifi.YetkiReddedildi);
        }

        using var butce = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        butce.CancelAfter(OkumaButcesi);
        using var istek = new HttpRequestMessage(
            HttpMethod.Get,
            new Uri(_kokAdres, $"v1/tenant-db/data/tenants/{metadata.TenantId:D}/db"));
        istek.Headers.TryAddWithoutValidation("X-Vault-Token", token.Deger);

        try
        {
            using var yanit = await _istemci.SendAsync(istek, HttpCompletionOption.ResponseHeadersRead, butce.Token);
            if (yanit.StatusCode == HttpStatusCode.NotFound)
            {
                throw new OpenBaoOkumaHatasi(OpenBaoOkumaHataSinifi.SecretBulunamadi);
            }

            if (yanit.StatusCode == HttpStatusCode.Forbidden)
            {
                throw new OpenBaoOkumaHatasi(OpenBaoOkumaHataSinifi.YetkiReddedildi);
            }

            if (yanit.StatusCode == HttpStatusCode.Unauthorized)
            {
                throw new OpenBaoOkumaHatasi(OpenBaoOkumaHataSinifi.TokenGecersiz);
            }

            if (yanit.StatusCode == HttpStatusCode.TooManyRequests
                || (int)yanit.StatusCode >= 500)
            {
                throw new OpenBaoOkumaHatasi(OpenBaoOkumaHataSinifi.SaglayiciErisilemedi);
            }

            if (yanit.StatusCode != HttpStatusCode.OK
                || yanit.Content.Headers.ContentType?.MediaType != "application/json"
                || yanit.Content.Headers.ContentLength > TenantVeritabaniSecretYanitiAyristirici.AzamiGovdeBayti)
            {
                throw new OpenBaoOkumaHatasi(OpenBaoOkumaHataSinifi.YanitGecersiz);
            }

            var sinir = TenantVeritabaniSecretYanitiAyristirici.AzamiGovdeBayti;
            var tampon = ArrayPool<byte>.Shared.Rent(sinir + 1);
            try
            {
                using var akis = await yanit.Content.ReadAsStreamAsync(butce.Token);
                var toplam = 0;
                while (toplam <= sinir)
                {
                    var okunan = await akis.ReadAsync(tampon.AsMemory(toplam, sinir + 1 - toplam), butce.Token);
                    if (okunan == 0)
                    {
                        break;
                    }

                    toplam += okunan;
                }

                if (toplam > sinir)
                {
                    throw new OpenBaoOkumaHatasi(OpenBaoOkumaHataSinifi.YanitGecersiz);
                }

                try
                {
                    return TenantVeritabaniSecretYanitiAyristirici.Ayristir(tampon.AsMemory(0, toplam));
                }
                catch (TenantVeritabaniSecretHatasi hata)
                {
                    throw new OpenBaoOkumaHatasi(hata.Sinif == TenantVeritabaniSecretHataSinifi.SecretSilinmis
                        ? OpenBaoOkumaHataSinifi.SecretBulunamadi
                        : OpenBaoOkumaHataSinifi.YanitGecersiz);
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(tampon, clearArray: true);
            }
        }
        catch (Exception hata) when (
            hata is HttpRequestException or IOException or AuthenticationException
            || hata is OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            // URI, host, token ve ham provider hatasi ic istisna dahil disari tasinmaz.
            throw new OpenBaoOkumaHatasi(OpenBaoOkumaHataSinifi.SaglayiciErisilemedi);
        }
    }

    internal async Task<TenantVeritabaniParolasi> OkuAsync(
        TenantVeritabaniMetadatasi metadata,
        OpenBaoAppRoleTokenSaglayici tokenSaglayici,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(tokenSaglayici);
        var token = await tokenSaglayici.AlAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await OkuAsync(metadata, token, cancellationToken).ConfigureAwait(false);
        }
        catch (OpenBaoOkumaHatasi hata) when (hata.Sinif == OpenBaoOkumaHataSinifi.TokenGecersiz)
        {
            var yenilenen = await tokenSaglayici.YenileAsync(token, cancellationToken).ConfigureAwait(false);
            return await OkuAsync(metadata, yenilenen, cancellationToken).ConfigureAwait(false);
        }
    }

    internal static void KokAdresiDogrula(Uri adres)
    {
        if (adres is null || !adres.IsAbsoluteUri || adres.Scheme != Uri.UriSchemeHttps
            || !string.Equals(adres.Host, "openbao", StringComparison.Ordinal)
            || adres.Port != 8200 || adres.AbsolutePath != "/" || adres.Query.Length != 0
            || adres.Fragment.Length != 0 || adres.UserInfo.Length != 0)
        {
            throw new ArgumentException("OpenBao adresi gecersiz.", nameof(adres));
        }
    }
}

internal sealed class OpenBaoOkumaTokeni
{
    internal OpenBaoOkumaTokeni(string deger, DateTimeOffset? sonKullanmaUtc = null)
    {
        if (string.IsNullOrEmpty(deger) || deger.Length > 4096 || deger.Any(karakter => karakter < '!' || karakter > '~'))
        {
            throw new ArgumentException("OpenBao tokeni gecersiz.", nameof(deger));
        }

        Deger = deger;
        SonKullanmaUtc = sonKullanmaUtc;
    }

    internal string Deger { get; }
    internal DateTimeOffset? SonKullanmaUtc { get; }
}

public enum OpenBaoOkumaHataSinifi
{
    SecretBulunamadi,
    YetkiReddedildi,
    TokenGecersiz,
    SaglayiciErisilemedi,
    YanitGecersiz,
}

#pragma warning disable CA1032, CA1064 // Guvenli sabit mesaj; ham exception/token/ref hicbir zaman baglanmaz.
public sealed class OpenBaoOkumaHatasi(OpenBaoOkumaHataSinifi sinif)
    : InvalidOperationException($"OpenBao tenant secret okumasi basarisiz: {sinif}.")
#pragma warning restore CA1032, CA1064
{
    public OpenBaoOkumaHataSinifi Sinif { get; } = sinif;
}
