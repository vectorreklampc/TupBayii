using Microsoft.EntityFrameworkCore;
using TupBayiProje.Moduller.Licensing.Domain;

namespace TupBayiProje.Moduller.Licensing.Altyapi;

public sealed record AbonelikZamanGecisi(Guid AbonelikId, string GecisKodu);

// SM-SUB-001 / TBP-176: zaman-tabanli abonelik gecislerini (SUB-T02 trial
// expiry, SUB-T03 donem bitimi -> grace, SUB-T05 grace -> aski) uygulayan
// orkestrasyon. Gercek zamanlayici/hosting ayri is; bu servis tek taramayi
// calistirir. Her abonelik kendi Master DB transaction'inda islenir:
// abonelik satiri FOR UPDATE kilitlenir, kosul kilit altinda yeniden
// dogrulanir, gecis + LIC-T02/LIC-T04 cascade'i ayni tx'te commit edilir
// (standart §4 adim 8-9: abonelik ile lisans state'i ayri commit edilemez).
// tenantId cagiran tarafindan DogrulanmisTenantBaglami'ndan verilir.
public sealed class AbonelikYasamDongusuServisi(LicensingMasterVeritabaniBaglami baglam, TimeProvider zaman)
{
    public async Task<IReadOnlyList<AbonelikZamanGecisi>> ZamanlanmisGecisleriUygulaAsync(
        Guid tenantId, CancellationToken iptal = default)
    {
        var simdi = zaman.GetUtcNow();
        // Aday listesi kilitsiz on-secimdir; kesin karar kilit altinda verilir.
        var adaylar = await baglam.Set<Abonelik>().AsNoTracking()
            .Where(a => a.TenantId == tenantId && (
                a.Durum == AbonelikDurumu.Trial && a.TrialBitisZamani < simdi
                || a.Durum == AbonelikDurumu.Aktif && a.DonemBitisZamani != null && a.DonemBitisZamani < simdi
                || a.Durum == AbonelikDurumu.Grace && a.GraceBitisZamani != null && a.GraceBitisZamani < simdi))
            .Select(a => a.Id)
            .ToListAsync(iptal)
            .ConfigureAwait(false);

        var gecisler = new List<AbonelikZamanGecisi>();
        foreach (var abonelikId in adaylar)
        {
            var gecis = await TekAbonelikGecisiAsync(tenantId, abonelikId, simdi, iptal).ConfigureAwait(false);
            if (gecis is not null)
            {
                gecisler.Add(gecis);
            }
        }

        return gecisler;
    }

    private async Task<AbonelikZamanGecisi?> TekAbonelikGecisiAsync(
        Guid tenantId, Guid abonelikId, DateTimeOffset simdi, CancellationToken iptal)
    {
        await using var islem = await baglam.Database.BeginTransactionAsync(iptal).ConfigureAwait(false);
        await baglam.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT 1 FROM master.abonelik WHERE id = {abonelikId} AND tenant_id = {tenantId} FOR UPDATE", iptal)
            .ConfigureAwait(false);

        var abonelik = await baglam.Set<Abonelik>()
            .SingleOrDefaultAsync(a => a.Id == abonelikId && a.TenantId == tenantId, iptal)
            .ConfigureAwait(false);
        if (abonelik is null)
        {
            return null;
        }

        // Paylasilan baglamda ilgili aggregate'lerde bekleyen degisiklik varsa
        // Reload onlari sessizce atardi — fail-closed reddedilir (cihaz servisi emsali).
        var izlenenler = baglam.ChangeTracker.Entries()
            .Where(e => e.Entity is Abonelik or Lisans or Cihaz)
            .ToList();
        if (izlenenler.Any(e => e.State != EntityState.Unchanged))
        {
            throw new InvalidOperationException(
                "SUB_BEKLEYEN_DEGISIKLIK: abonelik/lisans/cihaz kayitlarinda kaydedilmemis degisiklik varken zamanlanmis gecis calistirilamaz.");
        }

        // Kilit sonrasi taze okuma: entity bu baglamda onceden izlenmisse EF
        // onbellekli nesneyi dondurur; kilidin bekledigi surede commit'lenen
        // degerler ancak Reload ile gorulur.
        await baglam.Entry(abonelik).ReloadAsync(iptal).ConfigureAwait(false);

        // Kosul kilit altinda yeniden dogrulanir — eszamanli odeme/operator
        // gecisi aboneligi aday listesinden cikarmis olabilir.
        string? gecisKodu;
        if (abonelik.Durum == AbonelikDurumu.Trial && abonelik.TrialBitisZamani < simdi)
        {
            // SUB-T02 + LIC-T04: abonelik SuresiDoldu, lisanslar GeriAlindi,
            // canli cihazlar GeriAlindi — hepsi ayni commit'te.
            abonelik.SuresiDoldur(simdi);
            await CascadeAsync(tenantId, abonelikId,
                lisans => lisans.Durum != LisansDurumu.GeriAlindi, lisans => lisans.GeriAl(simdi),
                cihaz => cihaz.Durum != CihazDurumu.GeriAlindi, cihaz => cihaz.GeriAl(simdi), iptal)
                .ConfigureAwait(false);
            gecisKodu = "SUB-T02";
        }
        else if (abonelik.Durum == AbonelikDurumu.Aktif && abonelik.DonemBitisZamani < simdi)
        {
            // SUB-T03: grace penceresi acilir; erisim devam eder, cascade yok.
            abonelik.GraceBaslat(simdi);
            gecisKodu = "SUB-T03";
        }
        else if (abonelik.Durum == AbonelikDurumu.Grace && abonelik.GraceBitisZamani < simdi)
        {
            // SUB-T05 + LIC-T02: abonelik Askida, Aktif lisanslar Askida
            // (grafik Beklemede->Askida tanimlamaz — Beklemede dokunulmaz),
            // Aktif cihazlar Askida — hepsi ayni commit'te.
            abonelik.AskiyaAl(simdi);
            await CascadeAsync(tenantId, abonelikId,
                lisans => lisans.Durum == LisansDurumu.Aktif, lisans => lisans.AskiyaAl(simdi),
                cihaz => cihaz.Durum == CihazDurumu.Aktif, cihaz => cihaz.AskiyaAl(simdi), iptal)
                .ConfigureAwait(false);
            gecisKodu = "SUB-T05";
        }
        else
        {
            return null;
        }

        await baglam.SaveChangesAsync(iptal).ConfigureAwait(false);
        await islem.CommitAsync(iptal).ConfigureAwait(false);
        return new AbonelikZamanGecisi(abonelikId, gecisKodu);
    }

    private async Task CascadeAsync(
        Guid tenantId,
        Guid abonelikId,
        Func<Lisans, bool> lisansFiltresi,
        Action<Lisans> lisansKomutu,
        Func<Cihaz, bool> cihazFiltresi,
        Action<Cihaz> cihazKomutu,
        CancellationToken iptal)
    {
        var lisansIdleri = await baglam.Set<Lisans>().AsNoTracking()
            .Where(l => l.TenantId == tenantId && l.AbonelikId == abonelikId && l.Durum != LisansDurumu.GeriAlindi)
            .Select(l => l.Id)
            .ToListAsync(iptal)
            .ConfigureAwait(false);
        // Lisans satirlari FOR UPDATE kilitlenir — cihaz servisi aktivasyonu ayni
        // kilitte siralar; kilit alinmadan okunan cihaz listesi ile commit
        // arasinda yeni Aktif cihaz sizamaz. Abonelik -> lisans kilit sirasi tek
        // yonlu oldugu icin deadlock uretmez (cihaz servisi abonelik kilitlemez).
        foreach (var lisansId in lisansIdleri)
        {
            await baglam.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT 1 FROM master.lisans WHERE id = {lisansId} AND tenant_id = {tenantId} FOR UPDATE", iptal)
                .ConfigureAwait(false);
        }

        // Kilit sonrasi taze yukleme: kilit beklenirken commit'lenen state
        // (or. eszamanli operator GeriAl) kayip guncelleme uretmez.
        var lisanslar = await baglam.Set<Lisans>()
            .Where(l => l.TenantId == tenantId && lisansIdleri.Contains(l.Id))
            .ToListAsync(iptal)
            .ConfigureAwait(false);
        foreach (var lisans in lisanslar)
        {
            await baglam.Entry(lisans).ReloadAsync(iptal).ConfigureAwait(false);
        }

        // Cihaz cascade'i yalniz durumu gercekten degisen lisanslara uygulanir —
        // or. SUB-T05'te Beklemede kalan lisansin cihazina dokunulmaz; eszamanli
        // operator GeriAl ile terminal'e gelen lisans ikinci kez kapatilmaz.
        var onceki = lisanslar.ToDictionary(l => l.Id, l => l.Durum);
        foreach (var lisans in lisanslar.Where(lisansFiltresi))
        {
            lisansKomutu(lisans);
        }

        var gecisenLisansIdleri = lisanslar
            .Where(l => l.Durum != onceki[l.Id])
            .Select(l => l.Id)
            .ToList();
        var cihazlar = await baglam.Set<Cihaz>()
            .Where(c => c.TenantId == tenantId && gecisenLisansIdleri.Contains(c.LisansId))
            .ToListAsync(iptal)
            .ConfigureAwait(false);
        // Cihaz entity'si de izlenmis olabilir — filtre kilit sonrasi taze
        // duruma gore degerlendirilmeli.
        foreach (var cihaz in cihazlar)
        {
            await baglam.Entry(cihaz).ReloadAsync(iptal).ConfigureAwait(false);
        }

        foreach (var cihaz in cihazlar.Where(cihazFiltresi))
        {
            cihazKomutu(cihaz);
        }
    }
}
