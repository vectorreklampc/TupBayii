using System.Net;
using System.Security.Cryptography.X509Certificates;
using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace TupBayiProje.Moduller.Tenancy.Altyapi;

// TBP-187 / SOT-PRV-001: tenant runtime parolasinin OpenBao KV v2 yazimi. Okuyucunun
// (OpenBaoTenantSecretOkuyucu) simetrigidir; adres ve secret referansi dogrulanmis
// metadata'dan turetilir, parola govde disinda hicbir yere yazilmaz.
internal sealed class OpenBaoTenantSecretYazici : IDisposable
{
    private static readonly TimeSpan YazmaButcesi = TimeSpan.FromSeconds(4);
    private readonly HttpClient _istemci;
    private readonly Uri _kokAdres;

    private OpenBaoTenantSecretYazici(HttpClient istemci, Uri kokAdres)
    {
        _istemci = istemci;
        _kokAdres = kokAdres;
    }

    // Yalniz friend test assembly'sinin sahte handler'i icin; urun cagrisi TLS factory'sinden gecer.
    internal static OpenBaoTenantSecretYazici TestIcinOlustur(HttpMessageHandler handler, Uri kokAdres)
    {
        OpenBaoTenantSecretOkuyucu.KokAdresiDogrula(kokAdres);
        return new OpenBaoTenantSecretYazici(new HttpClient(handler, disposeHandler: true), kokAdres);
    }

    internal static OpenBaoTenantSecretYazici TlsIleOlustur(Uri kokAdres, X509Certificate2 guvenilirCa)
        => TlsIleOlustur(kokAdres, guvenilirCa, null);

    internal static OpenBaoTenantSecretYazici TlsIleOlustur(
        Uri kokAdres,
        X509Certificate2 guvenilirCa,
        Func<SocketsHttpConnectionContext, CancellationToken, ValueTask<Stream>>? connectCallback)
    {
        OpenBaoTenantSecretOkuyucu.KokAdresiDogrula(kokAdres);
        var handler = OpenBaoTenantSecretOkuyucu.TlsHandlerOlustur(guvenilirCa);
        handler.ConnectCallback = connectCallback;
        return new OpenBaoTenantSecretYazici(
            new HttpClient(handler, disposeHandler: true), kokAdres);
    }

    public void Dispose() => _istemci.Dispose();

    internal async Task YazAsync(
        TenantVeritabaniMetadatasi metadata,
        OpenBaoAppRoleTokenSaglayici tokenSaglayici,
        TenantVeritabaniParolasi parola,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(tokenSaglayici);
        var token = await tokenSaglayici.AlAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await YazAsync(metadata, token, parola, cancellationToken).ConfigureAwait(false);
        }
        catch (OpenBaoOkumaHatasi hata) when (hata.Sinif == OpenBaoOkumaHataSinifi.TokenGecersiz)
        {
            var yenilenen = await tokenSaglayici.YenileAsync(token, cancellationToken).ConfigureAwait(false);
            await YazAsync(metadata, yenilenen, parola, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task YazAsync(
        TenantVeritabaniMetadatasi metadata,
        OpenBaoOkumaTokeni token,
        TenantVeritabaniParolasi parola,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(metadata);
        ArgumentNullException.ThrowIfNull(token);
        ArgumentNullException.ThrowIfNull(parola);
        if (!string.Equals(metadata.SecretReferansi, $"tenants/{metadata.TenantId:D}/db", StringComparison.Ordinal))
        {
            throw new OpenBaoOkumaHatasi(OpenBaoOkumaHataSinifi.YetkiReddedildi);
        }

        using var butce = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        butce.CancelAfter(YazmaButcesi);
        using var istek = new HttpRequestMessage(
            HttpMethod.Post,
            new Uri(_kokAdres, $"v1/tenant-db/data/tenants/{metadata.TenantId:D}/db"));
        istek.Headers.TryAddWithoutValidation("X-Vault-Token", token.Deger);
        istek.Content = JsonContent.Create(new SecretGovdesi(new SecretVerisi(parola.Deger)));

        try
        {
            using var yanit = await _istemci.SendAsync(
                istek, HttpCompletionOption.ResponseHeadersRead, butce.Token).ConfigureAwait(false);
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

            if (yanit.StatusCode != HttpStatusCode.OK && yanit.StatusCode != HttpStatusCode.NoContent)
            {
                throw new OpenBaoOkumaHatasi(OpenBaoOkumaHataSinifi.YanitGecersiz);
            }
        }
        catch (Exception hata) when (
            hata is HttpRequestException or IOException or System.Security.Authentication.AuthenticationException
            || hata is OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            throw new OpenBaoOkumaHatasi(OpenBaoOkumaHataSinifi.SaglayiciErisilemedi);
        }
    }

    private sealed class SecretGovdesi(SecretVerisi data)
    {
        [JsonPropertyName("data")]
        public SecretVerisi Data { get; } = data;
    }

    private sealed class SecretVerisi(string password)
    {
        [JsonPropertyName("password")]
        public string Password { get; } = password;
    }
}
