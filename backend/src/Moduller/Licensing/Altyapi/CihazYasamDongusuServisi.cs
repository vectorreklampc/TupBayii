using Microsoft.EntityFrameworkCore;
using TupBayiProje.Moduller.Licensing.Domain;

namespace TupBayiProje.Moduller.Licensing.Altyapi;

public sealed record CihazIslemSonucu(bool Basarili, string? Kod, Guid? CihazId)
{
    public static CihazIslemSonucu Tamam(Guid? cihazId = null) => new(true, null, cihazId);

    public static CihazIslemSonucu Ret(string kod) => new(false, kod, null);
}

// SM-DEV-001 / TBP-173: cihaz aktivasyon, limit, askı ve revoke komutlari. Her
// komut tek Master DB transaction'indadir. Ayni lisansa ait tum komutlar
// lisans satirini SELECT ... FOR UPDATE ile siralar; boylece limit sayimi
// kilit altinda yapilir ve eszamanli aktivasyonlar limiti asamaz (process-local
// lock yok). tenantId cagiran tarafindan DogrulanmisTenantBaglami'ndan verilir;
// baska tenant'in kaydi bulunamaz.
public sealed class CihazYasamDongusuServisi(LicensingMasterVeritabaniBaglami baglam, TimeProvider zaman)
{
    public const string HataKoduLimitAsimi = "CIHAZ_LIMIT_ASIMI";
    public const string HataKoduLisansAktifDegil = "DEV_LISANS_AKTIF_DEGIL";
    public const string HataKoduLisansGeriAlindi = "DEV_LISANS_GERI_ALINDI";
    public const string HataKoduBulunamadi = "DEV_BULUNAMADI";
    public const string HataKoduGecisGecersiz = Cihaz.HataKoduGecisGecersiz;

    public async Task<CihazIslemSonucu> KaydetAsync(
        Guid tenantId, Guid lisansId, string ad, CancellationToken iptal = default)
    {
        await using var islem = await baglam.Database.BeginTransactionAsync(iptal).ConfigureAwait(false);
        await LisansKilitleAsync(tenantId, lisansId, iptal).ConfigureAwait(false);
        await TazeleAsync(lisansId, iptal).ConfigureAwait(false);
        var lisans = await baglam.Set<Lisans>()
            .SingleOrDefaultAsync(l => l.Id == lisansId && l.TenantId == tenantId, iptal).ConfigureAwait(false);
        if (lisans is null)
        {
            return CihazIslemSonucu.Ret(HataKoduBulunamadi);
        }

        if (lisans.Durum == LisansDurumu.GeriAlindi)
        {
            return CihazIslemSonucu.Ret(HataKoduLisansGeriAlindi);
        }

        var cihaz = Cihaz.Kaydet(lisans, ad, zaman.GetUtcNow());
        baglam.Add(cihaz);
        await baglam.SaveChangesAsync(iptal).ConfigureAwait(false);
        await islem.CommitAsync(iptal).ConfigureAwait(false);
        return CihazIslemSonucu.Tamam(cihaz.Id);
    }

    // DEV-T01 / DEV-T03: lisans Aktif ve aktifCihazSayisi < cihazLimiti.
    public Task<CihazIslemSonucu> AktiflestirAsync(Guid tenantId, Guid cihazId, CancellationToken iptal = default) =>
        CihazKomutuAsync(tenantId, cihazId, async (cihaz, lisans, simdi) =>
        {
            // State standardi: gecis gecerliligi guard'lardan once dogrulanir.
            if (cihaz.Durum is not (CihazDurumu.Kayitli or CihazDurumu.Askida))
            {
                return CihazIslemSonucu.Ret(HataKoduGecisGecersiz);
            }

            if (lisans.Durum != LisansDurumu.Aktif)
            {
                return CihazIslemSonucu.Ret(HataKoduLisansAktifDegil);
            }

            var limit = await baglam.Set<Abonelik>()
                .Where(a => a.Id == lisans.AbonelikId && a.TenantId == lisans.TenantId).Select(a => a.CihazLimiti)
                .SingleAsync(iptal).ConfigureAwait(false);
            var aktifSayisi = await baglam.Set<Cihaz>()
                .CountAsync(c => c.TenantId == lisans.TenantId && c.LisansId == lisans.Id && c.Durum == CihazDurumu.Aktif, iptal)
                .ConfigureAwait(false);
            if (aktifSayisi >= limit)
            {
                return CihazIslemSonucu.Ret(HataKoduLimitAsimi);
            }

            cihaz.Aktiflestir(simdi);
            return CihazIslemSonucu.Tamam(cihaz.Id);
        }, iptal);

    // DEV-T02: operator askisi.
    public Task<CihazIslemSonucu> AskiyaAlAsync(Guid tenantId, Guid cihazId, CancellationToken iptal = default) =>
        CihazKomutuAsync(tenantId, cihazId, (cihaz, _, simdi) =>
        {
            cihaz.AskiyaAl(simdi);
            return Task.FromResult(CihazIslemSonucu.Tamam(cihaz.Id));
        }, iptal);

    // DEV-T04: operator revoke — terminal.
    public Task<CihazIslemSonucu> GeriAlAsync(Guid tenantId, Guid cihazId, CancellationToken iptal = default) =>
        CihazKomutuAsync(tenantId, cihazId, (cihaz, _, simdi) =>
        {
            cihaz.GeriAl(simdi);
            return Task.FromResult(CihazIslemSonucu.Tamam(cihaz.Id));
        }, iptal);

    // DEV-T02: lisans askisi ayni transaction'da Aktif cihazlari toplu askiya alir.
    public Task<CihazIslemSonucu> LisansiAskiyaAlAsync(Guid tenantId, Guid lisansId, CancellationToken iptal = default) =>
        LisansKomutuAsync(tenantId, lisansId, (lisans, cihazlar, simdi) =>
        {
            lisans.AskiyaAl(simdi);
            foreach (var cihaz in cihazlar.Where(c => c.Durum == CihazDurumu.Aktif))
            {
                cihaz.AskiyaAl(simdi);
            }
        }, iptal);

    // DEV-T04: lisans revoke'u ayni transaction'da tum canli cihazlari geri alir.
    public Task<CihazIslemSonucu> LisansiGeriAlAsync(Guid tenantId, Guid lisansId, CancellationToken iptal = default) =>
        LisansKomutuAsync(tenantId, lisansId, (lisans, cihazlar, simdi) =>
        {
            lisans.GeriAl(simdi);
            foreach (var cihaz in cihazlar.Where(c => c.Durum != CihazDurumu.GeriAlindi))
            {
                cihaz.GeriAl(simdi);
            }
        }, iptal);

    private async Task<CihazIslemSonucu> CihazKomutuAsync(
        Guid tenantId,
        Guid cihazId,
        Func<Cihaz, Lisans, DateTimeOffset, Task<CihazIslemSonucu>> komut,
        CancellationToken iptal)
    {
        var lisansId = await baglam.Set<Cihaz>().AsNoTracking()
            .Where(c => c.Id == cihazId && c.TenantId == tenantId)
            .Select(c => (Guid?)c.LisansId).SingleOrDefaultAsync(iptal).ConfigureAwait(false);
        if (lisansId is null)
        {
            return CihazIslemSonucu.Ret(HataKoduBulunamadi);
        }

        await using var islem = await baglam.Database.BeginTransactionAsync(iptal).ConfigureAwait(false);
        await LisansKilitleAsync(tenantId, lisansId.Value, iptal).ConfigureAwait(false);
        await TazeleAsync(lisansId.Value, iptal).ConfigureAwait(false);
        var cihaz = await baglam.Set<Cihaz>().SingleAsync(c => c.Id == cihazId && c.TenantId == tenantId, iptal).ConfigureAwait(false);
        var lisans = await baglam.Set<Lisans>().SingleAsync(l => l.Id == cihaz.LisansId && l.TenantId == tenantId, iptal).ConfigureAwait(false);

        CihazIslemSonucu sonuc;
        try
        {
            sonuc = await komut(cihaz, lisans, zaman.GetUtcNow()).ConfigureAwait(false);
        }
        catch (InvalidOperationException hata) when (hata.Message.StartsWith(Cihaz.HataKoduGecisGecersiz, StringComparison.Ordinal))
        {
            return CihazIslemSonucu.Ret(HataKoduGecisGecersiz);
        }

        if (!sonuc.Basarili)
        {
            return sonuc;
        }

        await baglam.SaveChangesAsync(iptal).ConfigureAwait(false);
        await islem.CommitAsync(iptal).ConfigureAwait(false);
        return sonuc;
    }

    private async Task<CihazIslemSonucu> LisansKomutuAsync(
        Guid tenantId,
        Guid lisansId,
        Action<Lisans, List<Cihaz>, DateTimeOffset> komut,
        CancellationToken iptal)
    {
        await using var islem = await baglam.Database.BeginTransactionAsync(iptal).ConfigureAwait(false);
        await LisansKilitleAsync(tenantId, lisansId, iptal).ConfigureAwait(false);
        await TazeleAsync(lisansId, iptal).ConfigureAwait(false);
        var lisans = await baglam.Set<Lisans>()
            .SingleOrDefaultAsync(l => l.Id == lisansId && l.TenantId == tenantId, iptal).ConfigureAwait(false);
        if (lisans is null)
        {
            return CihazIslemSonucu.Ret(HataKoduBulunamadi);
        }

        var cihazlar = await baglam.Set<Cihaz>().Where(c => c.TenantId == tenantId && c.LisansId == lisansId).ToListAsync(iptal).ConfigureAwait(false);
        try
        {
            komut(lisans, cihazlar, zaman.GetUtcNow());
        }
        catch (InvalidOperationException hata) when (hata.Message.StartsWith(Lisans.HataKoduGecisGecersiz, StringComparison.Ordinal))
        {
            return CihazIslemSonucu.Ret(Lisans.HataKoduGecisGecersiz);
        }

        await baglam.SaveChangesAsync(iptal).ConfigureAwait(false);
        await islem.CommitAsync(iptal).ConfigureAwait(false);
        return CihazIslemSonucu.Tamam();
    }

    private Task<int> LisansKilitleAsync(Guid tenantId, Guid lisansId, CancellationToken iptal) =>
        baglam.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT 1 FROM master.lisans WHERE id = {lisansId} AND tenant_id = {tenantId} FOR UPDATE", iptal);

    // Kilit alindiktan sonra taze state okunur. Cagiranin ayni context'te hazirladigi
    // baska aggregate degisiklikleri (or. abonelik gecisi) korunur ve ayni SaveChanges
    // ile commit edilir; ilgili Lisans/Cihaz kayitlarinda bekleyen degisiklik fail-closed reddedilir.
    private async Task TazeleAsync(Guid lisansId, CancellationToken iptal)
    {
        var izlenen = baglam.ChangeTracker.Entries()
            .Where(e => e.Entity is Lisans or Cihaz)
            .ToList();
        if (izlenen.Any(e => e.State != EntityState.Unchanged))
        {
            throw new InvalidOperationException(
                "DEV_BEKLEYEN_DEGISIKLIK: lisans/cihaz kayitlarinda kaydedilmemis degisiklik varken komut calistirilamaz.");
        }

        var ilgili = izlenen
            .Where(e => (e.Entity is Lisans l && l.Id == lisansId) || (e.Entity is Cihaz c && c.LisansId == lisansId))
            .ToList();
        foreach (var entry in ilgili)
        {
            await entry.ReloadAsync(iptal).ConfigureAwait(false);
        }
    }
}
