using Microsoft.EntityFrameworkCore;
using TupBayiProje.Moduller.Tenancy.Domain;

namespace TupBayiProje.Moduller.Tenancy.Altyapi;

// TBP-69 / SOT-PRV-001: provisioning yasam dongusunun uygulama servisi.
// Baslat: tenant kimligi, baglanti metadata'si ve kuyruk isi tek transaction'da
// yaratilir — biri olmadan digerleri yazilmaz ve is bootstrapper'in
// kosabilecegi tam girdidir. YenidenDene/IptalEt varligin acik gecis
// kenarlarini kullanir; uygunsuz cagri domainin PRV_GECIS_GECERSIZ hatasiyla
// state birakmadan reddedilir, servis yutmaz. Is isleme
// TenantVeritabaniBootstrapper'in; bu servis kuyruk ve sorgu yuzeyidir.
public sealed class TenantProvisioningServisi(MasterVeritabaniBaglami baglam, TimeProvider zaman)
{
    public async Task<TenantProvisioningKaydi> BaslatAsync(
        TenantProvisioningBaslatmaGirdisi girdi, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(girdi);
        var tenant = Tenant.Olustur();
        var veritabani = TenantVeritabani.Olustur(tenant.Id);
        veritabani.BaglantiYaz(girdi.Sunucu, girdi.Port, girdi.VeritabaniAdi, girdi.KullaniciAdi);
        var isi = TenantProvisioningIsi.KuyrugaAl(tenant.Id, zaman.GetUtcNow());
        baglam.Set<Tenant>().Add(tenant);
        baglam.Set<TenantVeritabani>().Add(veritabani);
        baglam.Set<TenantProvisioningIsi>().Add(isi);
        await baglam.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return KaydiOlustur(isi);
    }

    public async Task<TenantProvisioningKaydi?> DurumGetirAsync(
        Guid tenantId, CancellationToken cancellationToken = default) =>
        await baglam.Set<TenantProvisioningIsi>().AsNoTracking()
            .Where(isi => isi.TenantId == tenantId)
            .Select(isi => new TenantProvisioningKaydi(
                isi.Id,
                isi.TenantId,
                isi.Durum,
                isi.DenemeSayisi,
                isi.SonHataKodu,
                isi.OlusturmaZamani,
                isi.GuncellemeZamani))
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<TenantProvisioningKaydi?> YenidenDeneAsync(
        Guid tenantId, CancellationToken cancellationToken = default)
    {
        var isi = await IsiGetirAsync(tenantId, cancellationToken).ConfigureAwait(false);
        if (isi is null)
        {
            return null;
        }

        isi.TekrarKuyrugaAl(zaman.GetUtcNow());
        await baglam.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return KaydiOlustur(isi);
    }

    public async Task<TenantProvisioningKaydi?> IptalEtAsync(
        Guid tenantId, CancellationToken cancellationToken = default)
    {
        var isi = await IsiGetirAsync(tenantId, cancellationToken).ConfigureAwait(false);
        if (isi is null)
        {
            return null;
        }

        isi.IptalEt(zaman.GetUtcNow());
        await baglam.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return KaydiOlustur(isi);
    }

    // TBP-187 kabul 2: tenant "hazir", provisioning isi Tamamlandi VE hedef surum
    // registry'ye uygulanmissa sayilir; ikisinden biri eksikse false doner.
    public async Task<bool> HazirMiAsync(
        Guid tenantId, string hedefSurumId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(hedefSurumId);
        var isiTamam = await baglam.Set<TenantProvisioningIsi>().AsNoTracking()
            .AnyAsync(
                isi => isi.TenantId == tenantId && isi.Durum == ProvisioningDurumu.Tamamlandi,
                cancellationToken)
            .ConfigureAwait(false);
        if (!isiTamam)
        {
            return false;
        }

        var surum = await baglam.Set<TenantMigrationSurumu>().AsNoTracking()
            .SingleOrDefaultAsync(kayit => kayit.TenantId == tenantId, cancellationToken)
            .ConfigureAwait(false);
        return surum is not null && string.CompareOrdinal(surum.SurumId, hedefSurumId) >= 0;
    }

    private async Task<TenantProvisioningIsi?> IsiGetirAsync(Guid tenantId, CancellationToken cancellationToken) =>
        await baglam.Set<TenantProvisioningIsi>()
            .SingleOrDefaultAsync(isi => isi.TenantId == tenantId, cancellationToken)
            .ConfigureAwait(false);

    private static TenantProvisioningKaydi KaydiOlustur(TenantProvisioningIsi isi) =>
        new(
            isi.Id,
            isi.TenantId,
            isi.Durum,
            isi.DenemeSayisi,
            isi.SonHataKodu,
            isi.OlusturmaZamani,
            isi.GuncellemeZamani);
}
