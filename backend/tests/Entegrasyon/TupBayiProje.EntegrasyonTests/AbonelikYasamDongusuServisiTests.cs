using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;
using TupBayiProje.Moduller.Licensing.Altyapi;
using TupBayiProje.Moduller.Licensing.Domain;
using Xunit;

namespace TupBayiProje.EntegrasyonTests;

// TBP-176 / GS-TBP-176-*: zaman-tabanli abonelik gecisleri (SUB-T02 trial
// expiry, SUB-T03 donem -> grace, SUB-T05 grace -> aski) ve LIC-T02/LIC-T04
// cascade'leri gercek PostgreSQL'de dogrulanir. Duplicate/out-of-order
// webhook (OdemeSaglayiciOlayAlimiTests) ve revoke (CihazYasamDongusuServisiTests)
// senaryolari onceki ticket'larda kanitlidir.
[Collection(PostgreSqlKoleksiyonu.Ad)]
public sealed class AbonelikYasamDongusuServisiTests
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 22, 10, 0, 0, TimeSpan.Zero);

    private readonly PostgreSqlKonteyneri postgreSql;

    public AbonelikYasamDongusuServisiTests(PostgreSqlKonteyneri postgreSql) =>
        this.postgreSql = postgreSql;

    private sealed class SabitZaman(DateTimeOffset deger) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => deger;
    }

    private async Task<(string Dize, Guid TenantId)> KurAsync()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        await using var baglam = PostgreSqlKonteyneri.LicensingBaglamiOlustur(dize);
        await baglam.Database.MigrateAsync();
        return (dize, Guid.CreateVersion7());
    }

    private static async Task<IReadOnlyList<AbonelikZamanGecisi>> CalistirAsync(
        string dize, Guid tenantId, DateTimeOffset simdi)
    {
        await using var baglam = PostgreSqlKonteyneri.LicensingBaglamiOlustur(dize);
        return await new AbonelikYasamDongusuServisi(baglam, new SabitZaman(simdi))
            .ZamanlanmisGecisleriUygulaAsync(tenantId);
    }

    private static async Task<Abonelik> AbonelikYukleAsync(string dize, Guid tenantId)
    {
        await using var baglam = PostgreSqlKonteyneri.LicensingBaglamiOlustur(dize);
        return await baglam.Set<Abonelik>().AsNoTracking().SingleAsync(a => a.TenantId == tenantId);
    }

    private static async Task<Lisans> LisansYukleAsync(string dize, Guid tenantId)
    {
        await using var baglam = PostgreSqlKonteyneri.LicensingBaglamiOlustur(dize);
        return await baglam.Set<Lisans>().AsNoTracking().SingleAsync(l => l.TenantId == tenantId);
    }

    private static async Task<CihazDurumu> CihazDurumuAsync(string dize, Guid cihazId)
    {
        await using var baglam = PostgreSqlKonteyneri.LicensingBaglamiOlustur(dize);
        return await baglam.Set<Cihaz>().AsNoTracking().Where(c => c.Id == cihazId).Select(c => c.Durum).SingleAsync();
    }

    // Trial -> SuresiDoldu; abonelik+lisans+cihaz ayni tx'te kapanir (LIC-T04/DEV-T04).
    [Fact]
    public async Task GS_TBP_176_01_TrialSuresiDoldu_AbonelikLisansCihazAtomikKapanir()
    {
        var (dize, tenantId) = await KurAsync();
        Guid cihazId;
        await using (var baglam = PostgreSqlKonteyneri.LicensingBaglamiOlustur(dize))
        {
            var abonelik = Abonelik.Baslat(tenantId, 14, 30, 7, 2, Simdi);
            var lisans = Lisans.Olustur(abonelik, Simdi);
            lisans.Aktiflestir(Simdi);
            var cihaz = Cihaz.Kaydet(lisans, "c-1", Simdi);
            cihaz.Aktiflestir(Simdi);
            cihazId = cihaz.Id;
            baglam.AddRange(abonelik, lisans, cihaz);
            await baglam.SaveChangesAsync();
        }

        var gecisler = await CalistirAsync(dize, tenantId, Simdi.AddDays(14).AddSeconds(1));

        var g = Assert.Single(gecisler);
        Assert.Equal("SUB-T02", g.GecisKodu);
        Assert.Equal(AbonelikDurumu.SuresiDoldu, (await AbonelikYukleAsync(dize, tenantId)).Durum);
        Assert.Equal(LisansDurumu.GeriAlindi, (await LisansYukleAsync(dize, tenantId)).Durum);
        Assert.Equal(CihazDurumu.GeriAlindi, await CihazDurumuAsync(dize, cihazId));
        // Idempotent: ikinci calistirma yeni gecis uretmez.
        Assert.Empty(await CalistirAsync(dize, tenantId, Simdi.AddDays(15)));
    }

    // Aktif -> Grace: donem bitti, odeme dogrulanmadi (SUB-T03); erisim devam eder.
    [Fact]
    public async Task GS_TBP_176_02_DonemBitimi_GraceAcilirCascadeYok()
    {
        var (dize, tenantId) = await KurAsync();
        Guid cihazId;
        await using (var baglam = PostgreSqlKonteyneri.LicensingBaglamiOlustur(dize))
        {
            var abonelik = Abonelik.Baslat(tenantId, 14, 30, 7, 2, Simdi);
            abonelik.OdemeIleAktiflestir(Guid.CreateVersion7(), Simdi.AddDays(30), Simdi);
            var lisans = Lisans.Olustur(abonelik, Simdi);
            lisans.Aktiflestir(Simdi);
            var cihaz = Cihaz.Kaydet(lisans, "c-1", Simdi);
            cihaz.Aktiflestir(Simdi);
            cihazId = cihaz.Id;
            baglam.AddRange(abonelik, lisans, cihaz);
            await baglam.SaveChangesAsync();
        }

        var gecisler = await CalistirAsync(dize, tenantId, Simdi.AddDays(30).AddSeconds(1));

        var g = Assert.Single(gecisler);
        Assert.Equal("SUB-T03", g.GecisKodu);
        var yuklenen = await AbonelikYukleAsync(dize, tenantId);
        Assert.Equal(AbonelikDurumu.Grace, yuklenen.Durum);
        Assert.Equal(Simdi.AddDays(30).AddSeconds(1).AddDays(7), yuklenen.GraceBitisZamani);
        // Grace'de erisim acik kalir — lisans ve cihaz state'i degismez.
        Assert.Equal(LisansDurumu.Aktif, (await LisansYukleAsync(dize, tenantId)).Durum);
        Assert.Equal(CihazDurumu.Aktif, await CihazDurumuAsync(dize, cihazId));
    }

    // Grace -> Askida: grace bitimi (SUB-T05) + LIC-T02/DEV-T02 cascade.
    [Fact]
    public async Task GS_TBP_176_03_GraceBitimi_AskiyaCascadeAtomik()
    {
        var (dize, tenantId) = await KurAsync();
        Guid cihazId;
        await using (var baglam = PostgreSqlKonteyneri.LicensingBaglamiOlustur(dize))
        {
            var abonelik = Abonelik.Baslat(tenantId, 14, 30, 7, 2, Simdi);
            abonelik.OdemeIleAktiflestir(Guid.CreateVersion7(), Simdi.AddDays(30), Simdi);
            abonelik.GraceBaslat(Simdi.AddDays(30));
            var lisans = Lisans.Olustur(abonelik, Simdi);
            lisans.Aktiflestir(Simdi);
            var cihaz = Cihaz.Kaydet(lisans, "c-1", Simdi);
            cihaz.Aktiflestir(Simdi);
            cihazId = cihaz.Id;
            baglam.AddRange(abonelik, lisans, cihaz);
            await baglam.SaveChangesAsync();
        }

        var gecisler = await CalistirAsync(dize, tenantId, Simdi.AddDays(37).AddSeconds(1));

        var g = Assert.Single(gecisler);
        Assert.Equal("SUB-T05", g.GecisKodu);
        Assert.Equal(AbonelikDurumu.Askida, (await AbonelikYukleAsync(dize, tenantId)).Durum);
        Assert.Equal(LisansDurumu.Askida, (await LisansYukleAsync(dize, tenantId)).Durum);
        Assert.Equal(CihazDurumu.Askida, await CihazDurumuAsync(dize, cihazId));
    }

    // Sinir: now == bitis gecis uretmez (spec 'now > bitis'); ara durumda da no-op.
    [Fact]
    public async Task GS_TBP_176_04_BitisAniVeAraDurum_GecisUretmez()
    {
        var (dize, tenantId) = await KurAsync();
        await using (var baglam = PostgreSqlKonteyneri.LicensingBaglamiOlustur(dize))
        {
            baglam.Add(Abonelik.Baslat(tenantId, 14, 30, 7, 2, Simdi));
            await baglam.SaveChangesAsync();
        }

        Assert.Empty(await CalistirAsync(dize, tenantId, Simdi.AddDays(14))); // sinirda
        Assert.Empty(await CalistirAsync(dize, tenantId, Simdi.AddDays(13))); // once
        Assert.Equal(AbonelikDurumu.Trial, (await AbonelikYukleAsync(dize, tenantId)).Durum);
    }

    // SUB-T05'te Beklemede lisans askiya alinamaz (grafik Beklemede->Askida
    // tanimlamaz) — lisans ve cihazi dokunulmamis kalir. Abonelik basina tek
    // lisans (ux_lisans_abonelik_id).
    [Fact]
    public async Task GS_TBP_176_05_BeklemedeLisans_GraceCascadeDisiKalir()
    {
        var (dize, tenantId) = await KurAsync();
        Guid bekleyenCihazId;
        await using (var baglam = PostgreSqlKonteyneri.LicensingBaglamiOlustur(dize))
        {
            var abonelik = Abonelik.Baslat(tenantId, 14, 30, 7, 2, Simdi);
            abonelik.OdemeIleAktiflestir(Guid.CreateVersion7(), Simdi.AddDays(30), Simdi);
            abonelik.GraceBaslat(Simdi.AddDays(30));
            var bekleyenLisans = Lisans.Olustur(abonelik, Simdi);
            var bekleyenCihaz = Cihaz.Kaydet(bekleyenLisans, "bekleyen-c", Simdi);
            bekleyenCihazId = bekleyenCihaz.Id;
            baglam.AddRange(abonelik, bekleyenLisans, bekleyenCihaz);
            await baglam.SaveChangesAsync();
        }

        var gecisler = await CalistirAsync(dize, tenantId, Simdi.AddDays(37).AddSeconds(1));

        Assert.Single(gecisler);
        Assert.Equal(AbonelikDurumu.Askida, (await AbonelikYukleAsync(dize, tenantId)).Durum);
        Assert.Equal(LisansDurumu.Beklemede, (await LisansYukleAsync(dize, tenantId)).Durum);
        Assert.Equal(CihazDurumu.Kayitli, await CihazDurumuAsync(dize, bekleyenCihazId));
    }

    // Baska tenant'in aboneligi dokunulmaz — tenantId filtreleri her seviyede.
    [Fact]
    public async Task GS_TBP_176_06_BaskaTenant_Dokunulmaz()
    {
        var (dize, tenantId) = await KurAsync();
        var digerTenant = Guid.CreateVersion7();
        await using (var baglam = PostgreSqlKonteyneri.LicensingBaglamiOlustur(dize))
        {
            var abonelik = Abonelik.Baslat(digerTenant, 14, 30, 7, 2, Simdi);
            baglam.Add(abonelik);
            await baglam.SaveChangesAsync();
        }

        Assert.Empty(await CalistirAsync(dize, tenantId, Simdi.AddDays(20)));
        Assert.Equal(AbonelikDurumu.Trial, (await AbonelikYukleAsync(dize, digerTenant)).Durum);
    }

    // Grace'deki abonelik kurulumu: Aktif lisans + Aktif cihaz, grace bitimi Simdi+37.
    private static async Task<Guid> GraceKurulumuAsync(string dize, Guid tenantId)
    {
        await using var baglam = PostgreSqlKonteyneri.LicensingBaglamiOlustur(dize);
        var abonelik = Abonelik.Baslat(tenantId, 14, 30, 7, 2, Simdi);
        abonelik.OdemeIleAktiflestir(Guid.CreateVersion7(), Simdi.AddDays(30), Simdi);
        abonelik.GraceBaslat(Simdi.AddDays(30));
        var lisans = Lisans.Olustur(abonelik, Simdi);
        lisans.Aktiflestir(Simdi);
        var cihaz = Cihaz.Kaydet(lisans, "c-1", Simdi);
        baglam.AddRange(abonelik, lisans, cihaz);
        await baglam.SaveChangesAsync();
        return cihaz.Id;
    }

    private static async Task KilitBekleyenleriSayisiEnAzAsync(
        string dize, int beklenen, Task[] gorevler, CancellationToken iptal)
    {
        await using var gozlemci = new NpgsqlConnection(dize);
        await gozlemci.OpenAsync(iptal);
        while (true)
        {
            await using var say = new NpgsqlCommand(
                "SELECT count(*) FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock' AND query LIKE '%FOR UPDATE%'",
                gozlemci);
            if ((long)(await say.ExecuteScalarAsync(iptal))! >= beklenen)
            {
                return;
            }

            var erken = gorevler.FirstOrDefault(g => g.IsCompleted);
            if (erken is not null)
            {
                throw erken.IsFaulted
                    ? erken.Exception!
                    : new InvalidOperationException("Komut kilit tutulurken tamamlandi; kilit atlandi.");
            }

            await Task.Delay(50, iptal);
        }
    }

    // Worker SUB-T05 cascade'i ile eszamanli cihaz aktivasyonu ayni lisans
    // kilidinde serilestirilir: kazanan kim olursa olsun lisans Askida iken
    // Aktif cihaz kalamaz (cascade arasina yeni Aktif sizamaz).
    [Fact]
    public async Task GS_TBP_176_07_EszamanliAktivasyonVeGraceCascade_LisansKilidindeSerilestirilir()
    {
        var (dize, tenantId) = await KurAsync();
        var cihazId = await GraceKurulumuAsync(dize, tenantId);
        var lisansId = (await LisansYukleAsync(dize, tenantId)).Id;

        using var iptal = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var tutucu = new NpgsqlConnection(dize);
        await tutucu.OpenAsync(iptal.Token);
        await using var islem = await tutucu.BeginTransactionAsync(iptal.Token);
        await using (var kilit = new NpgsqlCommand("SELECT 1 FROM master.lisans WHERE id = @id FOR UPDATE", tutucu, islem))
        {
            kilit.Parameters.AddWithValue("id", lisansId);
            await kilit.ExecuteScalarAsync(iptal.Token);
        }

        var workerGorevi = Task.Run(
            () => CalistirAsync(dize, tenantId, Simdi.AddDays(37).AddSeconds(1)),
            iptal.Token);
        var aktivasyonGorevi = Task.Run(async () =>
        {
            await using var baglam = PostgreSqlKonteyneri.LicensingBaglamiOlustur(dize);
            return await new CihazYasamDongusuServisi(baglam, new SabitZaman(Simdi.AddDays(36)))
                .AktiflestirAsync(tenantId, cihazId, iptal.Token);
        }, iptal.Token);

        // Iki komut da lisans kilidinde bekliyor olmali — serilestirme kaniti.
        await KilitBekleyenleriSayisiEnAzAsync(dize, 2, [workerGorevi, aktivasyonGorevi], iptal.Token);
        await islem.CommitAsync(iptal.Token);
        var aktivasyon = await aktivasyonGorevi;
        var gecisler = await workerGorevi;

        Assert.Single(gecisler);
        Assert.Equal(LisansDurumu.Askida, (await LisansYukleAsync(dize, tenantId)).Durum);
        var cihazDurumu = await CihazDurumuAsync(dize, cihazId);
        Assert.NotEqual(CihazDurumu.Aktif, cihazDurumu);
        // Aktivasyon kazanmissa cascade onu da Askida'ya ceker; kaybetmisse
        // lisans Askida oldugu icin DEV_LISANS_AKTIF_DEGIL ile reddedilir.
        Assert.Equal(aktivasyon.Basarili ? CihazDurumu.Askida : CihazDurumu.Kayitli, cihazDurumu);
        Assert.Equal(aktivasyon.Basarili, aktivasyon.Kod is null);
    }

    // Commit veto + calisan UPDATE sayaci: abonelik UPDATE'i tx icinde gercekten
    // calistiktan sonra commit veto edilir — son state'in degismemesi rollback'in
    // kanitidir (hicbir sey yazilmadigi senaryosu sayac ile dislanir).
    private sealed class CommitVetoVeYazimSayaci : DbCommandInterceptor
    {
        public int CalisanAbonelikYazimi { get; private set; }

        public override ValueTask<DbDataReader> ReaderExecutedAsync(
            DbCommand command, CommandExecutedEventData eventData, DbDataReader result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("UPDATE", StringComparison.OrdinalIgnoreCase)
                && command.CommandText.Contains("abonelik", StringComparison.OrdinalIgnoreCase))
            {
                CalisanAbonelikYazimi++;
            }

            return base.ReaderExecutedAsync(command, eventData, result, cancellationToken);
        }
    }

    private sealed class CommitVeto : DbTransactionInterceptor
    {
        public override ValueTask<InterceptionResult> TransactionCommittingAsync(
            DbTransaction transaction, TransactionEventData eventData, InterceptionResult result,
            CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Enjekte edilen commit vetosu.");
    }

    [Fact]
    public async Task GS_TBP_176_08_CommitVeto_AbonelikYazimiTxIcindeGeriAlinir()
    {
        var (dize, tenantId) = await KurAsync();
        var cihazId = await GraceKurulumuAsync(dize, tenantId);
        await using (var baglam = PostgreSqlKonteyneri.LicensingBaglamiOlustur(dize))
        {
            var k = await baglam.Set<Cihaz>().SingleAsync(c => c.Id == cihazId);
            k.Aktiflestir(Simdi);
            await baglam.SaveChangesAsync();
        }

        var sayac = new CommitVetoVeYazimSayaci();
        await using (var baglam = PostgreSqlKonteyneri.LicensingBaglamiOlustur(dize, sayac, new CommitVeto()))
        {
            var servis = new AbonelikYasamDongusuServisi(baglam, new SabitZaman(Simdi.AddDays(37).AddSeconds(1)));
            await Assert.ThrowsAnyAsync<Exception>(
                () => servis.ZamanlanmisGecisleriUygulaAsync(tenantId));
        }

        // Abonelik UPDATE'i tx icinde calisti ama commit veto edildi — hepsi geri alindi.
        Assert.True(sayac.CalisanAbonelikYazimi >= 1, "Abonelik UPDATE'i tx icinde calismadi; rollback kaniti gecersiz.");
        Assert.Equal(AbonelikDurumu.Grace, (await AbonelikYukleAsync(dize, tenantId)).Durum);
        Assert.Equal(LisansDurumu.Aktif, (await LisansYukleAsync(dize, tenantId)).Durum);
        Assert.Equal(CihazDurumu.Aktif, await CihazDurumuAsync(dize, cihazId));
    }

    // Worker abonelik kilidini beklerken satir degisirse (eszamanli odeme/
    // operator gecisi) kilit sonrasi taze state okunur; eski kosul ile gecis
    // uygulanmaz.
    [Fact]
    public async Task GS_TBP_176_09_KilitBeklerkenGecisYapilmissa_GecisUretmez()
    {
        var (dize, tenantId) = await KurAsync();
        Guid abonelikId;
        await using (var baglam = PostgreSqlKonteyneri.LicensingBaglamiOlustur(dize))
        {
            var abonelik = Abonelik.Baslat(tenantId, 14, 30, 7, 2, Simdi);
            baglam.Add(abonelik);
            await baglam.SaveChangesAsync();
            abonelikId = abonelik.Id;
        }

        using var iptal = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var tutucuBaglam = PostgreSqlKonteyneri.LicensingBaglamiOlustur(dize);
        await using var islem = await tutucuBaglam.Database.BeginTransactionAsync(iptal.Token);
        await tutucuBaglam.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT 1 FROM master.abonelik WHERE id = {abonelikId} AND tenant_id = {tenantId} FOR UPDATE", iptal.Token);

        var workerGorevi = Task.Run(
            () => CalistirAsync(dize, tenantId, Simdi.AddDays(14).AddSeconds(1)),
            iptal.Token);
        await KilitBekleyenleriSayisiEnAzAsync(dize, 1, [workerGorevi], iptal.Token);

        // Trial -> Aktif (odeme geldi, donem gelecekte): worker artik aday degil.
        var tutulan = await tutucuBaglam.Set<Abonelik>().SingleAsync(a => a.Id == abonelikId, iptal.Token);
        tutulan.OdemeIleAktiflestir(Guid.CreateVersion7(), Simdi.AddDays(60), Simdi);
        await tutucuBaglam.SaveChangesAsync(iptal.Token);
        await islem.CommitAsync(iptal.Token);

        Assert.Empty(await workerGorevi);
        Assert.Equal(AbonelikDurumu.Aktif, (await AbonelikYukleAsync(dize, tenantId)).Durum);
    }

    // Paylasilan baglamda izlenen bayat entity regresyonu: cihaz bu baglamda
    // Kayitli olarak izlenirken baska baglam onu Aktif yapar; SUB-T05 cascade'i
    // kilit sonrasi Reload ile taze state'i gorup cihazi Askida'ya ceker.
    // Reload olmasa filtre bayat Kayitli degerini gorur ve Aktif cihaz sizar.
    [Fact]
    public async Task GS_TBP_176_10_IzlenenBayatCihaz_ReloadIleCascadeDisiKalmaz()
    {
        var (dize, tenantId) = await KurAsync();
        var cihazId = await GraceKurulumuAsync(dize, tenantId);

        await using var workerBaglam = PostgreSqlKonteyneri.LicensingBaglamiOlustur(dize);
        // Cihazi worker baglaminda once izle (bayat Kayitli durumuyla kalir).
        _ = await workerBaglam.Set<Cihaz>().SingleAsync(c => c.Id == cihazId);

        await using (var digerBaglam = PostgreSqlKonteyneri.LicensingBaglamiOlustur(dize))
        {
            var diger = await digerBaglam.Set<Cihaz>().SingleAsync(c => c.Id == cihazId);
            diger.Aktiflestir(Simdi.AddDays(36));
            await digerBaglam.SaveChangesAsync();
        }

        var gecisler = await new AbonelikYasamDongusuServisi(
                workerBaglam, new SabitZaman(Simdi.AddDays(37).AddSeconds(1)))
            .ZamanlanmisGecisleriUygulaAsync(tenantId);

        Assert.Single(gecisler);
        Assert.Equal(LisansDurumu.Askida, (await LisansYukleAsync(dize, tenantId)).Durum);
        Assert.Equal(CihazDurumu.Askida, await CihazDurumuAsync(dize, cihazId));
    }

    // Baglamda kaydedilmemis aggregate degisikligi varken worker fail-closed
    // reddedilir — Reload bekleyen degisikligi sessizce atmaz.
    [Fact]
    public async Task GS_TBP_176_11_KirliBaglam_ZamanlanmisGecisReddedilir()
    {
        var (dize, tenantId) = await KurAsync();
        var cihazId = await GraceKurulumuAsync(dize, tenantId);
        await using (var baglam = PostgreSqlKonteyneri.LicensingBaglamiOlustur(dize))
        {
            var k = await baglam.Set<Cihaz>().SingleAsync(c => c.Id == cihazId);
            k.Aktiflestir(Simdi);
            await baglam.SaveChangesAsync();
        }

        await using var workerBaglam = PostgreSqlKonteyneri.LicensingBaglamiOlustur(dize);
        var cihaz = await workerBaglam.Set<Cihaz>().SingleAsync(c => c.Id == cihazId);
        cihaz.AskiyaAl(Simdi.AddDays(36)); // kaydedilmemis degisiklik

        var servis = new AbonelikYasamDongusuServisi(workerBaglam, new SabitZaman(Simdi.AddDays(37).AddSeconds(1)));
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => servis.ZamanlanmisGecisleriUygulaAsync(tenantId));

        // Reddedilen cagri hicbir sey commit'lememeli.
        Assert.Equal(AbonelikDurumu.Grace, (await AbonelikYukleAsync(dize, tenantId)).Durum);
        Assert.Equal(CihazDurumu.Aktif, await CihazDurumuAsync(dize, cihazId));
    }
}
