using Microsoft.EntityFrameworkCore;
using Npgsql;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using TupBayiProje.Moduller.Tenancy.Domain;
using Xunit;

namespace TupBayiProje.EntegrasyonTests;

// TBP-65 / SOT-PRV-001 / ADR-016: bootstrapper kuyruktaki provisioning isini claim'ler,
// fiziksel veritabanini ve kanonik tenant semasini idempotent kurar, sonucu is state
// makinesine yazar. Kanit DB tarafinda okunur: pg_database ve information_schema.
[Collection(PostgreSqlKoleksiyonu.Ad)]
public sealed class TenantVeritabaniBootstrapperTests(PostgreSqlKonteyneri postgreSql)
{
    [Fact]
    public async Task CalistirAsync_KuyruktakiIs_VeritabaniVeSemayiKurarVeIsiTamamlar()
    {
        var kurulum = await KurulumAsync();
        await using var baglam = kurulum.Baglam;
        var bootstrapper = new TenantVeritabaniBootstrapper(baglam, TimeProvider.System);

        var durum = await bootstrapper.CalistirAsync(kurulum.Tenant.Id, kurulum.YonetimDizesi);

        Assert.Equal(ProvisioningDurumu.Tamamlandi, durum);
        Assert.True(await VeritabaniVarMiAsync(kurulum.YonetimDizesi, kurulum.VeritabaniAdi));
        Assert.True(await SemaVarMiAsync(kurulum.YonetimDizesi, kurulum.VeritabaniAdi, TenantVeritabaniBootstrapper.TenantSemaAdi));

        await baglam.Entry(kurulum.Isi).ReloadAsync();
        Assert.Equal(ProvisioningDurumu.Tamamlandi, kurulum.Isi.Durum);
        Assert.Equal(0, kurulum.Isi.DenemeSayisi);
        Assert.Null(kurulum.Isi.SonHataKodu);
    }

    [Fact]
    public async Task CalistirAsync_IkinciCagri_TamamlanmisIsteIdempotentKalir()
    {
        var kurulum = await KurulumAsync();
        await using var baglam = kurulum.Baglam;
        var bootstrapper = new TenantVeritabaniBootstrapper(baglam, TimeProvider.System);

        await bootstrapper.CalistirAsync(kurulum.Tenant.Id, kurulum.YonetimDizesi);
        var durum = await bootstrapper.CalistirAsync(kurulum.Tenant.Id, kurulum.YonetimDizesi);

        Assert.Equal(ProvisioningDurumu.Tamamlandi, durum);
        await baglam.Entry(kurulum.Isi).ReloadAsync();
        Assert.Equal(0, kurulum.Isi.DenemeSayisi);
    }

    [Fact]
    public async Task CalistirAsync_VeritabaniOncedenOlusturulmussa_KismiKurulumToparlanir()
    {
        var kurulum = await KurulumAsync();
        await using var baglam = kurulum.Baglam;
        // Crash senaryosu: is onceki denemede DB'yi kurmus ama Tamamlandi yazilamamis.
        await KomutCalistirAsync(
            kurulum.YonetimDizesi, $"CREATE DATABASE \"{kurulum.VeritabaniAdi}\"", "postgres");
        var bootstrapper = new TenantVeritabaniBootstrapper(baglam, TimeProvider.System);

        var durum = await bootstrapper.CalistirAsync(kurulum.Tenant.Id, kurulum.YonetimDizesi);

        Assert.Equal(ProvisioningDurumu.Tamamlandi, durum);
        Assert.True(await SemaVarMiAsync(kurulum.YonetimDizesi, kurulum.VeritabaniAdi, TenantVeritabaniBootstrapper.TenantSemaAdi));
    }

    [Fact]
    public async Task CalistirAsync_MetadataKaydiOlmayanIs_HataliyaDusurulur()
    {
        var kurulum = await KurulumAsync(metadataKur: false);
        await using var baglam = kurulum.Baglam;
        var bootstrapper = new TenantVeritabaniBootstrapper(baglam, TimeProvider.System);

        var durum = await bootstrapper.CalistirAsync(kurulum.Tenant.Id, kurulum.YonetimDizesi);

        Assert.Equal(ProvisioningDurumu.Hatali, durum);
        await baglam.Entry(kurulum.Isi).ReloadAsync();
        Assert.Equal(TenantVeritabaniBootstrapper.HataKoduMetadataYok, kurulum.Isi.SonHataKodu);
    }

    [Fact]
    public async Task CalistirAsync_HataliIs_TekrarKuyrugaAlinirVeCalistirilir()
    {
        var kurulum = await KurulumAsync();
        await using var baglam = kurulum.Baglam;
        kurulum.Isi.CalistirmayaAl(DateTimeOffset.UtcNow);
        kurulum.Isi.HataIleDusur("PRV_GECICI_HATA", DateTimeOffset.UtcNow);
        await baglam.SaveChangesAsync();
        var bootstrapper = new TenantVeritabaniBootstrapper(baglam, TimeProvider.System);

        var durum = await bootstrapper.CalistirAsync(kurulum.Tenant.Id, kurulum.YonetimDizesi);

        Assert.Equal(ProvisioningDurumu.Tamamlandi, durum);
        Assert.True(await VeritabaniVarMiAsync(kurulum.YonetimDizesi, kurulum.VeritabaniAdi));
    }

    [Fact]
    public async Task CalistirAsync_CalisiyordaKalmisIs_ResumeIleTamamlanir()
    {
        var kurulum = await KurulumAsync();
        await using var baglam = kurulum.Baglam;
        // Codex P1: claim yazilip worker dustu; is Calisiyor'da takilmasin.
        kurulum.Isi.CalistirmayaAl(DateTimeOffset.UtcNow);
        await baglam.SaveChangesAsync();
        var bootstrapper = new TenantVeritabaniBootstrapper(baglam, TimeProvider.System);

        var durum = await bootstrapper.CalistirAsync(kurulum.Tenant.Id, kurulum.YonetimDizesi);

        Assert.Equal(ProvisioningDurumu.Tamamlandi, durum);
        Assert.True(await VeritabaniVarMiAsync(kurulum.YonetimDizesi, kurulum.VeritabaniAdi));
        Assert.True(await SemaVarMiAsync(kurulum.YonetimDizesi, kurulum.VeritabaniAdi, TenantVeritabaniBootstrapper.TenantSemaAdi));
    }

    [Fact]
    public async Task CalistirAsync_IsKaydiOlmayanTenant_Reddedilir()
    {
        var kurulum = await KurulumAsync();
        await using var baglam = kurulum.Baglam;
        var bootstrapper = new TenantVeritabaniBootstrapper(baglam, TimeProvider.System);

        var hata = await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await bootstrapper.CalistirAsync(Guid.CreateVersion7(), kurulum.YonetimDizesi));

        Assert.Equal(TenantVeritabaniBootstrapper.HataKoduIsYok, hata.Message);
    }

    [Fact]
    public async Task CalistirAsync_TerminalDurumdakiIs_Reddedilir()
    {
        var kurulum = await KurulumAsync();
        await using var baglam = kurulum.Baglam;
        kurulum.Isi.IptalEt(DateTimeOffset.UtcNow);
        await baglam.SaveChangesAsync();
        var bootstrapper = new TenantVeritabaniBootstrapper(baglam, TimeProvider.System);

        var hata = await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await bootstrapper.CalistirAsync(kurulum.Tenant.Id, kurulum.YonetimDizesi));

        Assert.Equal(TenantVeritabaniBootstrapper.HataKoduIsTerminal, hata.Message);
    }

    [Fact]
    public async Task CalistirAsync_UlasilamayanSunucu_IsiHataliyaDusurur()
    {
        var kurulum = await KurulumAsync();
        await using var baglam = kurulum.Baglam;
        var bootstrapper = new TenantVeritabaniBootstrapper(baglam, TimeProvider.System);
        var kopukDizesi = new NpgsqlConnectionStringBuilder(kurulum.YonetimDizesi)
        {
            Host = "127.0.0.1",
            Port = 1,
            Timeout = 2,
        }.ConnectionString;

        var durum = await bootstrapper.CalistirAsync(kurulum.Tenant.Id, kopukDizesi);

        Assert.Equal(ProvisioningDurumu.Hatali, durum);
        await baglam.Entry(kurulum.Isi).ReloadAsync();
        Assert.Equal(TenantVeritabaniBootstrapper.HataKoduVeritabaniHatasi, kurulum.Isi.SonHataKodu);
    }

    private sealed record Kurulum(
        MasterVeritabaniBaglami Baglam,
        string YonetimDizesi,
        string VeritabaniAdi,
        Tenant Tenant,
        TenantProvisioningIsi Isi);

    private async Task<Kurulum> KurulumAsync(bool metadataKur = true)
    {
        var masterDizesi = await postgreSql.BosVeritabaniOlusturAsync();
        var baglam = PostgreSqlKonteyneri.BaglamOlustur(masterDizesi);
        await baglam.Database.MigrateAsync();

        var hedef = new NpgsqlConnectionStringBuilder(await postgreSql.BosVeritabaniOlusturAsync());
        var yonetimDizesi = new NpgsqlConnectionStringBuilder(hedef.ConnectionString) { Database = "postgres" }.ConnectionString;
        var veritabaniAdi = $"tbp_kur_{Guid.CreateVersion7():N}";

        var tenant = Tenant.Olustur();
        var isi = TenantProvisioningIsi.KuyrugaAl(tenant.Id, DateTimeOffset.UtcNow);
        baglam.Set<Tenant>().Add(tenant);
        baglam.Set<TenantProvisioningIsi>().Add(isi);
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

        return new Kurulum(baglam, yonetimDizesi, veritabaniAdi, tenant, isi);
    }

    private static async Task<bool> VeritabaniVarMiAsync(string yonetimDizesi, string veritabaniAdi)
    {
        await using var baglanti = new NpgsqlConnection(yonetimDizesi);
        await baglanti.OpenAsync();
        await using var komut = new NpgsqlCommand(
            "SELECT 1 FROM pg_database WHERE datname = @ad", baglanti);
        komut.Parameters.AddWithValue("ad", veritabaniAdi);
        return await komut.ExecuteScalarAsync() is not null;
    }

    private static async Task<bool> SemaVarMiAsync(string yonetimDizesi, string veritabaniAdi, string semaAdi)
    {
        await using var baglanti = new NpgsqlConnection(
            new NpgsqlConnectionStringBuilder(yonetimDizesi) { Database = veritabaniAdi }.ConnectionString);
        await baglanti.OpenAsync();
        await using var komut = new NpgsqlCommand(
            "SELECT 1 FROM information_schema.schemata WHERE schema_name = @ad", baglanti);
        komut.Parameters.AddWithValue("ad", semaAdi);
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
