using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using TupBayiProje.Moduller.Tenancy.Domain;

namespace TupBayiProje.Moduller.Tenancy.Altyapi;

// TBP-187 / SOT-PRV-001 / INV-TEN-003: provisioning kuyrugunun tek isli cekirdek
// worker'i. En eski Kuyrukta is SKIP LOCKED ile atomik claim'lenir; ardindan tek
// claim sahibi su idempotent fiziksel adimlari sirayla kosar:
//   1) veritabani + tup semasi (TenantVeritabaniBootstrapper.FizikselKurulumAsync),
//   2) en az yetkili runtime rolu (TenantRuntimeRolKurucu),
//   3) OpenBao'ya parola yazimi (tenant-db/data/tenants/<id>/db),
//   4) hedef surume tenant migration isi (WHERE NOT EXISTS; canli is varsa tekrar acilmaz).
// Crash aninda bir sonraki claim ayni adimlari bastan tekrarlar — ikinci veritabani,
// yari kalmis rol veya cakisan secret uretmez; migration isi master'da claim/sonuc
// satiri tasiyan ayri yasam dongusundedir.
public sealed class TenantProvisioningIsleyici(MasterVeritabaniBaglami baglam, TimeProvider zaman)
{
    public const string HataKoduMetadataYok = "PRV_METADATA_YOK";
    public const string HataKoduKurulumHatasi = "PRV_KURULUM_HATASI";
    public const string HataKoduSecretHatasi = "PRV_SECRET_HATASI";

    public async Task<ProvisioningDurumu?> SiradakiIsiIsleAsync(
        string yonetimBaglantiDizesi,
        string hedefSurumId,
        ITenantVeritabaniSecretSaglayicisi secretSaglayici,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(yonetimBaglantiDizesi);
        ArgumentException.ThrowIfNullOrWhiteSpace(hedefSurumId);
        ArgumentNullException.ThrowIfNull(secretSaglayici);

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
            if (metadata?.VeritabaniAdi is null || metadata.Sunucu is null || metadata.Port is null
                || metadata.KullaniciAdi is null || metadata.SecretReferansi is null)
            {
                isi.HataIleDusur(HataKoduMetadataYok, simdi);
            }
            else
            {
                await TenantVeritabaniBootstrapper
                    .FizikselKurulumAsync(metadata.VeritabaniAdi, yonetimBaglantiDizesi, cancellationToken)
                    .ConfigureAwait(false);

                var parola = ParolaUret();
                await TenantRuntimeRolKurucu
                    .KurAsync(yonetimBaglantiDizesi, metadata.VeritabaniAdi, metadata.KullaniciAdi, parola, cancellationToken)
                    .ConfigureAwait(false);

                await secretSaglayici
                    .YazAsync(
                        new TenantVeritabaniMetadatasi(
                            metadata.TenantId,
                            metadata.Sunucu,
                            metadata.Port.Value,
                            metadata.VeritabaniAdi,
                            metadata.KullaniciAdi,
                            metadata.SecretReferansi),
                        new TenantVeritabaniParolasi(parola),
                        cancellationToken)
                    .ConfigureAwait(false);

                await MigrationIsiAcAsync(isi.TenantId, hedefSurumId, simdi, cancellationToken).ConfigureAwait(false);
                isi.Tamamla(simdi);
            }
        }
        catch (OpenBaoOkumaHatasi) when (!cancellationToken.IsCancellationRequested)
        {
            isi.HataIleDusur(HataKoduSecretHatasi, simdi);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            isi.HataIleDusur(HataKoduKurulumHatasi, simdi);
        }

        await baglam.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return isi.Durum;
    }

    // Atomik claim: en eski Kuyrukta satir tek UPDATE ile Calisiyor'a cekilir;
    // eszamanli calistiricilar kilitli satiri atlar.
    private async Task<TenantProvisioningIsi?> AtomikClaimAsync(
        DateTimeOffset simdi, CancellationToken cancellationToken)
    {
        var kimlikler = await baglam.Database
            .SqlQuery<Guid>($"""
                UPDATE master.tenant_provisioning_isi
                SET durum = 'Calisiyor', guncelleme_zamani = {simdi}
                WHERE id = (
                    SELECT id FROM master.tenant_provisioning_isi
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

        var isi = await baglam.Set<TenantProvisioningIsi>()
            .SingleAsync(kayit => kayit.Id == kimlikler[0], cancellationToken)
            .ConfigureAwait(false);
        await baglam.Entry(isi).ReloadAsync(cancellationToken).ConfigureAwait(false);
        return isi;
    }

    // Hedef surume migration isi; canli (Kuyrukta/Calisiyor/Hatali) is varken ikinci
    // kayit yazilmaz — ix_tenant_migration_isi_tenant_canli'in kaynak tarafinda
    // WHERE NOT EXISTS ile ayni karar verilir, check-then-act degildir.
    private async Task MigrationIsiAcAsync(
        Guid tenantId, string hedefSurumId, DateTimeOffset simdi, CancellationToken cancellationToken)
    {
        await baglam.Database.ExecuteSqlAsync($"""
            INSERT INTO master.tenant_migration_isi
                (id, tenant_id, hedef_surum_id, durum, deneme_sayisi, son_hata_kodu, olusturma_zamani, guncelleme_zamani)
            SELECT uuidv7(), {tenantId}, {hedefSurumId}, 'Kuyrukta', 0, NULL, {simdi}, {simdi}
            WHERE NOT EXISTS (
                SELECT 1 FROM master.tenant_migration_isi
                WHERE tenant_id = {tenantId}
                  AND durum IN ('Kuyrukta', 'Calisiyor', 'Hatali'))
              AND NOT EXISTS (
                SELECT 1 FROM master.tenant_migration_isi
                WHERE tenant_id = {tenantId}
                  AND hedef_surum_id = {hedefSurumId})
            """, cancellationToken).ConfigureAwait(false);
    }

    // 256 bit rastgele parola; base64url alfabeli, baglanti dizesine guvenle gomulur.
    private static string ParolaUret() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');
}
