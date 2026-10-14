using System.Net;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;

namespace TupBayiProje.Moduller.Tenancy.Altyapi;

// AppRole giris siniri; wrapped SecretID teslimi ve audit kapisi tamamlanmadan urun akisina baglanmaz.
internal sealed class OpenBaoAppRoleGiris : IDisposable
{
    private const int AzamiGovdeBayti = 16 * 1024;
    private static readonly TimeSpan GirisButcesi = TimeSpan.FromSeconds(4);
    private readonly HttpClient _istemci;
    private readonly Uri _kokAdres;
    private readonly SemaphoreSlim _kilit = new(1, 1);

    private OpenBaoAppRoleGiris(HttpClient istemci, Uri kokAdres) { _istemci = istemci; _kokAdres = kokAdres; }

    internal static OpenBaoAppRoleGiris TestIcinOlustur(HttpMessageHandler handler, Uri kokAdres)
    {
        KokAdresiDogrula(kokAdres);
        return new OpenBaoAppRoleGiris(new HttpClient(handler, disposeHandler: true), kokAdres);
    }

    internal static OpenBaoAppRoleGiris TlsIleOlustur(Uri kokAdres, X509Certificate2 guvenilirCa)
    {
        KokAdresiDogrula(kokAdres);
        return new OpenBaoAppRoleGiris(
            new HttpClient(OpenBaoTenantSecretOkuyucu.TlsHandlerOlustur(guvenilirCa), disposeHandler: true),
            kokAdres);
    }

    internal async Task<OpenBaoOkumaTokeni> GirisAsync(string roleId, string secretId, CancellationToken cancellationToken = default)
    {
        OpenBaoAppRoleGiris.MetinDogrula(roleId, nameof(roleId));
        OpenBaoAppRoleGiris.MetinDogrula(secretId, nameof(secretId));
        await _kilit.WaitAsync(cancellationToken);
        try
        {
            using var butce = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            butce.CancelAfter(GirisButcesi);
            using var istek = new HttpRequestMessage(HttpMethod.Post, new Uri(_kokAdres, "v1/auth/approle/login"))
            {
                Content = new StringContent(JsonSerializer.Serialize(new { role_id = roleId, secret_id = secretId }), Encoding.UTF8, "application/json"),
            };
            using var yanit = await _istemci.SendAsync(istek, HttpCompletionOption.ResponseHeadersRead, butce.Token);
            if (yanit.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                throw new OpenBaoAppRoleHatasi(OpenBaoAppRoleHataSinifi.YetkiReddedildi);
            if (yanit.StatusCode != HttpStatusCode.OK || yanit.Content.Headers.ContentLength > AzamiGovdeBayti)
                throw new OpenBaoAppRoleHatasi(OpenBaoAppRoleHataSinifi.SaglayiciErisilemedi);
            var tampon = new byte[AzamiGovdeBayti + 1];
            await using (var akis = await yanit.Content.ReadAsStreamAsync(butce.Token))
            {
                var toplam = 0;
                while (toplam <= AzamiGovdeBayti)
                {
                    var okunan = await akis.ReadAsync(tampon.AsMemory(toplam, tampon.Length - toplam), butce.Token);
                    if (okunan == 0) break;
                    toplam += okunan;
                }
                if (toplam > AzamiGovdeBayti)
                    throw new OpenBaoAppRoleHatasi(OpenBaoAppRoleHataSinifi.YanitGecersiz);
                try
                {
                    using var json = JsonDocument.Parse(tampon.AsMemory(0, toplam));
                    if (!json.RootElement.TryGetProperty("auth", out var auth)
                        || auth.ValueKind != JsonValueKind.Object
                        || !auth.TryGetProperty("client_token", out var token)
                        || token.ValueKind != JsonValueKind.String
                        || string.IsNullOrEmpty(token.GetString()))
                        throw new OpenBaoAppRoleHatasi(OpenBaoAppRoleHataSinifi.YanitGecersiz);
                    DateTimeOffset? sonKullanmaUtc = null;
                    if (auth.TryGetProperty("lease_duration", out var lease)
                        && lease.ValueKind == JsonValueKind.Number
                        && lease.TryGetInt64(out var saniye)
                        && saniye > 0
                        && saniye <= TimeSpan.FromDays(30).TotalSeconds)
                    {
                        sonKullanmaUtc = DateTimeOffset.UtcNow.AddSeconds(saniye);
                    }

                    return new OpenBaoOkumaTokeni(token.GetString()!, sonKullanmaUtc);
                }
                catch (JsonException)
                {
                    throw new OpenBaoAppRoleHatasi(OpenBaoAppRoleHataSinifi.YanitGecersiz);
                }
            }
        }
        catch (Exception hata) when (hata is HttpRequestException or IOException || hata is OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            throw new OpenBaoAppRoleHatasi(OpenBaoAppRoleHataSinifi.SaglayiciErisilemedi);
        }
        finally { _kilit.Release(); }
    }

    // Wrapped SecretID once unwrap edilir; wrapped token login endpoint'ine secret_id olarak gonderilmez.
    internal async Task<string> WrappedSecretIdCozAsync(
        string wrappedToken,
        CancellationToken cancellationToken = default)
    {
        MetinDogrula(wrappedToken, nameof(wrappedToken));
        await _kilit.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            using var butce = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            butce.CancelAfter(GirisButcesi);
            using var istek = new HttpRequestMessage(
                HttpMethod.Post,
                new Uri(_kokAdres, "v1/sys/wrapping/unwrap"));
            istek.Headers.TryAddWithoutValidation("X-Vault-Token", wrappedToken);
            using var yanit = await _istemci.SendAsync(
                istek, HttpCompletionOption.ResponseHeadersRead, butce.Token).ConfigureAwait(false);
            if (yanit.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                throw new OpenBaoAppRoleHatasi(OpenBaoAppRoleHataSinifi.YetkiReddedildi);
            if (yanit.StatusCode != HttpStatusCode.OK
                || yanit.Content.Headers.ContentLength > AzamiGovdeBayti)
                throw new OpenBaoAppRoleHatasi(OpenBaoAppRoleHataSinifi.SaglayiciErisilemedi);

            var tampon = new byte[AzamiGovdeBayti + 1];
            await using var akis = await yanit.Content.ReadAsStreamAsync(butce.Token).ConfigureAwait(false);
            var toplam = 0;
            while (toplam <= AzamiGovdeBayti)
            {
                var okunan = await akis.ReadAsync(tampon.AsMemory(toplam), butce.Token).ConfigureAwait(false);
                if (okunan == 0) break;
                toplam += okunan;
            }
            if (toplam > AzamiGovdeBayti)
                throw new OpenBaoAppRoleHatasi(OpenBaoAppRoleHataSinifi.YanitGecersiz);

            try
            {
                using var json = JsonDocument.Parse(tampon.AsMemory(0, toplam));
                if (!json.RootElement.TryGetProperty("data", out var data)
                    || data.ValueKind != JsonValueKind.Object
                    || !data.TryGetProperty("secret_id", out var secretId)
                    || secretId.ValueKind != JsonValueKind.String
                    || string.IsNullOrEmpty(secretId.GetString()))
                    throw new OpenBaoAppRoleHatasi(OpenBaoAppRoleHataSinifi.YanitGecersiz);
                MetinDogrula(secretId.GetString()!, nameof(secretId));
                return secretId.GetString()!;
            }
            catch (JsonException)
            {
                throw new OpenBaoAppRoleHatasi(OpenBaoAppRoleHataSinifi.YanitGecersiz);
            }
            catch (ArgumentException)
            {
                throw new OpenBaoAppRoleHatasi(OpenBaoAppRoleHataSinifi.YanitGecersiz);
            }
        }
        catch (Exception hata) when (
            hata is HttpRequestException or IOException
            || hata is OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            throw new OpenBaoAppRoleHatasi(OpenBaoAppRoleHataSinifi.SaglayiciErisilemedi);
        }
        finally
        {
            _kilit.Release();
        }
    }

    public void Dispose() { _kilit.Dispose(); _istemci.Dispose(); }

    internal static void MetinDogrula(string deger, string ad)
    {
        if (string.IsNullOrEmpty(deger) || deger.Length > 4096 || deger.Any(k => k < '!' || k > '~'))
            throw new ArgumentException("AppRole kimlik degeri gecersiz.", ad);
    }

    private static void KokAdresiDogrula(Uri adres)
    {
        if (adres is null || !adres.IsAbsoluteUri || adres.Scheme != Uri.UriSchemeHttps
            || !string.Equals(adres.Host, "openbao", StringComparison.Ordinal) || adres.Port != 8200
            || adres.AbsolutePath != "/" || adres.Query.Length != 0 || adres.Fragment.Length != 0 || adres.UserInfo.Length != 0)
            throw new ArgumentException("OpenBao adresi gecersiz.", nameof(adres));
    }
}

internal enum OpenBaoAppRoleHataSinifi { YetkiReddedildi, SaglayiciErisilemedi, YanitGecersiz }

internal sealed class OpenBaoAppRoleHatasi(OpenBaoAppRoleHataSinifi sinif)
    : InvalidOperationException($"OpenBao AppRole girisi basarisiz: {sinif}.")
{
    internal OpenBaoAppRoleHataSinifi Sinif { get; } = sinif;
}

// AppRole token'i tek process icinde paylastirir; yenileme yalniz bir kez ucusa kalkar.
internal sealed class OpenBaoAppRoleTokenSaglayici : IDisposable
{
    private static readonly TimeSpan GuvenlikPayi = TimeSpan.FromSeconds(5);
    private readonly OpenBaoAppRoleGiris _giris;
    private readonly string _roleId;
    private readonly string _secretId;
    private readonly SemaphoreSlim _kilit = new(1, 1);
    private OpenBaoOkumaTokeni? _token;

    internal OpenBaoAppRoleTokenSaglayici(OpenBaoAppRoleGiris giris, string roleId, string secretId)
    {
        _giris = giris ?? throw new ArgumentNullException(nameof(giris));
        _roleId = roleId;
        _secretId = secretId;
        OpenBaoAppRoleGiris.MetinDogrula(roleId, nameof(roleId));
        OpenBaoAppRoleGiris.MetinDogrula(secretId, nameof(secretId));
    }

    internal async Task<OpenBaoOkumaTokeni> AlAsync(CancellationToken cancellationToken = default)
    {
        await _kilit.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_token is not null && GecerliMi(_token))
                return _token;

            _token = await _giris.GirisAsync(_roleId, _secretId, cancellationToken).ConfigureAwait(false);
            return _token;
        }
        finally { _kilit.Release(); }
    }

    internal async Task<OpenBaoOkumaTokeni> YenileAsync(OpenBaoOkumaTokeni kullanilan, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(kullanilan);
        await _kilit.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_token is not null && !ReferenceEquals(_token, kullanilan) && GecerliMi(_token))
                return _token;

            _token = await _giris.GirisAsync(_roleId, _secretId, cancellationToken).ConfigureAwait(false);
            return _token;
        }
        finally { _kilit.Release(); }
    }

    public void Dispose() => _kilit.Dispose();

    private static bool GecerliMi(OpenBaoOkumaTokeni token) =>
        token.SonKullanmaUtc is not null
        && token.SonKullanmaUtc.Value - DateTimeOffset.UtcNow > GuvenlikPayi;
}
