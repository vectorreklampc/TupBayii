using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using TupBayiProje.Moduller.Tenancy.Domain;
using Xunit;

namespace TupBayiProje.EntegrasyonTests;

// TBP-68 / ADR-016 dogrulama listesi: kismi batch hatasi, retry exhaustion,
// restart recovery. Toplayici turu sirayla kirasi dolmus claim'leri kurtarir,
// Hatali isleri bounded retry sinirina gore kuyrular ya da terminal yapar,
// ardindan toplu boyutu ve is arasi throttle ile isler.
[Collection(PostgreSqlKoleksiyonu.Ad)]
public sealed class TenantMigrationToplayiciTests(PostgreSqlKonteyneri postgreSql)
{
    private const string Hedef = "20261211000000_Taban";

    [Fact]
    public async Task TurIsle_KuyruktakiIsleriTopluBoyutunaKadarIsler()
    {
        var kurulum = await KurulumAsync();
        var ikinci = await IkinciTenantEkleAsync(kurulum, "20261211010000_Ileri");
        var ucuncu = await IkinciTenantEkleAsync(ikinci, "20261211020000_DahaIleri");
        var toplayici = ToplayiciOlustur(kurulum.Baglam, topluBoyutu: 2);
        var uygulayici = new IsaretUygulayici();

        var sonuc = await toplayici.TurIsleAsync(kurulum.YonetimDizesi, uygulayici);

        Assert.Equal(2, sonuc.Islenen);
        Assert.Equal(2, uygulayici.CagrilanVeritabanlari.Count);
        await kurulum.Baglam.Entry(kurulum.Isi).ReloadAsync();
        Assert.Equal(ProvisioningDurumu.Tamamlandi, kurulum.Isi.Durum);
        var kalan = await kurulum.Baglam.Set<TenantMigrationIsi>()
            .SingleAsync(isi => isi.Durum == ProvisioningDurumu.Kuyrukta);
        Assert.Equal("20261211020000_DahaIleri", kalan.HedefSurumId);
    }

    [Fact]
    public async Task TurIsle_IslerArasindaBeklemeUygular()
    {
        var kurulum = await KurulumAsync();
        await IkinciTenantEkleAsync(kurulum, "20261211010000_Ileri");
        var bekleme = TimeSpan.FromMilliseconds(200);
        var toplayici = ToplayiciOlustur(kurulum.Baglam, topluBoyutu: 10, bekleme: bekleme);

        var sure = new System.Diagnostics.Stopwatch();
        sure.Start();
        var sonuc = await toplayici.TurIsleAsync(kurulum.YonetimDizesi, new IsaretUygulayici());
        sure.Stop();

        // Iki is arasinda tek bekleme olur; alt sinir delay'in erken donmeyecegine dayanir.
        Assert.Equal(2, sonuc.Islenen);
        Assert.True(sure.Elapsed >= TimeSpan.FromMilliseconds(150), $"Bekleme uygulanmadi: {sure.Elapsed}");
    }

    [Fact]
    public async Task TurIsle_HataliIsYenidenKuyrulanirVeIslenir()
    {
        var kurulum = await KurulumAsync();
        var isleyici = new TenantMigrationIsleyici(kurulum.Baglam, TimeProvider.System);
        Assert.Equal(
            ProvisioningDurumu.Hatali,
            await isleyici.SiradakiIsiIsleAsync(kurulum.YonetimDizesi, new HataliUygulayici()));
        var toplayici = ToplayiciOlustur(kurulum.Baglam);

        var sonuc = await toplayici.TurIsleAsync(kurulum.YonetimDizesi, new IsaretUygulayici());

        Assert.Equal(1, sonuc.YenidenKuyrulanan);
        Assert.Equal(1, sonuc.Islenen);
        await kurulum.Baglam.Entry(kurulum.Isi).ReloadAsync();
        Assert.Equal(ProvisioningDurumu.Tamamlandi, kurulum.Isi.Durum);
        Assert.True(await TabloVarMiAsync(kurulum, "isaret"));
    }

    [Fact]
    public async Task TurIsle_DenemeLimitiAsilmisIs_BasarisizYapilirVeIslenmez()
    {
        var kurulum = await KurulumAsync();
        // Deneme sayacini limite doldur: Calisiyor->Hatali uc kez, arada TekrarKuyrugaAl.
        for (var i = 0; i < 3; i++)
        {
            kurulum.Isi.CalistirmayaAl(DateTimeOffset.UtcNow);
            kurulum.Isi.HataIleDusur("MIG_UYGULAMA_HATASI", DateTimeOffset.UtcNow);
            if (i < 2)
            {
                kurulum.Isi.TekrarKuyrugaAl(DateTimeOffset.UtcNow);
            }

            await kurulum.Baglam.SaveChangesAsync();
        }

        var uygulayici = new IsaretUygulayici();
        var toplayici = ToplayiciOlustur(kurulum.Baglam, maxDeneme: 3);

        var sonuc = await toplayici.TurIsleAsync(kurulum.YonetimDizesi, uygulayici);

        Assert.Equal(1, sonuc.BasarisizYapilan);
        Assert.Equal(0, sonuc.Islenen);
        Assert.Empty(uygulayici.CagrilanSurumler);
        await kurulum.Baglam.Entry(kurulum.Isi).ReloadAsync();
        Assert.Equal(ProvisioningDurumu.Basarisiz, kurulum.Isi.Durum);
        Assert.Equal(TenantMigrationToplayici.HataKoduDenemeAsildi, kurulum.Isi.SonHataKodu);
    }

    [Fact]
    public async Task TurIsle_KirasiDolmusCalisiyorIs_KurtarilirVeYenidenIslenir()
    {
        var kurulum = await KurulumAsync();
        // Coken calistiricinin biraktigi is: Calisiyor'da, guncellemesi kira suresinden eski.
        var eski = DateTimeOffset.UtcNow - TimeSpan.FromMinutes(30);
        kurulum.Isi.CalistirmayaAl(eski);
        await kurulum.Baglam.SaveChangesAsync();
        var toplayici = ToplayiciOlustur(kurulum.Baglam, kiraSuresi: TimeSpan.FromMinutes(5));

        var sonuc = await toplayici.TurIsleAsync(kurulum.YonetimDizesi, new IsaretUygulayici());

        Assert.Equal(1, sonuc.KirasiDolmusKurtarilan);
        Assert.Equal(1, sonuc.YenidenKuyrulanan);
        Assert.Equal(1, sonuc.Islenen);
        await kurulum.Baglam.Entry(kurulum.Isi).ReloadAsync();
        Assert.Equal(ProvisioningDurumu.Tamamlandi, kurulum.Isi.Durum);
        // Kurtarma deneme sayacini tuketir: fiziksel idempotentlik ile birlikte toplanabilir sinir.
        Assert.Equal(1, kurulum.Isi.DenemeSayisi);
        Assert.True(await TabloVarMiAsync(kurulum, "isaret"));
    }

    [Fact]
    public async Task TurIsle_TazeCalisiyorIs_KurtarilmazVeIslenmez()
    {
        var kurulum = await KurulumAsync();
        // Canli calistiricinin isi: Calisiyor'da ama kira dolmadi — karistirilmaz.
        kurulum.Isi.CalistirmayaAl(DateTimeOffset.UtcNow);
        await kurulum.Baglam.SaveChangesAsync();
        var toplayici = ToplayiciOlustur(kurulum.Baglam, kiraSuresi: TimeSpan.FromMinutes(5));

        var sonuc = await toplayici.TurIsleAsync(kurulum.YonetimDizesi, new IsaretUygulayici());

        Assert.Equal(0, sonuc.KirasiDolmusKurtarilan);
        Assert.Equal(0, sonuc.Islenen);
        await kurulum.Baglam.Entry(kurulum.Isi).ReloadAsync();
        Assert.Equal(ProvisioningDurumu.Calisiyor, kurulum.Isi.Durum);
    }

    [Fact]
    public async Task TurIsle_KismiBatchHatasi_DigerTenantEtkilenmez()
    {
        var kurulum = await KurulumAsync();
        var ikinci = await IkinciTenantEkleAsync(kurulum, "20261211010000_Ileri");
        var uygulayici = new SeciciHataliUygulayici(kurulum.VeritabaniAdi);
        var toplayici = ToplayiciOlustur(kurulum.Baglam);

        var sonuc = await toplayici.TurIsleAsync(kurulum.YonetimDizesi, uygulayici);

        Assert.Equal(2, sonuc.Islenen);
        await kurulum.Baglam.Entry(kurulum.Isi).ReloadAsync();
        await kurulum.Baglam.Entry(ikinci.Isi).ReloadAsync();
        Assert.Equal(ProvisioningDurumu.Hatali, kurulum.Isi.Durum);
        Assert.Equal(1, kurulum.Isi.DenemeSayisi);
        Assert.Equal(ProvisioningDurumu.Tamamlandi, ikinci.Isi.Durum);
        Assert.Equal(
            ikinci.Tenant.Id,
            (await kurulum.Baglam.Set<TenantMigrationSurumu>().SingleAsync()).TenantId);
    }

    [Fact]
    public async Task TurIsle_IsleyiciIstisnasi_DigerIslerIslenmeyeDevamEder()
    {
        var kurulum = await KurulumAsync();
        var ikinci = await IkinciTenantEkleAsync(kurulum, "20261211010000_Ileri");
        // Ilk SaveChanges'i (birinci isin claim/sonuc kaydini) tek seferlik patlatir;
        // istisna turu kesemez, ikinci is islenmeye devam eder.
        var yakalayici = new TekSeferlikHataVerenYakalayici();
        await using var baglam = PostgreSqlKonteyneri.BaglamOlustur(
            kurulum.Baglam.Database.GetConnectionString()!, yakalayici);
        var toplayici = new TenantMigrationToplayici(
            baglam,
            new TenantMigrationIsleyici(baglam, TimeProvider.System),
            TimeProvider.System,
            new TenantMigrationToplayiciSecenekleri(
                10, TimeSpan.Zero, 3, TimeSpan.FromMinutes(5)));

        var sonuc = await toplayici.TurIsleAsync(kurulum.YonetimDizesi, new IsaretUygulayici());

        Assert.Equal(1, sonuc.BeklenmeyenHata);
        Assert.Equal(1, sonuc.Islenen);
        // Birinci is Calisiyor'da kalir — kira dolunca sonraki turun kurtarma fazi gorur.
        await kurulum.Baglam.Entry(kurulum.Isi).ReloadAsync();
        Assert.Equal(ProvisioningDurumu.Calisiyor, kurulum.Isi.Durum);
        Assert.Equal(
            ProvisioningDurumu.Tamamlandi,
            (await baglam.Set<TenantMigrationIsi>().SingleAsync(isi => isi.TenantId == ikinci.Tenant.Id)).Durum);
    }

    // Ilk SaveChanges cagrisinda tek seferlik hata uretir; sonraki cagrilar normal akar.
    private sealed class TekSeferlikHataVerenYakalayici : SaveChangesInterceptor
    {
        private int _kalan = 1;

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (Interlocked.Exchange(ref _kalan, 0) > 0)
            {
                throw new InvalidOperationException("simule edilmis kayit hatasi");
            }

            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }
    }

    private static TenantMigrationToplayici ToplayiciOlustur(
        MasterVeritabaniBaglami baglam,
        int topluBoyutu = 10,
        TimeSpan? bekleme = null,
        int maxDeneme = 3,
        TimeSpan? kiraSuresi = null) =>
        new(
            baglam,
            new TenantMigrationIsleyici(baglam, TimeProvider.System),
            TimeProvider.System,
            new TenantMigrationToplayiciSecenekleri(
                topluBoyutu,
                bekleme ?? TimeSpan.Zero,
                maxDeneme,
                kiraSuresi ?? TimeSpan.FromMinutes(5)));

    private sealed class IsaretUygulayici : ITenantMigrationUygulayici
    {
        public List<string> CagrilanVeritabanlari { get; } = [];

        public List<string> CagrilanSurumler { get; } = [];

        public async Task UygulaAsync(
            string tenantBaglantiDizesi, string hedefSurumId, CancellationToken cancellationToken = default)
        {
            var dize = new NpgsqlConnectionStringBuilder(tenantBaglantiDizesi);
            CagrilanVeritabanlari.Add(dize.Database!);
            CagrilanSurumler.Add(hedefSurumId);
            await using var baglanti = new NpgsqlConnection(tenantBaglantiDizesi);
            await baglanti.OpenAsync(cancellationToken);
            await using var komut = new NpgsqlCommand(
                "CREATE TABLE IF NOT EXISTS tup.isaret (hedef_surum_id text not null)", baglanti);
            await komut.ExecuteNonQueryAsync(cancellationToken);
            await using var ekle = new NpgsqlCommand(
                "INSERT INTO tup.isaret (hedef_surum_id) SELECT @hedef WHERE NOT EXISTS (SELECT 1 FROM tup.isaret)",
                baglanti);
            ekle.Parameters.AddWithValue("hedef", hedefSurumId);
            await ekle.ExecuteNonQueryAsync(cancellationToken);
        }
    }

    private sealed class HataliUygulayici : ITenantMigrationUygulayici
    {
        public Task UygulaAsync(
            string tenantBaglantiDizesi, string hedefSurumId, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("simule edilmis uygulama hatasi");
    }

    // Yalniz belirli tenant DB'si icin hata ureten uygulayici — kismi batch hatasi kaniti.
    private sealed class SeciciHataliUygulayici(string basarisizVeritabaniAdi) : ITenantMigrationUygulayici
    {
        public async Task UygulaAsync(
            string tenantBaglantiDizesi, string hedefSurumId, CancellationToken cancellationToken = default)
        {
            var dize = new NpgsqlConnectionStringBuilder(tenantBaglantiDizesi);
            if (dize.Database == basarisizVeritabaniAdi)
            {
                throw new InvalidOperationException("simule edilmis kismi batch hatasi");
            }

            await using var baglanti = new NpgsqlConnection(tenantBaglantiDizesi);
            await baglanti.OpenAsync(cancellationToken);
            await using var komut = new NpgsqlCommand(
                "CREATE TABLE IF NOT EXISTS tup.isaret (hedef_surum_id text not null)", baglanti);
            await komut.ExecuteNonQueryAsync(cancellationToken);
            await using var ekle = new NpgsqlCommand(
                "INSERT INTO tup.isaret (hedef_surum_id) SELECT @hedef WHERE NOT EXISTS (SELECT 1 FROM tup.isaret)",
                baglanti);
            ekle.Parameters.AddWithValue("hedef", hedefSurumId);
            await ekle.ExecuteNonQueryAsync(cancellationToken);
        }
    }

    private sealed record Kurulum(
        MasterVeritabaniBaglami Baglam,
        string YonetimDizesi,
        string VeritabaniAdi,
        Tenant Tenant,
        TenantMigrationIsi Isi);

    private async Task<Kurulum> KurulumAsync(bool metadataKur = true, bool dbKur = true, bool isKur = true)
    {
        var masterDizesi = await postgreSql.BosVeritabaniOlusturAsync();
        var baglam = PostgreSqlKonteyneri.BaglamOlustur(masterDizesi);
        await baglam.Database.MigrateAsync();

        var hedef = new NpgsqlConnectionStringBuilder(await postgreSql.BosVeritabaniOlusturAsync());
        var yonetimDizesi = new NpgsqlConnectionStringBuilder(hedef.ConnectionString) { Database = "postgres" }.ConnectionString;
        var veritabaniAdi = $"tbp_mig_{Guid.CreateVersion7():N}";

        if (dbKur)
        {
            await KomutCalistirAsync(yonetimDizesi, $"CREATE DATABASE \"{veritabaniAdi}\"", "postgres");
            await KomutCalistirAsync(
                new NpgsqlConnectionStringBuilder(yonetimDizesi) { Database = veritabaniAdi }.ConnectionString,
                "CREATE SCHEMA IF NOT EXISTS tup");
        }

        var tenant = Tenant.Olustur();
        var isi = isKur ? TenantMigrationIsi.KuyrugaAl(tenant.Id, Hedef, DateTimeOffset.UtcNow) : null;
        baglam.Set<Tenant>().Add(tenant);
        if (isi is not null)
        {
            baglam.Set<TenantMigrationIsi>().Add(isi);
        }

        await baglam.SaveChangesAsync();

        if (metadataKur)
        {
            await KomutCalistirAsync(
                masterDizesi,
                $"""
                INSERT INTO master.tenant_veritabani
                    (id, tenant_id, sunucu, port, veritabani_adi, kullanici_adi, secret_referansi)
                VALUES ('{Guid.CreateVersion7()}', '{tenant.Id}', '{hedef.Host}',
                    {hedef.Port}, '{veritabaniAdi}', '{hedef.Username}', 'tenants/{tenant.Id}/db');
                """);
        }

        return new Kurulum(baglam, yonetimDizesi, veritabaniAdi, tenant, isi!);
    }

    // Ayni master DB'ye yeni tenant + metadata + fiziksel DB + is ekler; kuyruk
    // siralamasi olusturma_zamani ile belirlendiginden is daha gec damgalidir.
    private static async Task<Kurulum> IkinciTenantEkleAsync(Kurulum ana, string hedefSurumId)
    {
        var hedef = new NpgsqlConnectionStringBuilder(ana.YonetimDizesi);
        var veritabaniAdi = $"tbp_mig_{Guid.CreateVersion7():N}";
        await KomutCalistirAsync(ana.YonetimDizesi, $"CREATE DATABASE \"{veritabaniAdi}\"", "postgres");
        await KomutCalistirAsync(
            new NpgsqlConnectionStringBuilder(ana.YonetimDizesi) { Database = veritabaniAdi }.ConnectionString,
            "CREATE SCHEMA IF NOT EXISTS tup");

        var tenant = Tenant.Olustur();
        var isi = TenantMigrationIsi.KuyrugaAl(tenant.Id, hedefSurumId, DateTimeOffset.UtcNow);
        ana.Baglam.Set<Tenant>().Add(tenant);
        ana.Baglam.Set<TenantMigrationIsi>().Add(isi);
        await ana.Baglam.SaveChangesAsync();

        await KomutCalistirAsync(
            new NpgsqlConnectionStringBuilder(ana.Baglam.Database.GetConnectionString()!).ConnectionString,
            $"""
            INSERT INTO master.tenant_veritabani
                (id, tenant_id, sunucu, port, veritabani_adi, kullanici_adi, secret_referansi)
            VALUES ('{Guid.CreateVersion7()}', '{tenant.Id}', '{hedef.Host}',
                {hedef.Port}, '{veritabaniAdi}', '{hedef.Username}', 'tenants/{tenant.Id}/db');
            """);

        return ana with { VeritabaniAdi = veritabaniAdi, Tenant = tenant, Isi = isi };
    }

    private static async Task<bool> TabloVarMiAsync(Kurulum kurulum, string tablo)
    {
        await using var baglanti = new NpgsqlConnection(
            new NpgsqlConnectionStringBuilder(kurulum.YonetimDizesi)
            {
                Database = kurulum.VeritabaniAdi,
            }.ConnectionString);
        await baglanti.OpenAsync();
        await using var komut = new NpgsqlCommand(
            "SELECT EXISTS (SELECT 1 FROM information_schema.tables WHERE table_schema = 'tup' AND table_name = @tablo)",
            baglanti);
        komut.Parameters.AddWithValue("tablo", tablo);
        return (bool)(await komut.ExecuteScalarAsync())!;
    }

    private static async Task KomutCalistirAsync(string baglantiDizesi, string komut, string? veritabani = null)
    {
        var dize = veritabani is null
            ? baglantiDizesi
            : new NpgsqlConnectionStringBuilder(baglantiDizesi) { Database = veritabani }.ConnectionString;
        await using var baglanti = new NpgsqlConnection(dize);
        await baglanti.OpenAsync();
        await using var cmd = new NpgsqlCommand(komut, baglanti);
        await cmd.ExecuteNonQueryAsync();
    }
}
