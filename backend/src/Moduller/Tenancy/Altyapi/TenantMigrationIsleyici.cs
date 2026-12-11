using Microsoft.EntityFrameworkCore;
using Npgsql;
using TupBayiProje.Moduller.Tenancy.Domain;

namespace TupBayiProje.Moduller.Tenancy.Altyapi;

// TBP-67 / SOT-PRV-001 / ADR-016: migration kuyrugunun tek isli cekirdek worker'i.
// En eski Kuyrukta is tek UPDATE ile atomik claim'lenir (FOR UPDATE SKIP LOCKED;
// eszamanli calistiricilar ayni satiri goremez), tenant DB'sine hedef surum uygulanir,
// ardindan registry satiri ve is tamamlamasi tek Master transaction'inda atomik
// yazilir — is Tamamlandi ise registry ilerlemistir, aksi ikisi de yazilmaz.
// Yonetim hatti (yonetimBaglantiDizesi) DDL icin tasarlanmis yetkili kanaldir;
// tenant runtime secret'i veri-yolu rollerindendir (TenantBaglantiCozucusu).
// Batch/throttle/recovery parametreleri TBP-68'e aittir; bu sinif tek isin sonucunu kanitlar.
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

        var simdi = zaman.GetUtcNow();
        var isi = await AtomikClaimAsync(simdi, cancellationToken).ConfigureAwait(false);
        if (isi is null)
        {
            return null;
        }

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

    // Atomik claim: tek UPDATE ifadesi en eski Kuyrukta satiri kilitler (SKIP LOCKED),
    // Kuyrukta->Calisiyor tek legal kenarini yazar ve kimligi dondurur. Eszamanli
    // calistiricilar ayni satiri goremez — kaybeden kilitli satiri atlar ve ya baska
    // is ya da null alir; xmin'e degil satir kilidine yaslanir.
    private async Task<TenantMigrationIsi?> AtomikClaimAsync(
        DateTimeOffset simdi, CancellationToken cancellationToken)
    {
        var kimlikler = await baglam.Database
            .SqlQuery<Guid>($"""
                UPDATE master.tenant_migration_isi
                SET durum = 'Calisiyor', guncelleme_zamani = {simdi}
                WHERE id = (
                    SELECT id FROM master.tenant_migration_isi
                    WHERE durum = 'Kuyrukta'
                    ORDER BY olusturma_zamani, id
                    LIMIT 1
                    FOR UPDATE SKIP LOCKED)
                RETURNING id AS "Value"
                """)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        if (kimlikler.Count == 0)
        {
            return null;
        }

        var isi = await baglam.Set<TenantMigrationIsi>()
            .SingleAsync(kayit => kayit.Id == kimlikler[0], cancellationToken)
            .ConfigureAwait(false);
        // Raw UPDATE baglam icindeki tracked ornegi atlar; kaydedilmis durumu tazele.
        await baglam.Entry(isi).ReloadAsync(cancellationToken).ConfigureAwait(false);
        return isi;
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
