using Microsoft.EntityFrameworkCore;
using Npgsql;
using TupBayiProje.Moduller.Licensing.Altyapi;
using TupBayiProje.Moduller.Licensing.Domain;
using Xunit;

namespace TupBayiProje.EntegrasyonTests;

// TBP-173 / SM-DEV-001 (DEV-T01..T04): aktivasyon limiti, lisans guard'i, toplu
// askı/revoke ve eszamanli aktivasyon yarisi gercek PostgreSQL'de dogrulanir.
[Collection(PostgreSqlKoleksiyonu.Ad)]
public sealed class CihazYasamDongusuServisiTests
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 22, 10, 0, 0, TimeSpan.Zero);

    private readonly PostgreSqlKonteyneri postgreSql;

    public CihazYasamDongusuServisiTests(PostgreSqlKonteyneri postgreSql) =>
        this.postgreSql = postgreSql;

    private sealed class SabitZaman(DateTimeOffset deger) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => deger;
    }

    private static CihazYasamDongusuServisi Servis(LicensingMasterVeritabaniBaglami baglam) =>
        new(baglam, new SabitZaman(Simdi.AddMinutes(1)));

    private async Task<(string Dize, Guid TenantId, Guid LisansId)> KurAsync(int limit, bool aktif = true)
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var tenantId = Guid.CreateVersion7();
        await using var baglam = PostgreSqlKonteyneri.LicensingBaglamiOlustur(dize);
        await baglam.Database.MigrateAsync();
        var abonelik = Abonelik.Baslat(tenantId, 14, 30, 7, limit, Simdi);
        var lisans = Lisans.Olustur(abonelik, Simdi);
        if (aktif)
        {
            lisans.Aktiflestir(Simdi);
        }

        baglam.AddRange(abonelik, lisans);
        await baglam.SaveChangesAsync();
        return (dize, tenantId, lisans.Id);
    }

    private static async Task<Guid> KaydetAsync(string dize, Guid tenantId, Guid lisansId, string ad)
    {
        await using var baglam = PostgreSqlKonteyneri.LicensingBaglamiOlustur(dize);
        var sonuc = await Servis(baglam).KaydetAsync(tenantId, lisansId, ad);
        Assert.True(sonuc.Basarili);
        return sonuc.CihazId!.Value;
    }

    private static async Task<CihazIslemSonucu> AktiflestirAsync(string dize, Guid tenantId, Guid cihazId)
    {
        await using var baglam = PostgreSqlKonteyneri.LicensingBaglamiOlustur(dize);
        return await Servis(baglam).AktiflestirAsync(tenantId, cihazId);
    }

    private static async Task<CihazDurumu> DurumAsync(string dize, Guid cihazId)
    {
        await using var baglam = PostgreSqlKonteyneri.LicensingBaglamiOlustur(dize);
        return await baglam.Set<Cihaz>().AsNoTracking().Where(c => c.Id == cihazId).Select(c => c.Durum).SingleAsync();
    }

    [Fact]
    public async Task Limit_SinirdaGecerAsimdaReddedilir()
    {
        var (dize, tenantId, lisansId) = await KurAsync(limit: 2);
        var a = await KaydetAsync(dize, tenantId, lisansId, "a");
        var b = await KaydetAsync(dize, tenantId, lisansId, "b");
        var c = await KaydetAsync(dize, tenantId, lisansId, "c");

        Assert.True((await AktiflestirAsync(dize, tenantId, a)).Basarili);
        Assert.True((await AktiflestirAsync(dize, tenantId, b)).Basarili);
        var ret = await AktiflestirAsync(dize, tenantId, c);

        Assert.False(ret.Basarili);
        Assert.Equal(CihazYasamDongusuServisi.HataKoduLimitAsimi, ret.Kod);
        Assert.Equal(CihazDurumu.Kayitli, await DurumAsync(dize, c));
    }

    [Fact]
    public async Task LisansAktifDegilse_AktivasyonReddedilir()
    {
        var (dize, tenantId, lisansId) = await KurAsync(limit: 2, aktif: false);
        var cihaz = await KaydetAsync(dize, tenantId, lisansId, "a");

        var ret = await AktiflestirAsync(dize, tenantId, cihaz);

        Assert.Equal(CihazYasamDongusuServisi.HataKoduLisansAktifDegil, ret.Kod);
        Assert.Equal(CihazDurumu.Kayitli, await DurumAsync(dize, cihaz));
    }

    [Fact]
    public async Task AskidaCihaz_LimitDoluykenYenidenAktiflestirilemez_SlotBosalinca_Edilir()
    {
        var (dize, tenantId, lisansId) = await KurAsync(limit: 1);
        var a = await KaydetAsync(dize, tenantId, lisansId, "a");
        var b = await KaydetAsync(dize, tenantId, lisansId, "b");
        Assert.True((await AktiflestirAsync(dize, tenantId, a)).Basarili);
        await using (var baglam = PostgreSqlKonteyneri.LicensingBaglamiOlustur(dize))
        {
            Assert.True((await Servis(baglam).AskiyaAlAsync(tenantId, a)).Basarili);
        }

        Assert.True((await AktiflestirAsync(dize, tenantId, b)).Basarili);
        var ret = await AktiflestirAsync(dize, tenantId, a);
        Assert.Equal(CihazYasamDongusuServisi.HataKoduLimitAsimi, ret.Kod);
        Assert.Equal(CihazDurumu.Askida, await DurumAsync(dize, a));

        await using (var baglam = PostgreSqlKonteyneri.LicensingBaglamiOlustur(dize))
        {
            Assert.True((await Servis(baglam).GeriAlAsync(tenantId, b)).Basarili);
        }

        Assert.True((await AktiflestirAsync(dize, tenantId, a)).Basarili);
    }

    [Fact]
    public async Task GeriAlinanCihaz_YenidenAktiflestirilemez()
    {
        var (dize, tenantId, lisansId) = await KurAsync(limit: 2);
        var cihaz = await KaydetAsync(dize, tenantId, lisansId, "a");
        await using (var baglam = PostgreSqlKonteyneri.LicensingBaglamiOlustur(dize))
        {
            Assert.True((await Servis(baglam).GeriAlAsync(tenantId, cihaz)).Basarili);
        }

        var ret = await AktiflestirAsync(dize, tenantId, cihaz);

        Assert.Equal(CihazYasamDongusuServisi.HataKoduGecisGecersiz, ret.Kod);
        Assert.Equal(CihazDurumu.GeriAlindi, await DurumAsync(dize, cihaz));
    }

    [Fact]
    public async Task BaskaTenant_CihazVeLisansiBulamaz()
    {
        var (dize, tenantId, lisansId) = await KurAsync(limit: 2);
        var cihaz = await KaydetAsync(dize, tenantId, lisansId, "a");
        var yabanci = Guid.CreateVersion7();

        Assert.Equal(CihazYasamDongusuServisi.HataKoduBulunamadi, (await AktiflestirAsync(dize, yabanci, cihaz)).Kod);
        await using var baglam = PostgreSqlKonteyneri.LicensingBaglamiOlustur(dize);
        Assert.Equal(
            CihazYasamDongusuServisi.HataKoduBulunamadi,
            (await Servis(baglam).KaydetAsync(yabanci, lisansId, "x")).Kod);
        Assert.Equal(
            CihazYasamDongusuServisi.HataKoduBulunamadi,
            (await Servis(baglam).LisansiGeriAlAsync(yabanci, lisansId)).Kod);
    }

    [Fact]
    public async Task LisansAskisi_AktifCihazlariTopluAskiyaAlir_KayitliyaDokunmaz()
    {
        var (dize, tenantId, lisansId) = await KurAsync(limit: 3);
        var a = await KaydetAsync(dize, tenantId, lisansId, "a");
        var b = await KaydetAsync(dize, tenantId, lisansId, "b");
        Assert.True((await AktiflestirAsync(dize, tenantId, a)).Basarili);

        await using (var baglam = PostgreSqlKonteyneri.LicensingBaglamiOlustur(dize))
        {
            Assert.True((await Servis(baglam).LisansiAskiyaAlAsync(tenantId, lisansId)).Basarili);
        }

        Assert.Equal(CihazDurumu.Askida, await DurumAsync(dize, a));
        Assert.Equal(CihazDurumu.Kayitli, await DurumAsync(dize, b));
        // Askida lisans: yeniden aktivasyon DEV-T01 guard'ina takilir.
        Assert.Equal(CihazYasamDongusuServisi.HataKoduLisansAktifDegil, (await AktiflestirAsync(dize, tenantId, b)).Kod);
    }

    [Fact]
    public async Task LisansRevoke_TumCanliCihazlariTerminalGeriAlir_YeniKayitDaReddedilir()
    {
        var (dize, tenantId, lisansId) = await KurAsync(limit: 3);
        var a = await KaydetAsync(dize, tenantId, lisansId, "a");
        var b = await KaydetAsync(dize, tenantId, lisansId, "b");
        Assert.True((await AktiflestirAsync(dize, tenantId, a)).Basarili);

        await using (var baglam = PostgreSqlKonteyneri.LicensingBaglamiOlustur(dize))
        {
            Assert.True((await Servis(baglam).LisansiGeriAlAsync(tenantId, lisansId)).Basarili);
            Assert.Equal(
                CihazYasamDongusuServisi.HataKoduLisansGeriAlindi,
                (await Servis(baglam).KaydetAsync(tenantId, lisansId, "c")).Kod);
        }

        Assert.Equal(CihazDurumu.GeriAlindi, await DurumAsync(dize, a));
        Assert.Equal(CihazDurumu.GeriAlindi, await DurumAsync(dize, b));
    }

    // Lisans satirini ayri baglantida kilitler; beklenen sayida komut kilitte
    // bekleyene kadar (pg_stat_activity, ayri baglanti: transaction icinde snapshot'lanir) serbest birakmaz. Boylece komutlarin
    // lisans kilidinde gercekten ust uste bindigi deterministik kanitlanir.
    private static async Task<T[]> KilitAltindaEszamanliAsync<T>(
        string dize, Guid lisansId, List<Func<CancellationToken, Task<T>>> komutlar)
    {
        using var iptal = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var tutucu = new NpgsqlConnection(dize);
        await tutucu.OpenAsync(iptal.Token);
        await using var islem = await tutucu.BeginTransactionAsync(iptal.Token);
        await using (var kilit = new NpgsqlCommand("SELECT 1 FROM master.lisans WHERE id = @id FOR UPDATE", tutucu, islem))
        {
            kilit.Parameters.AddWithValue("id", lisansId);
            await kilit.ExecuteScalarAsync(iptal.Token);
        }

        await using var gozlemci = new NpgsqlConnection(dize);
        await gozlemci.OpenAsync(iptal.Token);
        var gorevler = komutlar.Select(k => Task.Run(() => k(iptal.Token), iptal.Token)).ToArray();
        while (true)
        {
            await using var say = new NpgsqlCommand(
                "SELECT count(*) FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock' AND query LIKE '%FOR UPDATE%'",
                gozlemci);
            if ((long)(await say.ExecuteScalarAsync(iptal.Token))! >= komutlar.Count)
            {
                break;
            }

            // Kilit tutulurken hicbir komut tamamlanamaz; erken biten gorev kilide girmemistir.
            var erken = gorevler.FirstOrDefault(g => g.IsCompleted);
            if (erken is not null)
            {
                throw erken.IsFaulted
                    ? erken.Exception!
                    : new InvalidOperationException("Komut lisans kilidi tutulurken tamamlandi; kilit atlandi.");
            }

            await Task.Delay(50, iptal.Token);
        }

        await islem.CommitAsync(iptal.Token);
        return await Task.WhenAll(gorevler);
    }

    [Fact]
    public async Task EszamanliAktivasyon_HepsiKilitteBeklerLimitiAsamaz()
    {
        const int limit = 3;
        const int cihazSayisi = 8;
        var (dize, tenantId, lisansId) = await KurAsync(limit);
        var cihazlar = new List<Guid>();
        for (var i = 0; i < cihazSayisi; i++)
        {
            cihazlar.Add(await KaydetAsync(dize, tenantId, lisansId, $"c{i}"));
        }

        var sonuclar = await KilitAltindaEszamanliAsync(
            dize,
            lisansId,
            cihazlar.Select<Guid, Func<CancellationToken, Task<CihazIslemSonucu>>>(cihazId => async iptal =>
            {
                await using var baglam = PostgreSqlKonteyneri.LicensingBaglamiOlustur(dize);
                return await Servis(baglam).AktiflestirAsync(tenantId, cihazId, iptal);
            }).ToList());

        Assert.Equal(limit, sonuclar.Count(s => s.Basarili));
        Assert.All(
            sonuclar.Where(s => !s.Basarili),
            s => Assert.Equal(CihazYasamDongusuServisi.HataKoduLimitAsimi, s.Kod));
        await using var dogrulama = PostgreSqlKonteyneri.LicensingBaglamiOlustur(dize);
        Assert.Equal(limit, await dogrulama.Set<Cihaz>().CountAsync(c => c.Durum == CihazDurumu.Aktif));
    }

    [Fact]
    public async Task EszamanliAktivasyonVeLisansRevoke_AktifCihazliGeriAlinmisLisansOlmaz()
    {
        var (dize, tenantId, lisansId) = await KurAsync(limit: 3);
        var cihazlar = new List<Guid>();
        for (var i = 0; i < 3; i++)
        {
            cihazlar.Add(await KaydetAsync(dize, tenantId, lisansId, $"c{i}"));
        }

        var komutlar = cihazlar
            .Select<Guid, Func<CancellationToken, Task<CihazIslemSonucu>>>(cihazId => async iptal =>
            {
                await using var baglam = PostgreSqlKonteyneri.LicensingBaglamiOlustur(dize);
                return await Servis(baglam).AktiflestirAsync(tenantId, cihazId, iptal);
            })
            .Append(async iptal =>
            {
                await using var baglam = PostgreSqlKonteyneri.LicensingBaglamiOlustur(dize);
                return await Servis(baglam).LisansiGeriAlAsync(tenantId, lisansId, iptal);
            })
            .ToList();

        var sonuclar = await KilitAltindaEszamanliAsync(dize, lisansId, komutlar);

        Assert.True(sonuclar[^1].Basarili);
        Assert.All(
            sonuclar.Where(r => !r.Basarili),
            r => Assert.Equal(CihazYasamDongusuServisi.HataKoduGecisGecersiz, r.Kod));
        await using var dogrulama = PostgreSqlKonteyneri.LicensingBaglamiOlustur(dize);
        Assert.Equal(LisansDurumu.GeriAlindi, await dogrulama.Set<Lisans>().Where(l => l.Id == lisansId).Select(l => l.Durum).SingleAsync());
        Assert.Equal(0, await dogrulama.Set<Cihaz>().CountAsync(c => c.Durum != CihazDurumu.GeriAlindi));
    }

    [Fact]
    public async Task AbonelikVeLisansAskisi_AyniContextteTekCommitOlur()
    {
        var (dize, tenantId, lisansId) = await KurAsync(limit: 2);
        var cihaz = await KaydetAsync(dize, tenantId, lisansId, "a");
        Assert.True((await AktiflestirAsync(dize, tenantId, cihaz)).Basarili);

        await using (var baglam = PostgreSqlKonteyneri.LicensingBaglamiOlustur(dize))
        {
            var abonelik = await baglam.Set<Abonelik>().SingleAsync();
            abonelik.AskiyaAl(Simdi.AddMinutes(1));
            Assert.True((await Servis(baglam).LisansiAskiyaAlAsync(tenantId, lisansId)).Basarili);
        }

        Assert.Equal(
            ["Askida:Askida:Askida"],
            await SatirlariAsync(
                dize,
                """
                SELECT a.durum || ':' || l.durum || ':' || c.durum
                FROM master.abonelik a JOIN master.lisans l ON l.abonelik_id = a.id JOIN master.cihaz c ON c.lisans_id = l.id
                """));
    }

    [Fact]
    public async Task KirliLisansKaydiVarken_KomutFailClosedReddedilir()
    {
        var (dize, tenantId, lisansId) = await KurAsync(limit: 2);
        var cihaz = await KaydetAsync(dize, tenantId, lisansId, "a");

        await using var baglam = PostgreSqlKonteyneri.LicensingBaglamiOlustur(dize);
        var lisans = await baglam.Set<Lisans>().SingleAsync();
        lisans.AskiyaAl(Simdi.AddMinutes(1));

        await Assert.ThrowsAsync<InvalidOperationException>(() => Servis(baglam).AktiflestirAsync(tenantId, cihaz));
        Assert.Equal(CihazDurumu.Kayitli, await DurumAsync(dize, cihaz));
    }

    [Fact]
    public async Task BayatContext_BaskaOturumdaRevokeEdilenLisansaCihazKaydedilemez()
    {
        var (dize, tenantId, lisansId) = await KurAsync(limit: 2);
        await using var bayat = PostgreSqlKonteyneri.LicensingBaglamiOlustur(dize);
        _ = await bayat.Set<Lisans>().SingleAsync();

        await using (var baska = PostgreSqlKonteyneri.LicensingBaglamiOlustur(dize))
        {
            Assert.True((await Servis(baska).LisansiGeriAlAsync(tenantId, lisansId)).Basarili);
        }

        var ret = await Servis(bayat).KaydetAsync(tenantId, lisansId, "x");

        Assert.Equal(CihazYasamDongusuServisi.HataKoduLisansGeriAlindi, ret.Kod);
        await using var dogrulama = PostgreSqlKonteyneri.LicensingBaglamiOlustur(dize);
        Assert.Equal(0, await dogrulama.Set<Cihaz>().CountAsync());
    }

    [Fact]
    public async Task BaskaLisansaAitKirliKayit_KomutFailClosedReddedilir()
    {
        var (dize, tenantId, lisansId) = await KurAsync(limit: 2);
        await using var baglam = PostgreSqlKonteyneri.LicensingBaglamiOlustur(dize);
        var abonelik2 = Abonelik.Baslat(tenantId, 14, 30, 7, 1, Simdi);
        var lisans2 = Lisans.Olustur(abonelik2, Simdi);
        lisans2.Aktiflestir(Simdi);
        baglam.AddRange(abonelik2, lisans2);
        await baglam.SaveChangesAsync();
        lisans2.AskiyaAl(Simdi.AddMinutes(1));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Servis(baglam).KaydetAsync(tenantId, lisansId, "x"));

        Assert.StartsWith("DEV_BEKLEYEN_DEGISIKLIK", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GecersizKaynakDurum_LimitDoluOlsaDaGecisGecersizKoduDoner()
    {
        var (dize, tenantId, lisansId) = await KurAsync(limit: 1);
        var a = await KaydetAsync(dize, tenantId, lisansId, "a");
        var b = await KaydetAsync(dize, tenantId, lisansId, "b");
        Assert.True((await AktiflestirAsync(dize, tenantId, a)).Basarili);
        await using (var baglam = PostgreSqlKonteyneri.LicensingBaglamiOlustur(dize))
        {
            Assert.True((await Servis(baglam).GeriAlAsync(tenantId, b)).Basarili);
        }

        Assert.Equal(CihazYasamDongusuServisi.HataKoduGecisGecersiz, (await AktiflestirAsync(dize, tenantId, a)).Kod);
        Assert.Equal(CihazYasamDongusuServisi.HataKoduGecisGecersiz, (await AktiflestirAsync(dize, tenantId, b)).Kod);
        await using var servisBaglami = PostgreSqlKonteyneri.LicensingBaglamiOlustur(dize);
        var servis = Servis(servisBaglami);
        Assert.Equal(CihazYasamDongusuServisi.HataKoduGecisGecersiz, (await servis.GeriAlAsync(tenantId, b)).Kod);
        var c = await KaydetAsync(dize, tenantId, lisansId, "c");
        Assert.Equal(CihazYasamDongusuServisi.HataKoduGecisGecersiz, (await servis.AskiyaAlAsync(tenantId, c)).Kod);
    }

    [Fact]
    public async Task LisansGecisiGecersizse_LicGecisGecersizDonerVeCihazlaraDokunulmaz()
    {
        var (dize, tenantId, lisansId) = await KurAsync(limit: 2);
        var a = await KaydetAsync(dize, tenantId, lisansId, "a");
        Assert.True((await AktiflestirAsync(dize, tenantId, a)).Basarili);
        await using (var baglam = PostgreSqlKonteyneri.LicensingBaglamiOlustur(dize))
        {
            Assert.True((await Servis(baglam).LisansiAskiyaAlAsync(tenantId, lisansId)).Basarili);
        }

        await using var ikinci = PostgreSqlKonteyneri.LicensingBaglamiOlustur(dize);
        var ret = await Servis(ikinci).LisansiAskiyaAlAsync(tenantId, lisansId);

        Assert.Equal(Lisans.HataKoduGecisGecersiz, ret.Kod);
        Assert.Equal(CihazDurumu.Askida, await DurumAsync(dize, a));
    }

    [Fact]
    public async Task ToplulRevoke_ZatenGeriAlinmisCihazinZamaniniKorur()
    {
        var (dize, tenantId, lisansId) = await KurAsync(limit: 3);
        var a = await KaydetAsync(dize, tenantId, lisansId, "a");
        var b = await KaydetAsync(dize, tenantId, lisansId, "b");
        await using (var baglam = PostgreSqlKonteyneri.LicensingBaglamiOlustur(dize))
        {
            Assert.True((await Servis(baglam).GeriAlAsync(tenantId, a)).Basarili);
        }

        async Task<DateTimeOffset?> ZamanAsync()
        {
            await using var okuma = PostgreSqlKonteyneri.LicensingBaglamiOlustur(dize);
            return await okuma.Set<Cihaz>().AsNoTracking().Where(c => c.Id == a).Select(c => c.GeriAlmaZamani).SingleAsync();
        }

        var once = await ZamanAsync();
        await using (var baglam = PostgreSqlKonteyneri.LicensingBaglamiOlustur(dize))
        {
            var servis = new CihazYasamDongusuServisi(baglam, new SabitZaman(Simdi.AddHours(5)));
            Assert.True((await servis.LisansiGeriAlAsync(tenantId, lisansId)).Basarili);
        }

        Assert.Equal(once, await ZamanAsync());
        Assert.Equal(CihazDurumu.GeriAlindi, await DurumAsync(dize, b));
    }

    private static async Task<string[]> SatirlariAsync(string dize, string sorgu)
    {
        var satirlar = new List<string>();
        await using var baglanti = new NpgsqlConnection(dize);
        await baglanti.OpenAsync();
        await using var komut = new NpgsqlCommand(sorgu, baglanti);
        await using var okuyucu = await komut.ExecuteReaderAsync();
        while (await okuyucu.ReadAsync())
        {
            satirlar.Add(okuyucu.GetString(0));
        }

        return [.. satirlar];
    }
}
