using Npgsql;

namespace TupBayiProje.Moduller.Tenancy.Altyapi;

// TBP-187 / INV-TEN-003: tenant runtime rolunun en az yetkili kurulumu. Rol adi ve
// veritabani adi dogrulanmis metadata'dan gelir; ikisi de ^[a-z_][a-z0-9_]*$ kisitli
// oldugundan double-quote ile interpolasyon guvenlidir. Parola yalniz parametre olarak
// gider; komut metnine ve log'a tasinmaz. Tum adimlar idempotenttir: crash-retry'da
// ikinci rol, artik grant veya sahipsiz secret kalmaz.
internal static class TenantRuntimeRolKurucu
{
    public static async Task KurAsync(
        string yonetimBaglantiDizesi,
        string veritabaniAdi,
        string rolAdi,
        string parola,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(yonetimBaglantiDizesi);
        ArgumentException.ThrowIfNullOrWhiteSpace(veritabaniAdi);
        ArgumentException.ThrowIfNullOrWhiteSpace(rolAdi);
        ArgumentException.ThrowIfNullOrWhiteSpace(parola);

        var yonetimKullanici = new NpgsqlConnectionStringBuilder(yonetimBaglantiDizesi).Username
            ?? throw new ArgumentException("Yonetim baglantisi kullanici adi tasimali.", nameof(yonetimBaglantiDizesi));
        var yonetimRol = yonetimKullanici.Replace("\"", "\"\"");

        // Rol ve veritabani grant'i cluster genelindedir; herhangi bir veritabanindan kosulabilir.
        await using (var yonetim = new NpgsqlConnection(
            new NpgsqlConnectionStringBuilder(yonetimBaglantiDizesi) { Database = "postgres" }.ConnectionString))
        {
            await yonetim.OpenAsync(cancellationToken).ConfigureAwait(false);

            // INV-TEN-003: ayni isimde rol baska tenant'in veritabanina CONNECT'li ise
            // bu rol paylasilmis demektir; parolasini ezmek veya bu DB'ye de grant vermek
            // cross-tenant erisim uretir — kurulumu tamamen reddet. Rol hicbir DB'ye
            // CONNECT'li degilse yarim kalmis kendi kurulumumuzdur, devam edilir.
            await using (var sahiplik = new NpgsqlCommand(
                $"""
                SELECT CASE WHEN EXISTS (SELECT 1 FROM pg_roles WHERE rolname = '{rolAdi}')
                    THEN (SELECT count(*)
                          FROM pg_database db, aclexplode(db.datacl) acl
                          WHERE acl.grantee = (SELECT oid FROM pg_roles WHERE rolname = '{rolAdi}')
                            AND acl.privilege_type = 'CONNECT'
                            AND db.datname <> '{veritabaniAdi}')
                    ELSE 0 END
                """,
                yonetim))
            {
                var baskaDbSayisi = (long)(await sahiplik.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;
                if (baskaDbSayisi > 0)
                {
                    throw new InvalidOperationException(
                        $"PRV_ROL_CAKISMASI: '{rolAdi}' rolu baska veritabanina CONNECT yetkili; tenant rol paylasimi reddedildi.");
                }
            }

            await using var rolKomutu = new NpgsqlCommand(
                $"""
                DO $$
                BEGIN
                    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = '{rolAdi}') THEN
                        CREATE ROLE "{rolAdi}" LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS;
                    END IF;
                END
                $$;
                REVOKE CONNECT ON DATABASE "{veritabaniAdi}" FROM PUBLIC;
                GRANT CONNECT ON DATABASE "{veritabaniAdi}" TO "{rolAdi}";
                """,
                yonetim);
            await rolKomutu.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);

            // ALTER ROLE DDL'dir, protokol parametresi baglamaz; parola literal olarak
            // tek tirnak kacisiyla gomulur. Deger log'a veya hata ciktisina yazilmaz.
            await using var parolaKomutu = new NpgsqlCommand(
                $"ALTER ROLE \"{rolAdi}\" PASSWORD '{parola.Replace("'", "''")}'", yonetim);
            await parolaKomutu.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        // Sema ve tablo yetkileri tenant veritabaninin icinde kosulur. Default privileges
        // yonetim rolune baglanir: migration'i uygulayan rol neyse, ileride actigi
        // tablolar ve fonksiyonlar da runtime rolune otomatik acilir.
        await using var tenant = new NpgsqlConnection(
            new NpgsqlConnectionStringBuilder(yonetimBaglantiDizesi) { Database = veritabaniAdi }.ConnectionString);
        await tenant.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var yetki = new NpgsqlCommand(
            $"""
            GRANT USAGE ON SCHEMA {TenantVeritabaniBootstrapper.TenantSemaAdi} TO "{rolAdi}";
            GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA {TenantVeritabaniBootstrapper.TenantSemaAdi} TO "{rolAdi}";
            GRANT EXECUTE ON ALL ROUTINES IN SCHEMA {TenantVeritabaniBootstrapper.TenantSemaAdi} TO "{rolAdi}";
            ALTER DEFAULT PRIVILEGES FOR ROLE "{yonetimRol}" IN SCHEMA {TenantVeritabaniBootstrapper.TenantSemaAdi}
                GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO "{rolAdi}";
            ALTER DEFAULT PRIVILEGES FOR ROLE "{yonetimRol}" IN SCHEMA {TenantVeritabaniBootstrapper.TenantSemaAdi}
                GRANT EXECUTE ON FUNCTIONS TO "{rolAdi}";
            """,
            tenant);
        await yetki.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }
}
