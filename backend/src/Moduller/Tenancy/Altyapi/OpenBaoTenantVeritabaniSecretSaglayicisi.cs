using System.Security.Cryptography.X509Certificates;

namespace TupBayiProje.Moduller.Tenancy.Altyapi;

// Host composition root'un kullanabilecegi tek OpenBao secret siniri.
// Tenant secimi, secret referansi ve credential materyali istemciden alinmaz.
public interface ITenantVeritabaniSecretSaglayicisi : IDisposable
{
    Task<TenantVeritabaniParolasi> OkuAsync(
        TenantVeritabaniMetadatasi metadata,
        CancellationToken cancellationToken = default);

    // TBP-187: provisioning arka plan isi urettigi runtime parolasini ayni AppRole
    // kimligiyle yazar; parola dis kaynaktan degil cagirandan gelir.
    Task YazAsync(
        TenantVeritabaniMetadatasi metadata,
        TenantVeritabaniParolasi parola,
        CancellationToken cancellationToken = default);
}

public static class OpenBaoTenantVeritabaniSecretSaglayicisiFabrikasi
{
    public static ITenantVeritabaniSecretSaglayicisi Olustur(
        Uri kokAdres,
        X509Certificate2 guvenilirCa,
        string roleIdYolu,
        string wrappedSecretIdYolu) =>
        new OpenBaoTenantVeritabaniSecretSaglayicisi(
            kokAdres,
            guvenilirCa,
            roleIdYolu,
            wrappedSecretIdYolu);

}

internal sealed class OpenBaoTenantVeritabaniSecretSaglayicisi : ITenantVeritabaniSecretSaglayicisi
{
    private readonly Uri _kokAdres;
    private readonly X509Certificate2 _guvenilirCa;
    private readonly OpenBaoAppRoleKimlikDosyasi _kimlikDosyasi;
    private readonly Func<SocketsHttpConnectionContext, CancellationToken, ValueTask<Stream>>? _connectCallback;
    private readonly SemaphoreSlim _baslatmaKilit = new(1, 1);
    private OpenBaoAppRoleGiris? _giris;
    private OpenBaoAppRoleTokenSaglayici? _tokenSaglayici;
    private OpenBaoTenantSecretOkuyucu? _okuyucu;
    private OpenBaoTenantSecretYazici? _yazici;
    private int _disposed;

    internal OpenBaoTenantVeritabaniSecretSaglayicisi(
        Uri kokAdres,
        X509Certificate2 guvenilirCa,
        string roleIdYolu,
        string wrappedSecretIdYolu)
        : this(kokAdres, guvenilirCa, roleIdYolu, wrappedSecretIdYolu, null)
    {
    }

    internal OpenBaoTenantVeritabaniSecretSaglayicisi(
        Uri kokAdres,
        X509Certificate2 guvenilirCa,
        string roleIdYolu,
        string wrappedSecretIdYolu,
        Func<SocketsHttpConnectionContext, CancellationToken, ValueTask<Stream>>? connectCallback)
    {
        _kokAdres = kokAdres ?? throw new ArgumentNullException(nameof(kokAdres));
        ArgumentNullException.ThrowIfNull(guvenilirCa);
        _kimlikDosyasi = OpenBaoAppRoleKimlikDosyasi.Olustur(roleIdYolu, wrappedSecretIdYolu);
        // Saglayici kendi salt-sertifika kopyasinin sahibi olur; cagrinin verdigi nesneyi dispose etmez.
        _guvenilirCa = X509CertificateLoader.LoadCertificate(guvenilirCa.RawData);
        _connectCallback = connectCallback;
    }

    public async Task<TenantVeritabaniParolasi> OkuAsync(
        TenantVeritabaniMetadatasi metadata,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(metadata);
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        try
        {
            await BaslatAsync(cancellationToken).ConfigureAwait(false);
            return await _okuyucu!.OkuAsync(metadata, _tokenSaglayici!, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception hata) when (hata is OpenBaoKimlikDosyasiHatasi or OpenBaoAppRoleHatasi)
        {
            throw new OpenBaoOkumaHatasi(OpenBaoOkumaHataSinifi.SaglayiciErisilemedi);
        }
    }

    public async Task YazAsync(
        TenantVeritabaniMetadatasi metadata,
        TenantVeritabaniParolasi parola,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(metadata);
        ArgumentNullException.ThrowIfNull(parola);
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        try
        {
            await BaslatAsync(cancellationToken).ConfigureAwait(false);
            await _yazici!.YazAsync(metadata, _tokenSaglayici!, parola, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception hata) when (hata is OpenBaoKimlikDosyasiHatasi or OpenBaoAppRoleHatasi)
        {
            throw new OpenBaoOkumaHatasi(OpenBaoOkumaHataSinifi.SaglayiciErisilemedi);
        }
    }

    private async Task BaslatAsync(CancellationToken cancellationToken)
    {
        await _baslatmaKilit.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_okuyucu is not null) return;
            OpenBaoAppRoleGiris? giris = null;
            OpenBaoTenantSecretOkuyucu? okuyucu = null;
            OpenBaoTenantSecretYazici? yazici = null;
            try
            {
                // Yerel TLS/adres hatasi tek kullanimlik wrapped dosya tuketilmeden gorulur.
                giris = OpenBaoAppRoleGiris.TlsIleOlustur(_kokAdres, _guvenilirCa, _connectCallback);
                okuyucu = OpenBaoTenantSecretOkuyucu.TlsIleOlustur(_kokAdres, _guvenilirCa, _connectCallback);
                yazici = OpenBaoTenantSecretYazici.TlsIleOlustur(_kokAdres, _guvenilirCa, _connectCallback);
                var roleId = await _kimlikDosyasi.RoleIdOkuAsync(cancellationToken).ConfigureAwait(false);
                var wrappedSecretId = await _kimlikDosyasi.WrappedSecretIdTuketAsync(cancellationToken).ConfigureAwait(false);
                var secretId = await giris.WrappedSecretIdCozAsync(wrappedSecretId, cancellationToken).ConfigureAwait(false);
                _tokenSaglayici = new OpenBaoAppRoleTokenSaglayici(giris, roleId, secretId);
                _giris = giris;
                _okuyucu = okuyucu;
                _yazici = yazici;
                giris = null;
                okuyucu = null;
                yazici = null;
            }
            catch (ArgumentException)
            {
                throw new OpenBaoOkumaHatasi(OpenBaoOkumaHataSinifi.SaglayiciErisilemedi);
            }
            finally
            {
                okuyucu?.Dispose();
                yazici?.Dispose();
                giris?.Dispose();
            }
        }
        finally
        {
            _baslatmaKilit.Release();
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _okuyucu?.Dispose();
        _yazici?.Dispose();
        _tokenSaglayici?.Dispose();
        _giris?.Dispose();
        _guvenilirCa.Dispose();
        _kimlikDosyasi.Dispose();
        _baslatmaKilit.Dispose();
    }
}
