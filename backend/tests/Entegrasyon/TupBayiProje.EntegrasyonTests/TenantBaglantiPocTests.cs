using System.Diagnostics;
using System.Diagnostics.Metrics;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using TupBayiProje.Moduller.Tenancy.Domain;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;
using TupBayiProje.Moduller.Tenancy.Uygulama;
using Xunit;
using Xunit.Abstractions;

namespace TupBayiProje.EntegrasyonTests;

// TBP-71 / ADR-015: 100+ tenant connection PoC. Uretim varsayilanlari
// (Capacity=100, MaxPoolSize=10) ile 120 gercek tenant veritabanina karsi
// baglanti butcesi, bellek maliyeti ve tenant izolasyonu olculur; sonuclar
// docs/mimari/Tenant-Veritabani-Onbellek-Parametreleri.md'ye kaydedilir.
[Collection(PostgreSqlKoleksiyonu.Ad)]
public sealed class TenantBaglantiPocTests(PostgreSqlKonteyneri postgreSql, ITestOutputHelper cikti)
{
    [Fact]
    public async Task YuzUstuTenant_ButceBellekVeIzolasyonKorunur()
    {
        const int tenantSayisi = 120, kapasite = 100, maxHavuz = 10;
        using var sayaclar = new SayacDinleyicisi();
        var kurulum = await KurulumAsync(tenantSayisi, kapasite);
        await using var onbellek = kurulum.Onbellek;
        var cozucu = new TenantBaglantiCozucusu(kurulum.Metadata, kurulum.ParolaOkuyucu, onbellek, maxHavuz);

        var oncekiBellek = GC.GetTotalMemory(forceFullCollection: true);
        var kronometre = Stopwatch.StartNew();

        for (var i = 0; i < kurulum.Baglamlar.Count; i++)
        {
            await using var kiralama = await cozucu.CozAsync(kurulum.Baglamlar[i]);
            await using var baglanti = await kiralama.OpenConnectionAsync();
            var sonuc = await SkalerAsync(baglanti, "SELECT current_database(), current_user");
            Assert.Equal($"{kurulum.TenantVeritabaniAdlari[i]}|{kurulum.KullaniciAdi}", sonuc);
        }

        kronometre.Stop();
        var sonrakiBellek = GC.GetTotalMemory(forceFullCollection: true);

        Assert.Equal(kapasite, onbellek.AktifDataSourceSayisi);
        Assert.Equal(tenantSayisi, sayaclar.Olusturma);
        Assert.Equal(0, sayaclar.BaglantiHatasi);
        await DurumBekleAsync(() => sayaclar.Tahliye >= tenantSayisi - kapasite, TimeSpan.FromSeconds(30));

        await DurumBekleAsync(
            async () => await SunucuBaglantiSayisiAsync(kurulum) <= kapasite, TimeSpan.FromSeconds(30));
        var sunucuSayisi = await SunucuBaglantiSayisiAsync(kurulum);

        var bellekFarki = sonrakiBellek - oncekiBellek;
        cikti.WriteLine(
            $"poc-olcum: tenant={tenantSayisi} kapasite={kapasite} havuz={maxHavuz} " +
            $"sunucu-baglanti={sunucuSayisi} butce={kapasite * maxHavuz} " +
            $"bellek-farki={bellekFarki} sure-ms={kronometre.ElapsedMilliseconds} " +
            $"hit={sayaclar.Isabet} miss={sayaclar.Isabetsizlik} " +
            $"tahliye={sayaclar.Tahliye} olusturma={sayaclar.Olusturma}");

        Assert.Equal(tenantSayisi, sayaclar.Isabetsizlik);
        Assert.Equal(0, sayaclar.Isabet);
        Assert.InRange(sunucuSayisi, 0, kapasite * maxHavuz);
        Assert.InRange(bellekFarki, 0, 512L * 1024 * 1024);
    }

    private sealed record Kurulum(
        string MasterDizesi,
        string KullaniciAdi,
        string[] TenantVeritabaniAdlari,
        IReadOnlyList<DogrulanmisTenantBaglami> Baglamlar,
        TenantVeritabaniMetadataSaglayicisi Metadata,
        ITenantVeritabaniParolaOkuyucu ParolaOkuyucu,
        TenantVeritabaniDataSourceOnbellegi Onbellek);

    private async Task<Kurulum> KurulumAsync(int tenantSayisi, int kapasite)
    {
        var masterDizesi = await postgreSql.BosVeritabaniOlusturAsync();
        await using (var baglam = PostgreSqlKonteyneri.BaglamOlustur(masterDizesi))
        {
            await baglam.Database.MigrateAsync();
        }

        await PostgreSqlKonteyneri.TenancyOkumaYetkisiniUygulaAsync(masterDizesi);

        var ornek = new NpgsqlConnectionStringBuilder(await postgreSql.BosVeritabaniOlusturAsync());
        var hedef = $"{ornek.Host}:{ornek.Port}";
        var baglamlar = new List<DogrulanmisTenantBaglami>();
        var veritabaniAdlari = new List<string>();
        for (var i = 0; i < tenantSayisi; i++)
        {
            var tenantDizesi = new NpgsqlConnectionStringBuilder(await postgreSql.BosVeritabaniOlusturAsync());
            var tenant = Tenant.Olustur();
            baglamlar.Add(SentetikTenantBaglamiCozucu.Coz(tenant));
            veritabaniAdlari.Add(tenantDizesi.Database!);
            await KomutCalistirAsync(
                masterDizesi,
                $"""
                INSERT INTO master.tenant (id) VALUES ('{tenant.Id}');
                INSERT INTO master.tenant_veritabani
                    (id, tenant_id, sunucu, port, veritabani_adi, kullanici_adi, secret_referansi)
                VALUES ('{Guid.CreateVersion7()}', '{tenant.Id}', '{tenantDizesi.Host}',
                    {tenantDizesi.Port}, '{tenantDizesi.Database}',
                    '{tenantDizesi.Username}', 'tenants/{tenant.Id}/db');
                """);
        }

        return new Kurulum(
            masterDizesi,
            ornek.Username!,
            [.. veritabaniAdlari],
            baglamlar,
            new TenantVeritabaniMetadataSaglayicisi(
                postgreSql.TenancyRuntimeBaglantiDizesi(masterDizesi), [hedef]),
            new SabitParolaOkuyucu(ornek.Password!),
            new TenantVeritabaniDataSourceOnbellegi(new TenantVeritabaniDataSourceOnbellegiSecenekleri(
                kapasite, TimeSpan.FromHours(1), TimeSpan.FromMinutes(10),
                TimeSpan.FromMinutes(1), TimeSpan.FromSeconds(5))));
    }

    private sealed class SayacDinleyicisi : IDisposable
    {
        private readonly MeterListener _dinleyici = new();

        internal SayacDinleyicisi()
        {
            _dinleyici.InstrumentPublished = (arac, dinleyici) =>
            {
                if (arac.Meter.Name == TenantVeritabaniDataSourceOnbellegi.MeterAdi)
                    dinleyici.EnableMeasurementEvents(arac);
            };
            _dinleyici.SetMeasurementEventCallback<long>((arac, olcum, _, _) =>
            {
                switch (arac.Name)
                {
                    case "tbp.tenancy.datasource.cache.hit": Interlocked.Add(ref _isabet, olcum); break;
                    case "tbp.tenancy.datasource.cache.miss": Interlocked.Add(ref _isabetsizlik, olcum); break;
                    case "tbp.tenancy.datasource.eviction": Interlocked.Add(ref _tahliye, olcum); break;
                    case "tbp.tenancy.datasource.create": Interlocked.Add(ref _olusturma, olcum); break;
                    case "tbp.tenancy.datasource.connection.runtime.error":
                    case "tbp.tenancy.datasource.connection.validation.error":
                        Interlocked.Add(ref _baglantiHatasi, olcum);
                        break;
                }
            });
            _dinleyici.Start();
        }

        private long _isabet, _isabetsizlik, _tahliye, _olusturma, _baglantiHatasi;
        internal long Isabet => Interlocked.Read(ref _isabet);
        internal long Isabetsizlik => Interlocked.Read(ref _isabetsizlik);
        internal long Tahliye => Interlocked.Read(ref _tahliye);
        internal long Olusturma => Interlocked.Read(ref _olusturma);
        internal long BaglantiHatasi => Interlocked.Read(ref _baglantiHatasi);
        public void Dispose() => _dinleyici.Dispose();
    }

    private sealed class SabitParolaOkuyucu(string parola) : ITenantVeritabaniParolaOkuyucu
    {
        public Task<TenantVeritabaniParolasi> OkuAsync(
            DogrulanmisTenantBaglami tenantBaglami, CancellationToken cancellationToken = default) =>
            Task.FromResult(new TenantVeritabaniParolasi(parola));
    }

    private static async Task<int> SunucuBaglantiSayisiAsync(Kurulum kurulum)
    {
        await using var baglanti = new NpgsqlConnection(kurulum.MasterDizesi);
        await baglanti.OpenAsync();
        await using var komut = new NpgsqlCommand(
            "SELECT count(*) FROM pg_stat_activity WHERE usename = @kullanici AND datname = ANY(@adlar)", baglanti);
        komut.Parameters.AddWithValue("kullanici", kurulum.KullaniciAdi);
        komut.Parameters.AddWithValue("adlar", kurulum.TenantVeritabaniAdlari);
        return Convert.ToInt32(await komut.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task DurumBekleAsync(Func<Task<bool>> kosul, TimeSpan zamanAsimi)
    {
        var bitis = DateTimeOffset.UtcNow + zamanAsimi;
        while (!await kosul() && DateTimeOffset.UtcNow < bitis)
        {
            await Task.Delay(50);
        }
    }

    private static async Task DurumBekleAsync(Func<bool> kosul, TimeSpan zamanAsimi)
    {
        var bitis = DateTimeOffset.UtcNow + zamanAsimi;
        while (!kosul() && DateTimeOffset.UtcNow < bitis)
        {
            await Task.Delay(50);
        }
    }

    private static async Task<string?> SkalerAsync(NpgsqlConnection baglanti, string sql)
    {
        await using var komut = new NpgsqlCommand(sql, baglanti);
        await using var okuyucu = await komut.ExecuteReaderAsync();
        if (!await okuyucu.ReadAsync())
        {
            return null;
        }

        return $"{okuyucu.GetString(0)}|{okuyucu.GetString(1)}";
    }

    private static async Task KomutCalistirAsync(string baglantiDizesi, string sql)
    {
        await using var baglanti = new NpgsqlConnection(baglantiDizesi);
        await baglanti.OpenAsync();
        await using var komut = new NpgsqlCommand(sql, baglanti);
        await komut.ExecuteNonQueryAsync();
    }
}
