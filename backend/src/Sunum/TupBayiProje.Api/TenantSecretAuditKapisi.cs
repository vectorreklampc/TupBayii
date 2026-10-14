using TupBayiProje.Moduller.Audit.Altyapi;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Api;

// Secret provider sonucu hazir olsa bile, audit karari kalici olmadan parola host akisina salinmaz.
// Bu kapinin dis yuzeyi raw tenant/ref/secret kabul etmez; yalnizca server-side dogrulanmis baglam alir.
internal sealed class TenantSecretAuditKapisi
{
    private readonly Func<CancellationToken, Task<TenantVeritabaniMetadatasi>> _metadataOku;
    private readonly Func<TenantVeritabaniMetadatasi, CancellationToken, Task<TenantVeritabaniParolasi>> _secretOku;
    private readonly Func<DenetimKarari, CancellationToken, Task<DenetimYazmaSonucu>> _auditYaz;

    internal TenantSecretAuditKapisi(
        Func<CancellationToken, Task<TenantVeritabaniMetadatasi>> metadataOku,
        Func<TenantVeritabaniMetadatasi, CancellationToken, Task<TenantVeritabaniParolasi>> secretOku,
        Func<DenetimKarari, CancellationToken, Task<DenetimYazmaSonucu>> auditYaz)
    {
        _metadataOku = metadataOku ?? throw new ArgumentNullException(nameof(metadataOku));
        _secretOku = secretOku ?? throw new ArgumentNullException(nameof(secretOku));
        _auditYaz = auditYaz ?? throw new ArgumentNullException(nameof(auditYaz));
    }

    internal async Task<TenantSecretAuditSonucu> OkuVeYetkilendirAsync(
        DogrulanmisTenantBaglami tenantBaglami,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(tenantBaglami);
        if (!cancellationToken.CanBeCanceled)
            return TenantSecretAuditSonucu.Belirsiz;

        TenantVeritabaniMetadatasi metadata;
        try
        {
            metadata = await _metadataOku(cancellationToken).ConfigureAwait(false);
        }
        catch (TenantVeritabaniMetadataHatasi)
        {
            return await ReddetAsync(tenantBaglami, "METADATA_GECERSIZ", cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            return TenantSecretAuditSonucu.Belirsiz;
        }

        if (metadata.TenantId != tenantBaglami.TenantId)
            return await ReddetAsync(tenantBaglami, "METADATA_GECERSIZ", cancellationToken).ConfigureAwait(false);

        TenantVeritabaniParolasi parola;
        try
        {
            parola = await _secretOku(metadata, cancellationToken).ConfigureAwait(false);
        }
        catch (OpenBaoOkumaHatasi hata)
        {
            var gerekce = hata.Sinif switch
            {
                OpenBaoOkumaHataSinifi.SecretBulunamadi => "SECRET_BULUNAMADI",
                OpenBaoOkumaHataSinifi.YetkiReddedildi or OpenBaoOkumaHataSinifi.TokenGecersiz => "ERISIM_REDDEDILDI",
                OpenBaoOkumaHataSinifi.SaglayiciErisilemedi or OpenBaoOkumaHataSinifi.YanitGecersiz => "SECRET_SAGLAYICI_ERISILEMIYOR",
                _ => "SECRET_SAGLAYICI_ERISILEMIYOR",
            };
            return await ReddetAsync(tenantBaglami, gerekce, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            return TenantSecretAuditSonucu.Belirsiz;
        }

        DenetimYazmaSonucu audit;
        try
        {
            audit = await _auditYaz(DenetimKarariFabrikasi.IzinKarariOlustur(tenantBaglami), cancellationToken)
                .ConfigureAwait(false);
        }
        catch
        {
            return TenantSecretAuditSonucu.Belirsiz;
        }

        if (audit is not (DenetimYazmaSonucu.Kalici or DenetimYazmaSonucu.Tekrar)
            || cancellationToken.IsCancellationRequested)
        {
            return TenantSecretAuditSonucu.Belirsiz;
        }

        return TenantSecretAuditSonucu.Salindi(parola);
    }

    private async Task<TenantSecretAuditSonucu> ReddetAsync(
        DogrulanmisTenantBaglami tenantBaglami,
        string gerekce,
        CancellationToken cancellationToken)
    {
        try
        {
            var sonuc = await _auditYaz(
                DenetimKarariFabrikasi.ReddetKarariOlustur(tenantBaglami, gerekce), cancellationToken)
                .ConfigureAwait(false);
            return sonuc is DenetimYazmaSonucu.Kalici or DenetimYazmaSonucu.Tekrar
                ? TenantSecretAuditSonucu.Reddedildi
                : TenantSecretAuditSonucu.Belirsiz;
        }
        catch
        {
            return TenantSecretAuditSonucu.Belirsiz;
        }
    }
}

internal enum TenantSecretAuditSonucSinifi { Salindi, Reddedildi, Belirsiz }

internal sealed class TenantSecretAuditSonucu
{
    private TenantSecretAuditSonucu(TenantSecretAuditSonucSinifi sinif, TenantVeritabaniParolasi? parola)
    {
        Sinif = sinif;
        Parola = parola;
    }

    internal TenantSecretAuditSonucSinifi Sinif { get; }
    internal TenantVeritabaniParolasi? Parola { get; }
    internal static TenantSecretAuditSonucu Salindi(TenantVeritabaniParolasi parola) => new(TenantSecretAuditSonucSinifi.Salindi, parola);
    internal static TenantSecretAuditSonucu Reddedildi => new(TenantSecretAuditSonucSinifi.Reddedildi, null);
    internal static TenantSecretAuditSonucu Belirsiz => new(TenantSecretAuditSonucSinifi.Belirsiz, null);
}
