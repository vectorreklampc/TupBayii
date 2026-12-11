using Microsoft.EntityFrameworkCore;
using Npgsql;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using TupBayiProje.Moduller.Tenancy.Domain;
using Xunit;

namespace TupBayiProje.EntegrasyonTests;

// TBP-69 / SOT-PRV-001: provisioning uygulama servisi — Baslat tenant ve kuyruk
// isini tek transaction'da yaratir; DurumGetir okuma modelini dondurur;
// YenidenDene/IptalEt varligin acik gecis kenarlariyla calisir, uygunsuz
// cagri PRV_GECIS_GECERSIZ ile state birakmadan reddedilir.
[Collection(PostgreSqlKoleksiyonu.Ad)]
public sealed class TenantProvisioningServisiTests(PostgreSqlKonteyneri postgreSql)
{
    [Fact]
    public async Task Baslat_TenantVeIsiTekTransactiondaKuyrugaAlir()
    {
        await using var baglam = await BaglamOlusturAsync();
        var servis = new TenantProvisioningServisi(baglam, TimeProvider.System);

        var kayit = await servis.BaslatAsync(Girdi());

        Assert.Equal(ProvisioningDurumu.Kuyrukta, kayit.Durum);
        Assert.Equal(0, kayit.DenemeSayisi);
        Assert.Null(kayit.SonHataKodu);
        Assert.NotEqual(Guid.Empty, kayit.TenantId);
        Assert.NotEqual(Guid.Empty, kayit.IsId);
        // Tenant ve is ayni transaction'da yazildi — biri olmadan digeri var olamaz.
        Assert.True(await baglam.Set<Tenant>().AnyAsync(t => t.Id == kayit.TenantId));
        var isi = await baglam.Set<TenantProvisioningIsi>().SingleAsync(i => i.TenantId == kayit.TenantId);
        Assert.Equal(kayit.IsId, isi.Id);
    }

    [Fact]
    public async Task Baslat_IkiCagri_IkiAyriTenantVeIsUretir()
    {
        await using var baglam = await BaglamOlusturAsync();
        var servis = new TenantProvisioningServisi(baglam, TimeProvider.System);

        var birinci = await servis.BaslatAsync(Girdi("tup_tenant_bir"));
        var ikinci = await servis.BaslatAsync(Girdi("tup_tenant_iki"));

        Assert.NotEqual(birinci.TenantId, ikinci.TenantId);
        Assert.NotEqual(birinci.IsId, ikinci.IsId);
        Assert.Equal(2, await baglam.Set<TenantProvisioningIsi>().CountAsync());
    }

    [Fact]
    public async Task DurumGetir_KayitVar_VeriAlanlariylaDoner()
    {
        await using var baglam = await BaglamOlusturAsync();
        var servis = new TenantProvisioningServisi(baglam, TimeProvider.System);
        var baslatilan = await servis.BaslatAsync(Girdi());

        var kayit = await servis.DurumGetirAsync(baslatilan.TenantId);

        Assert.NotNull(kayit);
        Assert.Equal(baslatilan.IsId, kayit.IsId);
        Assert.Equal(baslatilan.TenantId, kayit.TenantId);
        Assert.Equal(ProvisioningDurumu.Kuyrukta, kayit.Durum);
        Assert.True(kayit.OlusturmaZamani <= kayit.GuncellemeZamani);
    }

    [Fact]
    public async Task DurumGetir_KayitYok_NullDoner()
    {
        await using var baglam = await BaglamOlusturAsync();
        var servis = new TenantProvisioningServisi(baglam, TimeProvider.System);

        Assert.Null(await servis.DurumGetirAsync(Guid.CreateVersion7()));
    }

    [Fact]
    public async Task YenidenDene_HataliIs_KuyrugaGeriAlir()
    {
        await using var baglam = await BaglamOlusturAsync();
        var servis = new TenantProvisioningServisi(baglam, TimeProvider.System);
        var baslatilan = await servis.BaslatAsync(Girdi());
        var isi = await baglam.Set<TenantProvisioningIsi>().SingleAsync();
        isi.CalistirmayaAl(DateTimeOffset.UtcNow);
        isi.HataIleDusur("PRV_DB_HATASI", DateTimeOffset.UtcNow);
        await baglam.SaveChangesAsync();

        var kayit = await servis.YenidenDeneAsync(baslatilan.TenantId);

        Assert.NotNull(kayit);
        Assert.Equal(ProvisioningDurumu.Kuyrukta, kayit.Durum);
        Assert.Equal(1, kayit.DenemeSayisi);
        Assert.Equal("PRV_DB_HATASI", kayit.SonHataKodu);
    }

    [Fact]
    public async Task YenidenDene_KuyruktakiIs_GecisReddedilirVeStateKorunur()
    {
        await using var baglam = await BaglamOlusturAsync();
        var servis = new TenantProvisioningServisi(baglam, TimeProvider.System);
        var baslatilan = await servis.BaslatAsync(Girdi());

        var hata = await Assert.ThrowsAsync<InvalidOperationException>(
            () => servis.YenidenDeneAsync(baslatilan.TenantId));

        Assert.Contains(TenantProvisioningIsi.HataKoduGecisGecersiz, hata.Message);
        await baglam.Entry(
            await baglam.Set<TenantProvisioningIsi>().SingleAsync()).ReloadAsync();
        var kayit = await servis.DurumGetirAsync(baslatilan.TenantId);
        Assert.Equal(ProvisioningDurumu.Kuyrukta, kayit!.Durum);
    }

    [Fact]
    public async Task IptalEt_KuyruktakiIs_IptalEdilir()
    {
        await using var baglam = await BaglamOlusturAsync();
        var servis = new TenantProvisioningServisi(baglam, TimeProvider.System);
        var baslatilan = await servis.BaslatAsync(Girdi());

        var kayit = await servis.IptalEtAsync(baslatilan.TenantId);

        Assert.NotNull(kayit);
        Assert.Equal(ProvisioningDurumu.IptalEdildi, kayit.Durum);
    }

    [Fact]
    public async Task IptalEt_CalisanIs_GecisReddedilir()
    {
        await using var baglam = await BaglamOlusturAsync();
        var servis = new TenantProvisioningServisi(baglam, TimeProvider.System);
        var baslatilan = await servis.BaslatAsync(Girdi());
        var isi = await baglam.Set<TenantProvisioningIsi>().SingleAsync();
        isi.CalistirmayaAl(DateTimeOffset.UtcNow);
        await baglam.SaveChangesAsync();

        var hata = await Assert.ThrowsAsync<InvalidOperationException>(
            () => servis.IptalEtAsync(baslatilan.TenantId));

        Assert.Contains(TenantProvisioningIsi.HataKoduGecisGecersiz, hata.Message);
    }

    [Fact]
    public async Task YenidenDeneVeIptal_KayitYok_NullDoner()
    {
        await using var baglam = await BaglamOlusturAsync();
        var servis = new TenantProvisioningServisi(baglam, TimeProvider.System);

        Assert.Null(await servis.YenidenDeneAsync(Guid.CreateVersion7()));
        Assert.Null(await servis.IptalEtAsync(Guid.CreateVersion7()));
    }

    [Fact]
    public async Task YasamDongusu_BaslatBootstrapTamamla_DurumTamamlandiDoner()
    {
        var masterDizesi = await postgreSql.BosVeritabaniOlusturAsync();
        await using var baglam = PostgreSqlKonteyneri.BaglamOlustur(masterDizesi);
        await baglam.Database.MigrateAsync();
        var hedef = new NpgsqlConnectionStringBuilder(await postgreSql.BosVeritabaniOlusturAsync());
        var yonetimDizesi = new NpgsqlConnectionStringBuilder(hedef.ConnectionString)
        {
            Database = "postgres",
        }.ConnectionString;
        var servis = new TenantProvisioningServisi(baglam, TimeProvider.System);
        var bootstrapper = new TenantVeritabaniBootstrapper(baglam, TimeProvider.System);

        var baslatilan = await servis.BaslatAsync(Girdi());
        var durum = await bootstrapper.CalistirAsync(baslatilan.TenantId, yonetimDizesi);

        Assert.Equal(ProvisioningDurumu.Tamamlandi, durum);
        var kayit = await servis.DurumGetirAsync(baslatilan.TenantId);
        Assert.Equal(ProvisioningDurumu.Tamamlandi, kayit!.Durum);
        var metadata = await baglam.Set<TenantVeritabani>().SingleAsync(t => t.TenantId == baslatilan.TenantId);
        Assert.StartsWith("tup_tenant_", metadata.VeritabaniAdi);
    }

    private static TenantProvisioningBaslatmaGirdisi Girdi(string? veritabaniAdi = null) =>
        new("localhost", 5432, veritabaniAdi ?? $"tup_tenant_{Guid.CreateVersion7():N}", "tup_tenant");

    private static async Task<bool> DbVarMiAsync(string yonetimDizesi, string veritabaniAdi)
    {
        await using var baglanti = new NpgsqlConnection(yonetimDizesi);
        await baglanti.OpenAsync();
        await using var komut = new NpgsqlCommand("SELECT 1 FROM pg_database WHERE datname = @ad", baglanti);
        komut.Parameters.AddWithValue("ad", veritabaniAdi);
        return await komut.ExecuteScalarAsync() is not null;
    }

    private async Task<MasterVeritabaniBaglami> BaglamOlusturAsync()
    {
        var baglam = PostgreSqlKonteyneri.BaglamOlustur(await postgreSql.BosVeritabaniOlusturAsync());
        await baglam.Database.MigrateAsync();
        return baglam;
    }
}
