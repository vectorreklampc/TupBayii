using Microsoft.EntityFrameworkCore;

namespace TupBayiProje.Moduller.Tenancy.Altyapi;

// TBP-187 / ADR-016: yeni bir migration surumu yayimlandiginda mevcut tenant'lara
// is acan tarayici. Yalniz fiziksel kurulumu bitmis (provisioning isi Tamamlandi)
// ve registry'si hedefin gerisinde kalan tenant'lar icin is acar; canli is
// (Kuyrukta/Calisiyor/Hatali) varken ikinci kayit yazilmaz — secim WHERE NOT EXISTS
// ile tek deyimdedir, ix_tenant_migration_isi_tenant_canli kisiti da son savunmadir.
public sealed class TenantMigrationSurumTarayici(MasterVeritabaniBaglami baglam, TimeProvider zaman)
{
    public async Task<int> EksikIsleriAcAsync(
        string hedefSurumId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(hedefSurumId);

        var simdi = zaman.GetUtcNow();
        return await baglam.Database.ExecuteSqlAsync($"""
            INSERT INTO master.tenant_migration_isi
                (id, tenant_id, hedef_surum_id, durum, deneme_sayisi, son_hata_kodu, olusturma_zamani, guncelleme_zamani)
            SELECT uuidv7(), pi.tenant_id, {hedefSurumId}, 'Kuyrukta', 0, NULL, {simdi}, {simdi}
            FROM master.tenant_provisioning_isi pi
            LEFT JOIN master.tenant_migration_surumu s ON s.tenant_id = pi.tenant_id
            WHERE pi.durum = 'Tamamlandi'
              AND (s.surum_id IS NULL OR s.surum_id < {hedefSurumId})
              AND NOT EXISTS (
                  SELECT 1 FROM master.tenant_migration_isi mi
                  WHERE mi.tenant_id = pi.tenant_id
                    AND mi.durum IN ('Kuyrukta', 'Calisiyor', 'Hatali'))
              AND NOT EXISTS (
                  SELECT 1 FROM master.tenant_migration_isi mi
                  WHERE mi.tenant_id = pi.tenant_id
                    AND mi.hedef_surum_id = {hedefSurumId})
            """, cancellationToken).ConfigureAwait(false);
    }
}
