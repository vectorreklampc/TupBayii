using Microsoft.EntityFrameworkCore;
using Npgsql;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using TupBayiProje.Moduller.Tenancy.Domain;
using Xunit;

namespace TupBayiProje.EntegrasyonTests;

// TBP-187 / SOT-PRV-001: provisioning isleyicisinin tek is kaniti — claim sonrasi
// veritabani, sema, en az yetkili runtime rol, OpenBao yazimi cagrisi ve hedef
// surume migration isi; idempotent tekrar ve acik kalma hesabi. Kanit DB tarafinda
// okunur: pg_database, pg_roles, master.tenant_migration_isi.
[Collection(PostgreSqlKoleksiyonu.Ad)]
public sealed class TenantProvisioningIsleyiciTests(PostgreSqlKonteyneri postgreSql)
{
    private const string HedefSurum = "20261231130000_MusteriLokasyonBackfill";

    [Fact]
    public async Task SiradakiIsiIsleAsync_KuyruktakiIs_TumAdimlariKurarVeTamamlar()
    {
        var kurulum = await KurulumAsync();
        await using var baglam = kurulum.Baglam;
        var secret = new SahteSecretSaglayici();
        var isleyici = new TenantProvisioningIsleyici(baglam, TimeProvider.System);

        var durum = await isleyici.SiradakiIsiIsleAsync(
            kurulum.YonetimDizesi, HedefSurum, secret);

        Assert.Equal(ProvisioningDurumu.Tamamlandi, durum);
        Assert.True(await VeritabaniVarMiAsync(kurulum.YonetimDizesi, kurulum.VeritabaniAdi));
        Assert.True(await SemaVarMiAsync(kurulum.YonetimDizesi, kurulum.VeritabaniAdi));
        Assert.True(await RolVarMiAsync(kurulum.YonetimDizesi, kurulum.RolAdi));
        Assert.NotNull(secret.YazilanParola);
        Assert.Equal(1, secret.YazimSayisi);

        // Migration isi hedef surumle kuyrukta.
        var mi = await baglam.Set<TenantMigrationIsi>().SingleAsync(i => i.TenantId == kurulum.Tenant.Id);
        Assert.Equal(HedefSurum, mi.HedefSurumId);
        Assert.Equal(ProvisioningDurumu.Kuyrukta, mi.Durum);
    }

    [Fact]
    public async Task SiradakiIsiIsleAsync_RolBaglantisi_TupSemasiniGorurVeBaskaVeritabaninaGiremez()
    {
        var kurulum = await KurulumAsync();
        await using var baglam = kurulum.Baglam;
        var secret = new SahteSecretSaglayici();
        var isleyici = new TenantProvisioningIsleyici(baglam, TimeProvider.System);
        await isleyici.SiradakiIsiIsleAsync(kurulum.YonetimDizesi, HedefSurum, secret);

        // Runtime rolle tenant DB'ye baglan: sema erisimi calisiyor.
        var rolDizesi = new NpgsqlConnectionStringBuilder(kurulum.YonetimDizesi)
        {
            Database = kurulum.VeritabaniAdi,
            Username = kurulum.RolAdi,
            Password = secret.YazilanParola,
        }.ConnectionString;
        await using (var baglanti = new NpgsqlConnection(rolDizesi))
        {
            await baglanti.OpenAsync();
            await using var komut = new NpgsqlCommand(
                $"SELECT 1 FROM information_schema.schemata WHERE schema_name = '{TenantVeritabaniBootstrapper.TenantSemaAdi}'",
                baglanti);
            Assert.NotNull(await komut.ExecuteScalarAsync());
        }

        // Ayni rol baska tenant'in veritabanina giremez: komsu DB'nin PUBLIC
        // connect'i kaldirilmis (her tenant ayni kurulumdan gecer) ve role grant yok.
        var baskiAdi = $"tbp_bask_{Guid.CreateVersion7():N}";
        await KomutCalistirAsync(kurulum.YonetimDizesi, $"CREATE DATABASE \"{baskiAdi}\"", "postgres");
        await KomutCalistirAsync(kurulum.YonetimDizesi, $"REVOKE CONNECT ON DATABASE \"{baskiAdi}\" FROM PUBLIC", "postgres");
        var baskiDizesi = new NpgsqlConnectionStringBuilder(rolDizesi) { Database = baskiAdi }.ConnectionString;
        await Assert.ThrowsAsync<PostgresException>(async () =>
        {
            await using var baglanti = new NpgsqlConnection(baskiDizesi);
            await baglanti.OpenAsync();
        });
    }

    [Fact]
    public async Task SiradakiIsiIsleAsync_IkinciCalistirma_IdempotentVeTekMigrationIsi()
    {
        var kurulum = await KurulumAsync();
        var secret = new SahteSecretSaglayici();

        // Ilk calistirma ayri baglamda.
        await using (var baglam = kurulum.Baglam)
        {
            var isleyici = new TenantProvisioningIsleyici(baglam, TimeProvider.System);
            Assert.Equal(
                ProvisioningDurumu.Tamamlandi,
                await isleyici.SiradakiIsiIsleAsync(kurulum.YonetimDizesi, HedefSurum, secret));
        }

        // Is Tamamlandi'da kaldigi icin ikinci claim null doner; migration isi tek kalir.
        var baglam2 = PostgreSqlKonteyneri.BaglamOlustur(kurulum.MasterDizesi);
        var isleyici2 = new TenantProvisioningIsleyici(baglam2, TimeProvider.System);
        Assert.Null(await isleyici2.SiradakiIsiIsleAsync(kurulum.YonetimDizesi, HedefSurum, secret));
        Assert.Equal(1, await baglam2.Set<TenantMigrationIsi>().CountAsync(i => i.TenantId == kurulum.Tenant.Id));
        Assert.Equal(1, secret.YazimSayisi);
    }

    [Fact]
    public async Task SiradakiIsiIsleAsync_MetadataKaydiOlmayanIs_HataliyaDusurulur()
    {
        var kurulum = await KurulumAsync(metadataKur: false);
        await using var baglam = kurulum.Baglam;
        var isleyici = new TenantProvisioningIsleyici(baglam, TimeProvider.System);

        var durum = await isleyici.SiradakiIsiIsleAsync(
            kurulum.YonetimDizesi, HedefSurum, new SahteSecretSaglayici());

        Assert.Equal(ProvisioningDurumu.Hatali, durum);
        await baglam.Entry(kurulum.Isi).ReloadAsync();
        Assert.Equal(TenantProvisioningIsleyici.HataKoduMetadataYok, kurulum.Isi.SonHataKodu);
    }

    [Fact]
    public async Task SiradakiIsiIsleAsync_SecretYazimiBasarisiz_IsHataliyaDuserVeTekrarGuvvenli()
    {
        var kurulum = await KurulumAsync();
        await using var baglam = kurulum.Baglam;
        var isleyici = new TenantProvisioningIsleyici(baglam, TimeProvider.System);
        var bozuk = new SahteSecretSaglayici { Hata = true };

        var durum = await isleyici.SiradakiIsiIsleAsync(kurulum.YonetimDizesi, HedefSurum, bozuk);

        Assert.Equal(ProvisioningDurumu.Hatali, durum);
        // Migration isi acilmamis olmali; retry'da ikinci kayit urememesi icin.
        Assert.Equal(0, await baglam.Set<TenantMigrationIsi>().CountAsync(i => i.TenantId == kurulum.Tenant.Id));

        // Tekrar: Hatali is once kuyruga doner (siniflandirma sorumlulugu),
        // sonra ayni claim idempotent sonuclanir.
        await baglam.Entry(kurulum.Isi).ReloadAsync();
        kurulum.Isi.TekrarKuyrugaAl(DateTimeOffset.UtcNow);
        await baglam.SaveChangesAsync();
        var durum2 = await isleyici.SiradakiIsiIsleAsync(
            kurulum.YonetimDizesi, HedefSurum, new SahteSecretSaglayici());
        Assert.Equal(ProvisioningDurumu.Tamamlandi, durum2);
        Assert.Equal(1, await baglam.Set<TenantMigrationIsi>().CountAsync(i => i.TenantId == kurulum.Tenant.Id));
    }

    [Fact]
    public async Task HazirMiAsync_IsTamamAmaSurumGeri_FalseDoner()
    {
        var kurulum = await KurulumAsync();
        await using var baglam = kurulum.Baglam;
        var servis = new TenantProvisioningServisi(baglam, TimeProvider.System);
        Assert.False(await servis.HazirMiAsync(kurulum.Tenant.Id, HedefSurum));

        var isleyici = new TenantProvisioningIsleyici(baglam, TimeProvider.System);
        await isleyici.SiradakiIsiIsleAsync(kurulum.YonetimDizesi, HedefSurum, new SahteSecretSaglayici());
        // Provisioning tamam ama migration registry henuz yazilmadi.
        Assert.False(await servis.HazirMiAsync(kurulum.Tenant.Id, HedefSurum));

        baglam.Set<TenantMigrationSurumu>().Add(
            TenantMigrationSurumu.Olustur(kurulum.Tenant.Id, HedefSurum, DateTimeOffset.UtcNow));
        await baglam.SaveChangesAsync();
        Assert.True(await servis.HazirMiAsync(kurulum.Tenant.Id, HedefSurum));
        Assert.False(await servis.HazirMiAsync(kurulum.Tenant.Id, "20270101000000_YeniSurum"));
    }

    [Fact]
    public async Task SurumTarayici_GerideKalanTenanta_IsAcar()
    {
        var kurulum = await KurulumAsync();
        await using var baglam = kurulum.Baglam;

        // Provisioning tamamlanmis, registry geride: yeni surum isi acilmali.
        var isleyici = new TenantProvisioningIsleyici(baglam, TimeProvider.System);
        await isleyici.SiradakiIsiIsleAsync(kurulum.YonetimDizesi, "20260101000000_EskiSurum", new SahteSecretSaglayici());
        var eskiIs = await baglam.Set<TenantMigrationIsi>().SingleAsync(i => i.TenantId == kurulum.Tenant.Id);
        eskiIs.CalistirmayaAl(DateTimeOffset.UtcNow);
        eskiIs.Tamamla(DateTimeOffset.UtcNow);
        baglam.Set<TenantMigrationSurumu>().Add(
            TenantMigrationSurumu.Olustur(kurulum.Tenant.Id, "20260101000000_EskiSurum", DateTimeOffset.UtcNow));
        await baglam.SaveChangesAsync();

        var tarayici = new TenantMigrationSurumTarayici(baglam, TimeProvider.System);
        var acilan = await tarayici.EksikIsleriAcAsync(HedefSurum);
        Assert.Equal(1, acilan);
        var yeniIs = await baglam.Set<TenantMigrationIsi>()
            .SingleAsync(i => i.TenantId == kurulum.Tenant.Id && i.HedefSurumId == HedefSurum);
        Assert.Equal(ProvisioningDurumu.Kuyrukta, yeniIs.Durum);

        // Canli is varken ikinci tarama is acmaz.
        Assert.Equal(0, await tarayici.EksikIsleriAcAsync(HedefSurum));
    }

    [Fact]
    public async Task SiradakiIsiIsleAsync_AyniRolAdiBaskaTenant_IkinciTenantHataliyaDuser()
    {
        var kurulum = await KurulumAsync();
        await using var baglam = kurulum.Baglam;
        var secret = new SahteSecretSaglayici();
        var isleyici = new TenantProvisioningIsleyici(baglam, TimeProvider.System);

        // Ikinci tenant ayni rol adini tasiyan metadata ile kuyruga girer.
        var tenant2 = Tenant.Olustur();
        var isi2 = TenantProvisioningIsi.KuyrugaAl(tenant2.Id, DateTimeOffset.UtcNow);
        var veritabaniAdi2 = $"tbp_kur2_{Guid.CreateVersion7():N}";
        baglam.Set<Tenant>().Add(tenant2);
        baglam.Set<TenantProvisioningIsi>().Add(isi2);
        await baglam.SaveChangesAsync();
        var hedef = new NpgsqlConnectionStringBuilder(kurulum.YonetimDizesi);
        await KomutCalistirAsync(
            kurulum.MasterDizesi,
            $"""
            INSERT INTO master.tenant_veritabani
                (id, tenant_id, sunucu, port, veritabani_adi, kullanici_adi, secret_referansi)
            VALUES ('{Guid.CreateVersion7()}', '{tenant2.Id}', '{hedef.Host}',
                {hedef.Port}, '{veritabaniAdi2}', '{kurulum.RolAdi}', 'tenants/{tenant2.Id}/db');
            """);

        // Ilk tenant tamamlanir; ikinci ayni rol adini kullanamaz.
        Assert.Equal(
            ProvisioningDurumu.Tamamlandi,
            await isleyici.SiradakiIsiIsleAsync(kurulum.YonetimDizesi, HedefSurum, secret));
        var durum2 = await isleyici.SiradakiIsiIsleAsync(kurulum.YonetimDizesi, HedefSurum, secret);
        Assert.Equal(ProvisioningDurumu.Hatali, durum2);
        await baglam.Entry(isi2).ReloadAsync();
        Assert.Equal(TenantProvisioningIsleyici.HataKoduKurulumHatasi, isi2.SonHataKodu);

        // Ilk tenant'in rolu parolasi ezilmeden kendi DB'sine baglanmaya devam eder.
        var rolDizesi = new NpgsqlConnectionStringBuilder(kurulum.YonetimDizesi)
        {
            Database = kurulum.VeritabaniAdi,
            Username = kurulum.RolAdi,
            Password = secret.YazilanParola,
        }.ConnectionString;
        await using var baglanti = new NpgsqlConnection(rolDizesi);
        await baglanti.OpenAsync();
        Assert.Equal(1, secret.YazimSayisi);
    }

    [Fact]
    public async Task SurumTarayici_BasarisizHedefIsiVar_IkinciIsAcilmazVeHataUretmez()
    {
        var kurulum = await KurulumAsync();
        await using var baglam = kurulum.Baglam;

        // Provisioning tamam; ayni hedef icin Basarisiz bir is ve geride registry var.
        var isleyici = new TenantProvisioningIsleyici(baglam, TimeProvider.System);
        await isleyici.SiradakiIsiIsleAsync(kurulum.YonetimDizesi, HedefSurum, new SahteSecretSaglayici());
        var migIsi = await baglam.Set<TenantMigrationIsi>().SingleAsync(i => i.TenantId == kurulum.Tenant.Id);
        migIsi.CalistirmayaAl(DateTimeOffset.UtcNow);
        migIsi.HataIleDusur("TRN_TEST", DateTimeOffset.UtcNow);
        migIsi.BasarisizYap("TRN_TEST", DateTimeOffset.UtcNow);
        await baglam.SaveChangesAsync();

        // ix_tenant_migration_isi_tenant_hedef kosulsuz unique: NOT EXISTS yalniz
        // canli isi dislarsa bu INSERT unique ihlaliyle patlar; hedef de dislanmali.
        var tarayici = new TenantMigrationSurumTarayici(baglam, TimeProvider.System);
        var acilan = await tarayici.EksikIsleriAcAsync(HedefSurum);
        Assert.Equal(0, acilan);
        Assert.Equal(1, await baglam.Set<TenantMigrationIsi>().CountAsync(i => i.TenantId == kurulum.Tenant.Id));
    }

    private sealed record Kurulum(
        MasterVeritabaniBaglami Baglam,
        string MasterDizesi,
        string YonetimDizesi,
        string VeritabaniAdi,
        string RolAdi,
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
        var rolAdi = $"tbp_rol_{Guid.CreateVersion7():N}"[..30];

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
                    {hedef.Port}, '{veritabaniAdi}', '{rolAdi}', 'tenants/{tenant.Id}/db');
                """);
        }

        return new Kurulum(baglam, masterDizesi, yonetimDizesi, veritabaniAdi, rolAdi, tenant, isi);
    }

    private sealed class SahteSecretSaglayici : ITenantVeritabaniSecretSaglayicisi
    {
        public bool Hata { get; set; }
        public string? YazilanParola { get; private set; }
        public int YazimSayisi { get; private set; }

        public Task<TenantVeritabaniParolasi> OkuAsync(
            TenantVeritabaniMetadatasi metadata, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task YazAsync(
            TenantVeritabaniMetadatasi metadata, TenantVeritabaniParolasi parola, CancellationToken cancellationToken = default)
        {
            if (Hata)
            {
                throw new OpenBaoOkumaHatasi(OpenBaoOkumaHataSinifi.SaglayiciErisilemedi);
            }

            YazimSayisi++;
            YazilanParola = parola.Deger;
            return Task.CompletedTask;
        }

        public void Dispose() { }
    }

    private static async Task<bool> VeritabaniVarMiAsync(string yonetimDizesi, string veritabaniAdi)
    {
        await using var baglanti = new NpgsqlConnection(yonetimDizesi);
        await baglanti.OpenAsync();
        await using var komut = new NpgsqlCommand("SELECT 1 FROM pg_database WHERE datname = @ad", baglanti);
        komut.Parameters.AddWithValue("ad", veritabaniAdi);
        return await komut.ExecuteScalarAsync() is not null;
    }

    private static async Task<bool> SemaVarMiAsync(string yonetimDizesi, string veritabaniAdi)
    {
        await using var baglanti = new NpgsqlConnection(
            new NpgsqlConnectionStringBuilder(yonetimDizesi) { Database = veritabaniAdi }.ConnectionString);
        await baglanti.OpenAsync();
        await using var komut = new NpgsqlCommand(
            $"SELECT 1 FROM information_schema.schemata WHERE schema_name = '{TenantVeritabaniBootstrapper.TenantSemaAdi}'",
            baglanti);
        return await komut.ExecuteScalarAsync() is not null;
    }

    private static async Task<bool> RolVarMiAsync(string yonetimDizesi, string rolAdi)
    {
        await using var baglanti = new NpgsqlConnection(yonetimDizesi);
        await baglanti.OpenAsync();
        await using var komut = new NpgsqlCommand("SELECT 1 FROM pg_roles WHERE rolname = @ad", baglanti);
        komut.Parameters.AddWithValue("ad", rolAdi);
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
