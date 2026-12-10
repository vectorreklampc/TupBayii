using Microsoft.EntityFrameworkCore;
using Npgsql;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using TupBayiProje.Moduller.Tenancy.Domain;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;
using TupBayiProje.Moduller.Tenancy.Uygulama;
using Xunit;

namespace TupBayiProje.EntegrasyonTests;

// TBP-62 / ADR-015 / INV-TEN-003: resolver dogrulanmis tenant baglamindan metadata ve secret'i
// server-side cozerek fiziksel tenant DB baglantisini bounded onbellek uzerinden acar. Kanit
// DB tarafinda okunur: baglantinin gittigi veritabani ve kullanici SQL'den dogrulanir.
[Collection(PostgreSqlKoleksiyonu.Ad)]
public sealed class TenantBaglantiCozucusuTests(PostgreSqlKonteyneri postgreSql)
{
    [Fact]
    public async Task CozAsync_DogrulanmisBaglamla_DogruTenantVeritabaninaVeKullaniciyaAcilir()
    {
        var kurulum = await KurulumAsync(tenantSayisi: 1);
        await using var onbellek = kurulum.Onbellek;
        var cozucu = new TenantBaglantiCozucusu(kurulum.Metadata, kurulum.ParolaOkuyucu, onbellek, 4);

        await using var kiralama = await cozucu.CozAsync(kurulum.Baglamlar[0]);
        await using var baglanti = await kiralama.OpenConnectionAsync();

        Assert.Equal(kurulum.TenantVeritabaniAdlari[0], await SkalerAsync(baglanti, "SELECT current_database()"));
        Assert.Equal(kurulum.TenantKullaniciAdi, await SkalerAsync(baglanti, "SELECT current_user"));
    }

    [Fact]
    public async Task CozAsync_IkiFarkliTenant_AyriFizikselVeritabaninaAcilir()
    {
        var kurulum = await KurulumAsync(tenantSayisi: 2);
        await using var onbellek = kurulum.Onbellek;
        var cozucu = new TenantBaglantiCozucusu(kurulum.Metadata, kurulum.ParolaOkuyucu, onbellek, 4);

        await using var kiralama1 = await cozucu.CozAsync(kurulum.Baglamlar[0]);
        await using var kiralama2 = await cozucu.CozAsync(kurulum.Baglamlar[1]);
        await using var baglanti1 = await kiralama1.OpenConnectionAsync();
        await using var baglanti2 = await kiralama2.OpenConnectionAsync();

        Assert.Equal(kurulum.TenantVeritabaniAdlari[0], await SkalerAsync(baglanti1, "SELECT current_database()"));
        Assert.Equal(kurulum.TenantVeritabaniAdlari[1], await SkalerAsync(baglanti2, "SELECT current_database()"));
        Assert.NotEqual(kurulum.TenantVeritabaniAdlari[0], kurulum.TenantVeritabaniAdlari[1]);
    }

    [Fact]
    public async Task CozAsync_VeritabaniKaydiOlmayanTenant_KayitYokIleReddedilir()
    {
        var kurulum = await KurulumAsync(tenantSayisi: 0);
        await using var onbellek = kurulum.Onbellek;
        var cozucu = new TenantBaglantiCozucusu(kurulum.Metadata, kurulum.ParolaOkuyucu, onbellek, 4);
        var tenant = Tenant.Olustur();
        await KomutCalistirAsync(kurulum.MasterDizesi, $"INSERT INTO master.tenant (id) VALUES ('{tenant.Id}')");

        var hata = await Assert.ThrowsAsync<TenantVeritabaniMetadataHatasi>(
            async () => await cozucu.CozAsync(SentetikTenantBaglamiCozucu.Coz(tenant)));

        Assert.Equal(TenantVeritabaniMetadataHataSinifi.KayitYok, hata.Sinif);
        Assert.Equal(0, onbellek.OnbellektekiDataSourceSayisi);
    }

    [Fact]
    public async Task CozAsync_AyniTenantIcinIkinciCagri_OnbellektekiDataSourceuKiralar()
    {
        var kurulum = await KurulumAsync(tenantSayisi: 1);
        await using var onbellek = kurulum.Onbellek;
        var cozucu = new TenantBaglantiCozucusu(kurulum.Metadata, kurulum.ParolaOkuyucu, onbellek, 4);

        await using var kiralama1 = await cozucu.CozAsync(kurulum.Baglamlar[0]);
        await using var kiralama2 = await cozucu.CozAsync(kurulum.Baglamlar[0]);
        await using var baglanti2 = await kiralama2.OpenConnectionAsync();

        Assert.Equal(1, onbellek.AktifDataSourceSayisi);
        Assert.Equal(kurulum.TenantVeritabaniAdlari[0], await SkalerAsync(baglanti2, "SELECT current_database()"));
    }

    [Fact]
    public void BaglantiDizesiKur_Adr015HavuzBayraklariniVeMetadataAlanlariniZorlar()
    {
        var tenantId = Guid.CreateVersion7();
        var metadata = new TenantVeritabaniMetadatasi(
            tenantId, "pg-tenant-01.test.invalid", 5433, "tenant_db_01", "tenant_kullanici_01", $"tenants/{tenantId}/db");

        var dize = new NpgsqlConnectionStringBuilder(
            TenantBaglantiCozucusu.BaglantiDizesiKur(metadata, new TenantVeritabaniParolasi("gizli-parola"), 7));

        Assert.Equal("pg-tenant-01.test.invalid", dize.Host);
        Assert.Equal(5433, dize.Port);
        Assert.Equal("tenant_db_01", dize.Database);
        Assert.Equal("tenant_kullanici_01", dize.Username);
        Assert.Equal("gizli-parola", dize.Password);
        Assert.True(dize.Pooling);
        Assert.Equal(7, dize.MaxPoolSize);
        Assert.True(dize.NoResetOnClose);
        Assert.False(dize.Multiplexing);
        Assert.False(dize.IncludeErrorDetail);
    }

    private sealed record Kurulum(
        string MasterDizesi,
        TenantVeritabaniMetadataSaglayicisi Metadata,
        ITenantVeritabaniParolaOkuyucu ParolaOkuyucu,
        TenantVeritabaniDataSourceOnbellegi Onbellek,
        string TenantKullaniciAdi,
        IReadOnlyList<DogrulanmisTenantBaglami> Baglamlar,
        IReadOnlyList<string> TenantVeritabaniAdlari);

    private async Task<Kurulum> KurulumAsync(int tenantSayisi)
    {
        var masterDizesi = await postgreSql.BosVeritabaniOlusturAsync();
        await using (var baglam = PostgreSqlKonteyneri.BaglamOlustur(masterDizesi))
        {
            await baglam.Database.MigrateAsync();
        }

        await PostgreSqlKonteyneri.TenancyOkumaYetkisiniUygulaAsync(masterDizesi);

        var tenantDizesi = new NpgsqlConnectionStringBuilder(await postgreSql.BosVeritabaniOlusturAsync());
        var hedef = $"{tenantDizesi.Host}:{tenantDizesi.Port}";
        var baglamlar = new List<DogrulanmisTenantBaglami>();
        var veritabaniAdlari = new List<string>();
        for (var i = 0; i < tenantSayisi; i++)
        {
            var tenantVeritabaniDizesi = new NpgsqlConnectionStringBuilder(
                await postgreSql.BosVeritabaniOlusturAsync());
            var tenant = Tenant.Olustur();
            baglamlar.Add(SentetikTenantBaglamiCozucu.Coz(tenant));
            veritabaniAdlari.Add(tenantVeritabaniDizesi.Database!);
            await KomutCalistirAsync(
                masterDizesi,
                $"""
                INSERT INTO master.tenant (id) VALUES ('{tenant.Id}');
                INSERT INTO master.tenant_veritabani
                    (id, tenant_id, sunucu, port, veritabani_adi, kullanici_adi, secret_referansi)
                VALUES ('{Guid.CreateVersion7()}', '{tenant.Id}', '{tenantVeritabaniDizesi.Host}',
                    {tenantVeritabaniDizesi.Port}, '{tenantVeritabaniDizesi.Database}',
                    '{tenantVeritabaniDizesi.Username}', 'tenants/{tenant.Id}/db');
                """);
        }

        return new Kurulum(
            masterDizesi,
            new TenantVeritabaniMetadataSaglayicisi(
                postgreSql.TenancyRuntimeBaglantiDizesi(masterDizesi), [hedef]),
            new SabitParolaOkuyucu(tenantDizesi.Password!),
            new TenantVeritabaniDataSourceOnbellegi(new TenantVeritabaniDataSourceOnbellegiSecenekleri(
                4, TimeSpan.FromHours(1), TimeSpan.FromMinutes(5),
                TimeSpan.FromMinutes(1), TimeSpan.FromSeconds(5))),
            tenantDizesi.Username!,
            baglamlar,
            veritabaniAdlari);
    }

    // Parola okuyucu sozlesmesinin test karsiligi; donus degeri testcontainer parolasidir.
    private sealed class SabitParolaOkuyucu(string parola) : ITenantVeritabaniParolaOkuyucu
    {
        public Task<TenantVeritabaniParolasi> OkuAsync(
            DogrulanmisTenantBaglami tenantBaglami, CancellationToken cancellationToken = default) =>
            Task.FromResult(new TenantVeritabaniParolasi(parola));
    }

    private static async Task<string> SkalerAsync(NpgsqlConnection baglanti, string sql)
    {
        await using var komut = new NpgsqlCommand(sql, baglanti);
        return (string)(await komut.ExecuteScalarAsync())!;
    }

    private static async Task KomutCalistirAsync(string baglantiDizesi, string sql)
    {
        await using var baglanti = new NpgsqlConnection(baglantiDizesi);
        await baglanti.OpenAsync();
        await using var komut = new NpgsqlCommand(sql, baglanti);
        await komut.ExecuteNonQueryAsync();
    }
}
