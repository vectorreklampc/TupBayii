using System.Net;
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

    internal async Task<OpenBaoOkumaTokeni> GirisAsync(string roleId, string secretId, CancellationToken cancellationToken = default)
    {
        MetinDogrula(roleId, nameof(roleId));
        MetinDogrula(secretId, nameof(secretId));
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
            var govde = await yanit.Content.ReadAsByteArrayAsync(butce.Token);
            if (govde.Length > AzamiGovdeBayti) throw new OpenBaoAppRoleHatasi(OpenBaoAppRoleHataSinifi.YanitGecersiz);
            try
            {
                using var json = JsonDocument.Parse(govde);
                var auth = json.RootElement.GetProperty("auth");
                var deger = auth.GetProperty("client_token").GetString();
                if (auth.ValueKind != JsonValueKind.Object || string.IsNullOrEmpty(deger))
                    throw new OpenBaoAppRoleHatasi(OpenBaoAppRoleHataSinifi.YanitGecersiz);
                return new OpenBaoOkumaTokeni(deger);
            }
            catch (Exception hata) when (hata is KeyNotFoundException or InvalidOperationException or JsonException)
            {
                throw new OpenBaoAppRoleHatasi(OpenBaoAppRoleHataSinifi.YanitGecersiz);
            }
        }
        catch (Exception hata) when (hata is HttpRequestException or IOException || hata is OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            throw new OpenBaoAppRoleHatasi(OpenBaoAppRoleHataSinifi.SaglayiciErisilemedi);
        }
        finally { _kilit.Release(); }
    }

    public void Dispose() { _kilit.Dispose(); _istemci.Dispose(); }

    private static void MetinDogrula(string deger, string ad)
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
