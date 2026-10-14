using System.Security.Cryptography.X509Certificates;

namespace TupBayiProje.Moduller.Tenancy.Altyapi;

// Host composition root'un kullanabilecegi tek OpenBao secret siniri.
// Tenant secimi, secret referansi ve credential materyali istemciden alinmaz.
public interface ITenantVeritabaniSecretSaglayicisi : IDisposable
{
    Task<TenantVeritabaniParolasi> OkuAsync(
        TenantVeritabaniMetadatasi metadata,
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
    private readonly SemaphoreSlim _baslatmaKilit = new(1, 1);
    private OpenBaoAppRoleGiris? _giris;
    private OpenBaoAppRoleTokenSaglayici? _tokenSaglayici;
    private OpenBaoTenantSecretOkuyucu? _okuyucu;
    private int _disposed;

    internal OpenBaoTenantVeritabaniSecretSaglayicisi(
        Uri kokAdres,
        X509Certificate2 guvenilirCa,
        string roleIdYolu,
        string wrappedSecretIdYolu)
    {
        _kokAdres = kokAdres ?? throw new ArgumentNullException(nameof(kokAdres));
        _guvenilirCa = guvenilirCa ?? throw new ArgumentNullException(nameof(guvenilirCa));
        _kimlikDosyasi = OpenBaoAppRoleKimlikDosyasi.Olustur(roleIdYolu, wrappedSecretIdYolu);
    }

    public async Task<TenantVeritabaniParolasi> OkuAsync(
        TenantVeritabaniMetadatasi metadata,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(metadata);
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        await BaslatAsync(cancellationToken).ConfigureAwait(false);
        return await _okuyucu!.OkuAsync(metadata, _tokenSaglayici!, cancellationToken).ConfigureAwait(false);
    }

    private async Task BaslatAsync(CancellationToken cancellationToken)
    {
        if (_okuyucu is not null) return;
        await _baslatmaKilit.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_okuyucu is not null) return;
            var roleId = await _kimlikDosyasi.RoleIdOkuAsync(cancellationToken).ConfigureAwait(false);
            var wrappedSecretId = await _kimlikDosyasi.WrappedSecretIdTuketAsync(cancellationToken).ConfigureAwait(false);
            _giris = OpenBaoAppRoleGiris.TlsIleOlustur(_kokAdres, _guvenilirCa);
            var secretId = await _giris.WrappedSecretIdCozAsync(wrappedSecretId, cancellationToken).ConfigureAwait(false);
            _tokenSaglayici = new OpenBaoAppRoleTokenSaglayici(_giris, roleId, secretId);
            _okuyucu = OpenBaoTenantSecretOkuyucu.TlsIleOlustur(_kokAdres, _guvenilirCa);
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
        _tokenSaglayici?.Dispose();
        _giris?.Dispose();
        _kimlikDosyasi.Dispose();
        _baslatmaKilit.Dispose();
    }
}
