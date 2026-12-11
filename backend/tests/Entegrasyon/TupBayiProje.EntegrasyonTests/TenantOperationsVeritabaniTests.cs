using Microsoft.EntityFrameworkCore;
using Npgsql;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using TupBayiProje.Moduller.Tenancy.Domain;
using TupBayiProje.Moduller.Tenancy.Uygulama;
using TupBayiProje.Moduller.TenantOperations.Altyapi;
using TupBayiProje.Moduller.TenantOperations.Domain;
using Xunit;

namespace TupBayiProje.EntegrasyonTests;

// TBP-86 / SOT-OPS-001 / ADR-016: Tenant Operations'in ilk tenant migration'i gercek
// tenant DB'sinde tup.isletme ve tup.sube tablolarini kurar; uygulama idempotent ve
// forward-only'dir, domain varliklari DbContext uzerinden kalici olur.
[Collection(PostgreSqlKoleksiyonu.Ad)]
public sealed class TenantOperationsVeritabaniTests(PostgreSqlKonteyneri postgreSql)
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 12, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task UygulaAsync_IlkSurum_IsletmeVeSubeTablolariniTupSemasindaKurar()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TenantOperationsMigrationAdimlari.Adimlar);

        await uygulayici.UygulaAsync(dize, TenantOperationsMigrationAdimlari.IsletmeVeSubeSurumu);

        Assert.True(await TabloVarMiAsync(dize, "isletme"));
        Assert.True(await TabloVarMiAsync(dize, "sube"));
        Assert.True(await TabloVarMiAsync(dize, SqlTenantMigrationUygulayici.GecmisTablosu));
        Assert.Equal(
            TenantOperationsMigrationAdimlari.IsletmeVeSubeSurumu,
            await TekDegerSorAsync(dize, $"SELECT surum_id FROM tup.{SqlTenantMigrationUygulayici.GecmisTablosu}"));
    }

    [Fact]
    public async Task UygulaAsync_TekrarCagri_IdempotentKalir()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TenantOperationsMigrationAdimlari.Adimlar);

        await uygulayici.UygulaAsync(dize, TenantOperationsMigrationAdimlari.IsletmeVeSubeSurumu);
        await uygulayici.UygulaAsync(dize, TenantOperationsMigrationAdimlari.IsletmeVeSubeSurumu);

        Assert.Equal(
            "1", await TekDegerSorAsync(
                dize, $"SELECT count(*) FROM tup.{SqlTenantMigrationUygulayici.GecmisTablosu}"));
    }

    [Fact]
    public async Task UygulaAsync_GeriSurum_Reddeder()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TenantOperationsMigrationAdimlari.Adimlar);
        await uygulayici.UygulaAsync(dize, TenantOperationsMigrationAdimlari.IsletmeVeSubeSurumu);
        // Worker dusup daha yeni surumun uygulandigi bir DB'de eski hedef tekrar kosulamaz.
        await KomutCalistirAsync(
            dize, $"INSERT INTO tup.{SqlTenantMigrationUygulayici.GecmisTablosu} " +
                  "VALUES ('20261213000000_SonrakiAdim', now())");

        var hata = await Assert.ThrowsAsync<InvalidOperationException>(
            () => uygulayici.UygulaAsync(dize, TenantOperationsMigrationAdimlari.IsletmeVeSubeSurumu));
        Assert.Contains("TENANT_MIG_SURUM_GERI", hata.Message);
    }

    [Fact]
    public async Task UygulaAsync_KatalogDisiHedef_Reddeder()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TenantOperationsMigrationAdimlari.Adimlar);

        var hata = await Assert.ThrowsAsync<InvalidOperationException>(
            () => uygulayici.UygulaAsync(dize, "20260101000000_OlmayanSurum"));
        Assert.Contains("TENANT_MIG_HEDEF_BILINMIYOR", hata.Message);
    }

    [Fact]
    public void Kurucu_GecersizVeyaTekrarliSurum_Reddeder()
    {
        Assert.Throws<ArgumentException>(
            () => new SqlTenantMigrationUygulayici(
                [new TupBayiProje.Moduller.Tenancy.Sozlesmeler.TenantMigrationAdimi("gecersiz-surum", ["SELECT 1"])]));
        Assert.Throws<ArgumentException>(
            () => new SqlTenantMigrationUygulayici(
                [
                    new TupBayiProje.Moduller.Tenancy.Sozlesmeler.TenantMigrationAdimi("20261212000000_Adim", ["SELECT 1"]),
                    new TupBayiProje.Moduller.Tenancy.Sozlesmeler.TenantMigrationAdimi("20261212000000_Adim", ["SELECT 2"]),
                ]));
    }

    [Fact]
    public async Task Baglam_IsletmeVeSube_TupSemasindaKaliciOlur()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TenantOperationsMigrationAdimlari.Adimlar);
        await uygulayici.UygulaAsync(dize, TenantOperationsMigrationAdimlari.IsletmeVeSubeSurumu);
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());

        var isletme = Isletme.Olustur("Deneme Tup Bayii", Simdi);
        isletme.Guncelle("Deneme Tup Bayii", "1234567890", Simdi);
        // char_length sinirla uyum: domain karakter sayar, DB bayt degil — cok baytli
        // Turkce karakterler azami uzunlukta da check kisitindan gecmelidir.
        var sube = Sube.Olustur(isletme.Id, "Merkez Sube", Simdi);
        sube.Pasiflestir(Simdi.AddMinutes(10));

        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.Isletmeler.Add(isletme);
            baglam.Subeler.Add(sube);
            await baglam.SaveChangesAsync();
        }

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        var okunanIsletme = await oku.Isletmeler.AsNoTracking().SingleAsync();
        Assert.Equal(isletme.Id, okunanIsletme.Id);
        Assert.Equal("Deneme Tup Bayii", okunanIsletme.Unvan);
        Assert.Equal("1234567890", okunanIsletme.VergiNumarasi);
        var okunanSube = await oku.Subeler.AsNoTracking().SingleAsync();
        Assert.Equal(sube.Id, okunanSube.Id);
        Assert.Equal("Merkez Sube", okunanSube.Ad);
        Assert.Equal(Simdi.AddMinutes(10), okunanSube.PasiflestirmeZamani);
    }

    [Fact]
    public async Task Baglam_CokBaytliAzamiUzunluk_CheckKisitindanGecer()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TenantOperationsMigrationAdimlari.Adimlar);
        await uygulayici.UygulaAsync(dize, TenantOperationsMigrationAdimlari.IsletmeVeSubeSurumu);
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());

        await using var baglam = BaglamOlustur(dize, tenantBaglami);
        var isletme = Isletme.Olustur(new string('ç', Isletme.UnvanAzamiUzunlugu), Simdi);
        baglam.Isletmeler.Add(isletme);
        baglam.Subeler.Add(Sube.Olustur(isletme.Id, new string('ş', Sube.AdAzamiUzunlugu), Simdi));

        await baglam.SaveChangesAsync();

        Assert.Equal(1, await baglam.Isletmeler.CountAsync());
        Assert.Equal(1, await baglam.Subeler.CountAsync());
    }

    [Fact]
    public async Task Baglam_IkinciIsletme_TekKayitKisitinaTakilir()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TenantOperationsMigrationAdimlari.Adimlar);
        await uygulayici.UygulaAsync(dize, TenantOperationsMigrationAdimlari.IsletmeVeSubeSurumu);
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());

        await using var baglam = BaglamOlustur(dize, tenantBaglami);
        baglam.Isletmeler.Add(Isletme.Olustur("Birinci", Simdi));
        await baglam.SaveChangesAsync();
        baglam.Isletmeler.Add(Isletme.Olustur("Ikinci", Simdi));

        // Tenant basina tek isletme profili: ux_isletme_tek ikinci satiri reddeder.
        await Assert.ThrowsAsync<DbUpdateException>(() => baglam.SaveChangesAsync());
    }

    [Fact]
    public async Task Baglam_AyniAdliIkinciSube_TekilKisitinaTakilir()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TenantOperationsMigrationAdimlari.Adimlar);
        await uygulayici.UygulaAsync(dize, TenantOperationsMigrationAdimlari.IsletmeVeSubeSurumu);
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());

        await using var baglam = BaglamOlustur(dize, tenantBaglami);
        var isletme = Isletme.Olustur("Bayii", Simdi);
        baglam.Isletmeler.Add(isletme);
        baglam.Subeler.Add(Sube.Olustur(isletme.Id, "Merkez", Simdi));
        await baglam.SaveChangesAsync();
        baglam.Subeler.Add(Sube.Olustur(isletme.Id, "Merkez", Simdi));

        await Assert.ThrowsAsync<DbUpdateException>(() => baglam.SaveChangesAsync());
    }

    private static TenantOperationsTenantVeritabaniBaglami BaglamOlustur(
        string baglantiDizesi, TupBayiProje.Moduller.Tenancy.Sozlesmeler.DogrulanmisTenantBaglami tenantBaglami) =>
        new(new DbContextOptionsBuilder<TenantOperationsTenantVeritabaniBaglami>()
            .UseNpgsql(baglantiDizesi)
            .Options,
            tenantBaglami);

    private static async Task<bool> TabloVarMiAsync(string dize, string tablo) =>
        "1" == await TekDegerSorAsync(
            dize,
            "SELECT 1 FROM information_schema.tables " +
            $"WHERE table_schema = '{SqlTenantMigrationUygulayici.SemaAdi}' AND table_name = '{tablo}'");

    private static async Task<string> TekDegerSorAsync(string dize, string sql)
    {
        await using var baglanti = new NpgsqlConnection(dize);
        await baglanti.OpenAsync();
        await using var komut = new NpgsqlCommand(sql, baglanti);
        var deger = await komut.ExecuteScalarAsync();
        return deger?.ToString() ?? string.Empty;
    }

    private static async Task KomutCalistirAsync(string dize, string sql)
    {
        await using var baglanti = new NpgsqlConnection(dize);
        await baglanti.OpenAsync();
        await using var komut = new NpgsqlCommand(sql, baglanti);
        await komut.ExecuteNonQueryAsync();
    }
}
