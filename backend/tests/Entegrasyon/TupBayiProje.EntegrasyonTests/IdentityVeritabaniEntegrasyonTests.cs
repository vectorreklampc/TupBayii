using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using TupBayiProje.Moduller.Identity.Domain;
using Xunit;

namespace TupBayiProje.EntegrasyonTests;

// TBP-249 + TBP-77: Identity kullanici/oturum ve operator/oturum semasi gercek PostgreSQL'de fail-closed kisitlarla kurulur.
[Collection(PostgreSqlKoleksiyonu.Ad)]
public sealed class IdentityVeritabaniEntegrasyonTests(PostgreSqlKonteyneri postgreSql)
{
    private const string Parola = "dogru-at-pil-zimba";
    private const string GecerliBicim = "pbkdf2-sha512$210000$AAAA$AAAA";
    private static readonly DateTimeOffset Simdi = new(2026, 10, 11, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Migration_UpDownUp_TenancyIleAyniSemadaAyriGecmisleKurulur()
    {
        var baglantiDizesi = await postgreSql.BosVeritabaniOlusturAsync();
        await using var tenancy = PostgreSqlKonteyneri.BaglamOlustur(baglantiDizesi);
        await using var identity = PostgreSqlKonteyneri.IdentityBaglamiOlustur(baglantiDizesi);
        await tenancy.Database.MigrateAsync();
        var migrator = identity.GetService<IMigrator>();

        await migrator.MigrateAsync();
        Assert.Equal(4, await IdentityTabloSayisiAsync(baglantiDizesi));
        Assert.Equal(4L, await SkalerAsync<long>(baglantiDizesi, "SELECT count(*) FROM master.\"__IdentityEFMigrationsHistory\""));

        await migrator.MigrateAsync(Migration.InitialDatabase);
        Assert.Equal(0, await IdentityTabloSayisiAsync(baglantiDizesi));
        Assert.Equal(1L, await SkalerAsync<long>(
            baglantiDizesi,
            "SELECT count(*) FROM pg_catalog.pg_tables WHERE schemaname = 'master' AND tablename = 'tenant'"));

        await migrator.MigrateAsync();
        Assert.Equal(4, await IdentityTabloSayisiAsync(baglantiDizesi));
    }

    [Fact]
    public async Task Kayit_TenantBagiVeOturumIptaliKalicidir_DuzParolaVeBelirtecSaklanmaz()
    {
        var baglantiDizesi = await GocUygulanmisVeritabaniAsync();
        var tenantId = Guid.CreateVersion7();
        var kullanici = Kullanici.Olustur(tenantId, "Bayi.Yonetici", Parola);
        var (oturum, belirtec) = KullaniciOturumu.Baslat(kullanici.Id, Simdi, TimeSpan.FromHours(8));

        await using (var yazma = PostgreSqlKonteyneri.IdentityBaglamiOlustur(baglantiDizesi))
        {
            yazma.Add(kullanici);
            yazma.Add(oturum);
            await yazma.SaveChangesAsync();
        }

        await using (var iptal = PostgreSqlKonteyneri.IdentityBaglamiOlustur(baglantiDizesi))
        {
            var ozet = KullaniciOturumu.BelirtecOzetiHesapla(belirtec);
            var bulunan = await iptal.Set<KullaniciOturumu>().SingleAsync(o => o.BelirtecOzeti == ozet);
            Assert.True(bulunan.GecerliMi(Simdi));
            bulunan.IptalEt(Simdi.AddMinutes(1));
            await iptal.SaveChangesAsync();
        }

        await using var okuma = PostgreSqlKonteyneri.IdentityBaglamiOlustur(baglantiDizesi);
        var okunan = await okuma.Set<Kullanici>().SingleAsync(k => k.KullaniciAdi == "bayi.yonetici");
        Assert.Equal(tenantId, okunan.TenantId);
        Assert.True(okunan.ParolaDogrula(Parola));
        var okunanOturum = await okuma.Set<KullaniciOturumu>().SingleAsync();
        Assert.False(okunanOturum.GecerliMi(Simdi.AddMinutes(2)));
        Assert.Equal(Simdi.AddMinutes(1), okunanOturum.IptalZamani);

        // Sema genelinde hicbir metin/bytea kolonunda duz parola veya belirtec bulunmaz.
        const string sizintiSorgusu = """
            SELECT count(*) FROM master.kullanici k
            LEFT JOIN master.kullanici_oturumu o ON o.kullanici_id = k.id
            WHERE concat_ws('|', k.kullanici_adi, k.parola_ozeti, encode(o.belirtec_ozeti, 'escape')) LIKE '%' || $1 || '%'
            """;
        Assert.Equal(0L, await SkalerAsync<long>(baglantiDizesi, sizintiSorgusu, Parola));
        Assert.Equal(0L, await SkalerAsync<long>(baglantiDizesi, sizintiSorgusu, belirtec));
    }

    [Fact]
    public async Task Kayit_KullaniciAdiKureselTekildir()
    {
        var baglantiDizesi = await GocUygulanmisVeritabaniAsync();
        await KullaniciEkleAsync(baglantiDizesi, "bayi");

        await using var ikinci = PostgreSqlKonteyneri.IdentityBaglamiOlustur(baglantiDizesi);
        ikinci.Add(Kullanici.Olustur(Guid.CreateVersion7(), "BAYI", Parola));

        var hata = await Assert.ThrowsAsync<DbUpdateException>(() => ikinci.SaveChangesAsync());
        var pg = Assert.IsType<PostgresException>(hata.InnerException);
        Assert.Equal(PostgresErrorCodes.UniqueViolation, pg.SqlState);
        Assert.Equal("ux_kullanici_kullanici_adi", pg.ConstraintName);
    }

    [Theory]
    [InlineData("bayi", "duz-parola-metni-123", "ck_kullanici_parola_ozeti")]
    [InlineData("bayi", "pbkdf2-sha512$210000$AAAA", "ck_kullanici_parola_ozeti")]
    [InlineData("Bayi", GecerliBicim, "ck_kullanici_kullanici_adi")]
    [InlineData("ab", GecerliBicim, "ck_kullanici_kullanici_adi")]
    public async Task Kisit_DuzParolaVeGecersizKullaniciAdiniReddeder(string kullaniciAdi, string parolaOzeti, string kisit)
    {
        var baglantiDizesi = await GocUygulanmisVeritabaniAsync();

        var hata = await Assert.ThrowsAsync<PostgresException>(() => KomutCalistirAsync(
            baglantiDizesi,
            "INSERT INTO master.kullanici (id, tenant_id, kullanici_adi, parola_ozeti) VALUES ($1, $2, $3, $4)",
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            kullaniciAdi,
            parolaOzeti));

        Assert.Equal(PostgresErrorCodes.CheckViolation, hata.SqlState);
        Assert.Equal(kisit, hata.ConstraintName);
    }

    [Theory]
    [InlineData(16, 8, null, "ck_kullanici_oturumu_belirtec_ozeti")]
    [InlineData(32, 0, null, "ck_kullanici_oturumu_sure")]
    [InlineData(32, 8, -1, "ck_kullanici_oturumu_iptal")]
    public async Task Kisit_GecersizOturumuReddeder(int ozetUzunlugu, int saat, int? iptalDakika, string kisit)
    {
        var baglantiDizesi = await GocUygulanmisVeritabaniAsync();
        var kullanici = await KullaniciEkleAsync(baglantiDizesi, "bayi");

        var hata = await Assert.ThrowsAsync<PostgresException>(() => OturumEkleAsync(
            baglantiDizesi,
            kullanici.Id,
            new byte[ozetUzunlugu],
            Simdi.AddHours(saat),
            iptalDakika is null ? null : Simdi.AddMinutes(iptalDakika.Value)));

        Assert.Equal(PostgresErrorCodes.CheckViolation, hata.SqlState);
        Assert.Equal(kisit, hata.ConstraintName);
    }

    [Fact]
    public async Task Fk_BilinmeyenKullaniciOturumunuVeOturumluKullaniciSilinmesiniReddeder()
    {
        var baglantiDizesi = await GocUygulanmisVeritabaniAsync();
        var kullanici = await KullaniciEkleAsync(baglantiDizesi, "bayi");
        await OturumEkleAsync(baglantiDizesi, kullanici.Id, new byte[32], Simdi.AddHours(8), null);

        var bilinmeyen = await Assert.ThrowsAsync<PostgresException>(() =>
            OturumEkleAsync(baglantiDizesi, Guid.CreateVersion7(), Enumerable.Repeat((byte)1, 32).ToArray(), Simdi.AddHours(8), null));
        var silme = await Assert.ThrowsAsync<PostgresException>(() =>
            KomutCalistirAsync(baglantiDizesi, "DELETE FROM master.kullanici WHERE id = $1", kullanici.Id));

        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, bilinmeyen.SqlState);
        Assert.Equal(PostgresErrorCodes.RestrictViolation, silme.SqlState);
        Assert.Equal("fk_kullanici_oturumu_kullanici", silme.ConstraintName);
    }

    [Fact]
    public async Task Kisit_AyniBelirtecOzetiIkinciOturumdaReddedilir()
    {
        var baglantiDizesi = await GocUygulanmisVeritabaniAsync();
        var kullanici = await KullaniciEkleAsync(baglantiDizesi, "bayi");
        await OturumEkleAsync(baglantiDizesi, kullanici.Id, new byte[32], Simdi.AddHours(8), null);

        var hata = await Assert.ThrowsAsync<PostgresException>(() =>
            OturumEkleAsync(baglantiDizesi, kullanici.Id, new byte[32], Simdi.AddHours(8), null));

        Assert.Equal(PostgresErrorCodes.UniqueViolation, hata.SqlState);
        Assert.Equal("ux_kullanici_oturumu_belirtec_ozeti", hata.ConstraintName);
    }

    private async Task<string> GocUygulanmisVeritabaniAsync()
    {
        var baglantiDizesi = await postgreSql.BosVeritabaniOlusturAsync();
        await using var identity = PostgreSqlKonteyneri.IdentityBaglamiOlustur(baglantiDizesi);
        await identity.Database.MigrateAsync();
        return baglantiDizesi;
    }

    private static async Task<Kullanici> KullaniciEkleAsync(string baglantiDizesi, string kullaniciAdi)
    {
        var kullanici = Kullanici.Olustur(Guid.CreateVersion7(), kullaniciAdi, Parola);
        await using var baglam = PostgreSqlKonteyneri.IdentityBaglamiOlustur(baglantiDizesi);
        baglam.Add(kullanici);
        await baglam.SaveChangesAsync();
        return kullanici;
    }

    private static Task OturumEkleAsync(
        string baglantiDizesi, Guid kullaniciId, byte[] ozet, DateTimeOffset sonaErme, DateTimeOffset? iptal) =>
        KomutCalistirAsync(
            baglantiDizesi,
            "INSERT INTO master.kullanici_oturumu " +
            "(id, kullanici_id, belirtec_ozeti, baslangic_zamani, sona_erme_zamani, iptal_zamani) " +
            "VALUES ($1, $2, $3, $4, $5, $6)",
            Guid.CreateVersion7(),
            kullaniciId,
            ozet,
            Simdi,
            sonaErme,
            iptal);

    private static Task<long> IdentityTabloSayisiAsync(string baglantiDizesi) =>
        SkalerAsync<long>(
            baglantiDizesi,
            "SELECT count(*) FROM pg_catalog.pg_tables WHERE schemaname = 'master' " +
            "AND tablename IN ('kullanici', 'kullanici_oturumu', 'saas_operatoru', 'saas_operatoru_oturumu')");

    private static async Task<T> SkalerAsync<T>(string baglantiDizesi, string sql, params object?[] parametreler)
    {
        await using var baglanti = new NpgsqlConnection(baglantiDizesi);
        await baglanti.OpenAsync();
        await using var komut = KomutOlustur(baglanti, sql, parametreler);
        return (T)(await komut.ExecuteScalarAsync())!;
    }

    private static async Task KomutCalistirAsync(string baglantiDizesi, string sql, params object?[] parametreler)
    {
        await using var baglanti = new NpgsqlConnection(baglantiDizesi);
        await baglanti.OpenAsync();
        await using var komut = KomutOlustur(baglanti, sql, parametreler);
        await komut.ExecuteNonQueryAsync();
    }

    private static NpgsqlCommand KomutOlustur(NpgsqlConnection baglanti, string sql, object?[] parametreler)
    {
        var komut = new NpgsqlCommand(sql, baglanti);
        foreach (var parametre in parametreler)
        {
            komut.Parameters.Add(new NpgsqlParameter { Value = parametre ?? DBNull.Value });
        }

        return komut;
    }
}
