using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.TenantOperations.Altyapi;

// TBP-86 / ADR-016: Tenant Operations'in tup semasi DDL adimlari. SqlTenantMigrationUygulayici
// bu katalogu forward-only ve idempotent uygular; her komut IF NOT EXISTS ile tekrar guvenlidir.
// isletme.tek_kayit sabit sutunu tenant basina tek isletme kaydini DB seviyesinde zorlar —
// EF modelinde alan karsiligi yoktur, varsayilan deger insert'leri kirilmaz.
public static class TenantOperationsMigrationAdimlari
{
    public const string IsletmeVeSubeSurumu = "20261212000000_IsletmeVeSubeIlkSema";

    public static readonly IReadOnlyList<TenantMigrationAdimi> Adimlar =
    [
        new TenantMigrationAdimi(
            IsletmeVeSubeSurumu,
            [
                "CREATE TABLE IF NOT EXISTS tup.isletme (" +
                "id uuid PRIMARY KEY, " +
                "tek_kayit boolean NOT NULL DEFAULT true, " +
                "unvan varchar(200) NOT NULL, " +
                "vergi_numarasi varchar(32), " +
                "olusturma_zamani timestamptz NOT NULL, " +
                "guncelleme_zamani timestamptz NOT NULL, " +
                "CONSTRAINT ck_isletme_id_v7 CHECK (uuid_extract_version(id) = 7), " +
                "CONSTRAINT ck_isletme_unvan CHECK (octet_length(btrim(unvan)) BETWEEN 1 AND 200), " +
                "CONSTRAINT ck_isletme_tek CHECK (tek_kayit))",

                "CREATE UNIQUE INDEX IF NOT EXISTS ux_isletme_tek ON tup.isletme (tek_kayit)",

                "CREATE TABLE IF NOT EXISTS tup.sube (" +
                "id uuid PRIMARY KEY, " +
                "isletme_id uuid NOT NULL, " +
                "ad varchar(120) NOT NULL, " +
                "olusturma_zamani timestamptz NOT NULL, " +
                "guncelleme_zamani timestamptz NOT NULL, " +
                "pasiflestirme_zamani timestamptz, " +
                "CONSTRAINT ck_sube_id_v7 CHECK (uuid_extract_version(id) = 7), " +
                "CONSTRAINT ck_sube_ad CHECK (octet_length(btrim(ad)) BETWEEN 1 AND 120), " +
                "CONSTRAINT ck_sube_pasif " +
                "CHECK (pasiflestirme_zamani IS NULL OR pasiflestirme_zamani >= olusturma_zamani))",

                "CREATE UNIQUE INDEX IF NOT EXISTS ux_sube_isletme_ad ON tup.sube (isletme_id, ad)",

                "CREATE INDEX IF NOT EXISTS ix_sube_isletme_id ON tup.sube (isletme_id)",
            ]),
    ];
}
