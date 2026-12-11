using Microsoft.EntityFrameworkCore;
using Npgsql;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using TupBayiProje.Moduller.Tenancy.Domain;
using Xunit;

namespace TupBayiProje.EntegrasyonTests;

// TBP-67 / SOT-PRV-001 / ADR-016: worker en eski Kuyrukta isi claim'ler, tenant DB'sine
// hedef surumu uygular ve registry + is tamamlamayi tek Master transaction'inda yazar.
// Kanit iki tarafta okunur: tenant DB'sindeki fiziksel isaret tablosu ve Master'daki
// registry/is satirlari.
[Collection(PostgreSqlKoleksiyonu.Ad)]
public sealed class TenantMigrationIsleyiciTests(PostgreSqlKonteyneri postgreSql)
{
    private const string Hedef = "20261211000000_Taban";

    [Fact]
    public async Task SiradakiIsiIsle_KuyruktakiIs_TenantDbUygularRegistryOlustururVeTamamlar()
    {
        var kurulum = await KurulumAsync();
        var uygulayici = new IsaretUygulayici();
        var isleyici = new TenantMigrationIsleyici(kurulum.Baglam, TimeProvider.System);

        var durum = await isleyici.SiradakiIsiIsleAsync(kurulum.YonetimDizesi, uygulayici);

        Assert.Equal(ProvisioningDurumu.Tamamlandi, durum);
        Assert.Equal([kurulum.VeritabaniAdi], uygulayici.CagrilanVeritabanlari);
        Assert.Equal([Hedef], uygulayici.CagrilanSurumler);
        Assert.True(await TabloVarMiAsync(kurulum, "isaret"));

        // Registry ve is tamamlama atomik: is Tamamlandi ise registry hedefe ilerledi.
        var surum = await kurulum.Baglam.Set<TenantMigrationSurumu>().SingleAsync();
        Assert.Equal(kurulum.Tenant.Id, surum.TenantId);
        Assert.Equal(Hedef, surum.SurumId);
        await kurulum.Baglam.Entry(kurulum.Isi).ReloadAsync();
        Assert.Equal(ProvisioningDurumu.Tamamlandi, kurulum.Isi.Durum);
        Assert.Equal(0, kurulum.Isi.DenemeSayisi);
    }

    [Fact]
    public async Task SiradakiIsiIsle_BosKuyruk_NullDoner()
    {
        var kurulum = await KurulumAsync(isKur: false);
        var isleyici = new TenantMigrationIsleyici(kurulum.Baglam, TimeProvider.System);

        var durum = await isleyici.SiradakiIsiIsleAsync(kurulum.YonetimDizesi, new IsaretUygulayici());

        Assert.Null(durum);
    }

    [Fact]
    public async Task SiradakiIsiIsle_UygulayiciHataVerirse_IsHataliyaDuserVeRegistryYazilmaz()
    {
        var kurulum = await KurulumAsync();
        var isleyici = new TenantMigrationIsleyici(kurulum.Baglam, TimeProvider.System);

        var durum = await isleyici.SiradakiIsiIsleAsync(kurulum.YonetimDizesi, new HataliUygulayici());

        Assert.Equal(ProvisioningDurumu.Hatali, durum);
        await kurulum.Baglam.Entry(kurulum.Isi).ReloadAsync();
        Assert.Equal(1, kurulum.Isi.DenemeSayisi);
        Assert.Equal(TenantMigrationIsleyici.HataKoduUygulamaHatasi, kurulum.Isi.SonHataKodu);
        Assert.Empty(await kurulum.Baglam.Set<TenantMigrationSurumu>().ToListAsync());
    }

    [Fact]
    public async Task SiradakiIsiIsle_MetadataYoksa_IsHataliyaDuser()
    {
        var kurulum = await KurulumAsync(metadataKur: false, dbKur: false);
        var isleyici = new TenantMigrationIsleyici(kurulum.Baglam, TimeProvider.System);

        var durum = await isleyici.SiradakiIsiIsleAsync(kurulum.YonetimDizesi, new IsaretUygulayici());

        Assert.Equal(ProvisioningDurumu.Hatali, durum);
        await kurulum.Baglam.Entry(kurulum.Isi).ReloadAsync();
        Assert.Equal(TenantMigrationIsleyici.HataKoduMetadataYok, kurulum.Isi.SonHataKodu);
    }

    [Fact]
    public async Task SiradakiIsiIsle_RegistryHedeftenIlerideyse_IsBasarisizOlurSurumKorunur()
    {
        var kurulum = await KurulumAsync();
        kurulum.Baglam.Set<TenantMigrationSurumu>().Add(
            TenantMigrationSurumu.Olustur(kurulum.Tenant.Id, "20261212000000_DahaYeni", DateTimeOffset.UtcNow));
        await kurulum.Baglam.SaveChangesAsync();
        var isleyici = new TenantMigrationIsleyici(kurulum.Baglam, TimeProvider.System);

        var durum = await isleyici.SiradakiIsiIsleAsync(kurulum.YonetimDizesi, new IsaretUygulayici());

        Assert.Equal(ProvisioningDurumu.Basarisiz, durum);
        await kurulum.Baglam.Entry(kurulum.Isi).ReloadAsync();
        Assert.Equal(TenantMigrationSurumu.HataKoduSurumGeri, kurulum.Isi.SonHataKodu);
        var surum = await kurulum.Baglam.Set<TenantMigrationSurumu>().SingleAsync();
        Assert.Equal("20261212000000_DahaYeni", surum.SurumId);
    }

    [Fact]
    public async Task SiradakiIsiIsle_RegistryHedefteZaten_IdempotentTamamlanir()
    {
        var kurulum = await KurulumAsync();
        kurulum.Baglam.Set<TenantMigrationSurumu>().Add(
            TenantMigrationSurumu.Olustur(kurulum.Tenant.Id, Hedef, DateTimeOffset.UtcNow));
        await kurulum.Baglam.SaveChangesAsync();
        var uygulayici = new IsaretUygulayici();
        var isleyici = new TenantMigrationIsleyici(kurulum.Baglam, TimeProvider.System);

        var durum = await isleyici.SiradakiIsiIsleAsync(kurulum.YonetimDizesi, uygulayici);

        Assert.Equal(ProvisioningDurumu.Tamamlandi, durum);
        Assert.Single(uygulayici.CagrilanSurumler);
    }

    [Fact]
    public async Task SiradakiIsiIsle_BirdenCokIs_EnEskiKuyruktakiOnceAlinir()
    {
        var kurulum = await KurulumAsync();
        var ikinci = await IkinciTenantEkleAsync(kurulum, "20261211010000_Ileri");
        var isleyici = new TenantMigrationIsleyici(kurulum.Baglam, TimeProvider.System);
        var uygulayici = new IsaretUygulayici();

        var durum1 = await isleyici.SiradakiIsiIsleAsync(kurulum.YonetimDizesi, uygulayici);
        var durum2 = await isleyici.SiradakiIsiIsleAsync(kurulum.YonetimDizesi, uygulayici);
        var durum3 = await isleyici.SiradakiIsiIsleAsync(kurulum.YonetimDizesi, uygulayici);

        Assert.Equal(ProvisioningDurumu.Tamamlandi, durum1);
        Assert.Equal(ProvisioningDurumu.Tamamlandi, durum2);
        Assert.Null(durum3);
        Assert.Equal([kurulum.VeritabaniAdi, ikinci.VeritabaniAdi], uygulayici.CagrilanVeritabanlari);
        Assert.Equal([Hedef, "20261211010000_Ileri"], uygulayici.CagrilanSurumler);
        var surumler = await kurulum.Baglam.Set<TenantMigrationSurumu>().ToListAsync();
        Assert.Equal(2, surumler.Count);
        Assert.Equal(Hedef, surumler.Single(s => s.TenantId == kurulum.Tenant.Id).SurumId);
        Assert.Equal("20261211010000_Ileri", surumler.Single(s => s.TenantId == ikinci.Tenant.Id).SurumId);
    }

    [Fact]
    public async Task SiradakiIsiIsle_EszamanliIkiCalistirici_TekClaimAlir()
    {
        var kurulum = await KurulumAsync();
        // Ikinci calistirici ayri baglamdan kosar; SKIP LOCKED claim'i iki tarafa da
        // ayni satiri vermez — kaybeden ya null ya da baska is alir, cift uygulama olamaz.
        var masterDizesi = kurulum.Baglam.Database.GetConnectionString()!;
        await using var baglam2 = PostgreSqlKonteyneri.BaglamOlustur(masterDizesi);
        var isleyici1 = new TenantMigrationIsleyici(kurulum.Baglam, TimeProvider.System);
        var isleyici2 = new TenantMigrationIsleyici(baglam2, TimeProvider.System);
        var uygulayici = new IsaretUygulayici();

        var sonuclar = await Task.WhenAll(
            isleyici1.SiradakiIsiIsleAsync(kurulum.YonetimDizesi, uygulayici),
            isleyici2.SiradakiIsiIsleAsync(kurulum.YonetimDizesi, uygulayici));

        Assert.Single(sonuclar, durum => durum == ProvisioningDurumu.Tamamlandi);
        Assert.Single(sonuclar, durum => durum is null);
        Assert.Single(uygulayici.CagrilanSurumler);
    }

    [Fact]
    public async Task SiradakiIsiIsle_HataliIsYenidenKuyrugaAlininca_TekrarIslenir()
    {
        var kurulum = await KurulumAsync();
        var isleyici = new TenantMigrationIsleyici(kurulum.Baglam, TimeProvider.System);

        await isleyici.SiradakiIsiIsleAsync(kurulum.YonetimDizesi, new HataliUygulayici());
        kurulum.Isi.TekrarKuyrugaAl(DateTimeOffset.UtcNow);
        await kurulum.Baglam.SaveChangesAsync();

        var durum = await isleyici.SiradakiIsiIsleAsync(kurulum.YonetimDizesi, new IsaretUygulayici());

        Assert.Equal(ProvisioningDurumu.Tamamlandi, durum);
        Assert.True(await TabloVarMiAsync(kurulum, "isaret"));
    }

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

    // Ayni master DB'ye ikinci tenant + metadata + fiziksel DB + is ekler; kuyruk
    // siralamasini olusturma_zamani belirlediginden is daha gec damgalidir.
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

        return new Kurulum(ana.Baglam, ana.YonetimDizesi, veritabaniAdi, tenant, isi);
    }

    private static async Task<bool> TabloVarMiAsync(Kurulum kurulum, string tabloAdi)
    {
        await using var baglanti = new NpgsqlConnection(
            new NpgsqlConnectionStringBuilder(kurulum.YonetimDizesi) { Database = kurulum.VeritabaniAdi }.ConnectionString);
        await baglanti.OpenAsync();
        await using var komut = new NpgsqlCommand(
            "SELECT 1 FROM information_schema.tables WHERE table_schema = 'tup' AND table_name = @ad", baglanti);
        komut.Parameters.AddWithValue("ad", tabloAdi);
        return await komut.ExecuteScalarAsync() is not null;
    }

    private static async Task KomutCalistirAsync(string baglantiDizesi, string sql, string? veritabani = null)
    {
        var dize = veritabani is null
            ? baglantiDizesi
            : new NpgsqlConnectionStringBuilder(baglantiDizesi) { Database = veritabani }.ConnectionString;
        await using var baglanti = new NpgsqlConnection(dize);
        await baglanti.OpenAsync();
        await using var komut = new NpgsqlCommand(sql, baglanti);
        await komut.ExecuteNonQueryAsync();
    }
}
