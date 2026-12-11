using Microsoft.EntityFrameworkCore;
using Npgsql;
using TupBayiProje.Moduller.Tenancy.Domain;

namespace TupBayiProje.Moduller.Tenancy.Altyapi;

// TBP-67 / SOT-PRV-001 / ADR-016: migration kuyrugunun tek isli cekirdek worker'i.
// En eski Kuyrukta is claim'lenir (durum gecisi + xmin concurrency; eszamanli claim'ler
// kaybedeni fail-closed birakir), tenant DB'sine hedef surum uygulanir, ardindan
// registry satiri ve is tamamlamasi tek Master transaction'inda atomik yazilir —
// is Tamamlandi ise registry ilerlemistir, aksi ikisi de yazilmaz. Batch/throttle/
// recovery parametreleri TBP-68'e aittir; bu sinif tek isin sonucunu kanitlar.
public sealed class TenantMigrationIsleyici(MasterVeritabaniBaglami baglam, TimeProvider zaman)
{
    public const string HataKoduMetadataYok = "MIG_METADATA_YOK";
    public const string HataKoduUygulamaHatasi = "MIG_UYGULAMA_HATASI";

    public async Task<ProvisioningDurumu?> SiradakiIsiIsleAsync(
        string yonetimBaglantiDizesi, ITenantMigrationUygulayici uygulayici,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(yonetimBaglantiDizesi);
        ArgumentNullException.ThrowIfNull(uygulayici);

        var isi = await baglam.Set<TenantMigrationIsi>()
            .Where(kayit => kayit.Durum == ProvisioningDurumu.Kuyrukta)
            .OrderBy(kayit => kayit.OlusturmaZamani)
            .ThenBy(kayit => kayit.Id)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        if (isi is null)
        {
            return null;
        }

        var simdi = zaman.GetUtcNow();
        isi.CalistirmayaAl(simdi);
        await baglam.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            var metadata = await baglam.Set<TenantVeritabani>().AsNoTracking()
                .SingleOrDefaultAsync(kayit => kayit.TenantId == isi.TenantId, cancellationToken)
                .ConfigureAwait(false);
            if (metadata?.VeritabaniAdi is null)
            {
                isi.HataIleDusur(HataKoduMetadataYok, simdi);
            }
            else
            {
                var tenantDizesi = new NpgsqlConnectionStringBuilder(yonetimBaglantiDizesi)
                {
                    Database = metadata.VeritabaniAdi,
                }.ConnectionString;
                await uygulayici.UygulaAsync(tenantDizesi, isi.HedefSurumId, cancellationToken)
                    .ConfigureAwait(false);
                await RegistryIlerletVeTamamlaAsync(isi, simdi, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            isi.HataIleDusur(HataKoduUygulamaHatasi, simdi);
        }

        await baglam.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return isi.Durum;
    }

    // Registry yazimi ve is tamamlamasi ayni baglamda birikir; SaveChanges tek
    // transaction'dir. Registry hedef surumdeyse idempotent tamamlanir; gerideyse
    // SurumYukselt ilerletir; ilerideyse is kalici basarisizdir — retry ile
    // duzelmeyecek sinif oldugundan Basarisiz'a duser (ADR-016: kor tekrar yok).
    private async Task RegistryIlerletVeTamamlaAsync(
        TenantMigrationIsi isi, DateTimeOffset simdi, CancellationToken cancellationToken)
    {
        var surum = await baglam.Set<TenantMigrationSurumu>()
            .SingleOrDefaultAsync(kayit => kayit.TenantId == isi.TenantId, cancellationToken)
            .ConfigureAwait(false);

        if (surum is null)
        {
            baglam.Set<TenantMigrationSurumu>().Add(
                TenantMigrationSurumu.Olustur(isi.TenantId, isi.HedefSurumId, simdi));
            isi.Tamamla(simdi);
            return;
        }

        var karsilastirma = string.CompareOrdinal(isi.HedefSurumId, surum.SurumId);
        if (karsilastirma > 0)
        {
            surum.SurumYukselt(isi.HedefSurumId, simdi);
            isi.Tamamla(simdi);
        }
        else if (karsilastirma == 0)
        {
            isi.Tamamla(simdi);
        }
        else
        {
            isi.BasarisizYap(TenantMigrationSurumu.HataKoduSurumGeri, simdi);
        }
    }
}
