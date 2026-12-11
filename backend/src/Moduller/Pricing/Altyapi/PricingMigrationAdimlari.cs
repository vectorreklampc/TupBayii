using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Pricing.Altyapi;

// TBP-99 / ADR-016: Pricing'in tup semasi DDL adimlari — Tenant Operations ve
// Customers kataloglariyla ayni kalip; SqlTenantMigrationUygulayici forward-only
// ve idempotent uygular. Bilesik FK'ler moduller arasi tablolara fiziksel
// butunluk kurar (sahiplik kurali yalniz yazma yetkisini sinirlar): fiyat kaydi
// ancak ayni isletmeye ait urun/musteriye baglanabilir.
public static class PricingMigrationAdimlari
{
    public const string FiyatSurumu = "20261213120000_FiyatSema";

    public static readonly IReadOnlyList<TenantMigrationAdimi> Adimlar =
    [
        // TBP-99 / SOT-PRI-001: aktif fiyat + fiyat gecmisi (append-only) ve
        // musteri ozel fiyat. ux_urun_isletme_id ve ux_musteri_isletme_id
        // kendi kataloglarinda daha erken surumlerle kurulur; bu adim onlara
        // bilesik FK ile referanslar.
        new TenantMigrationAdimi(
            FiyatSurumu,
            [
                "CREATE TABLE IF NOT EXISTS tup.urun_fiyat_kaydi (" +
                "id uuid CONSTRAINT pk_urun_fiyat_kaydi PRIMARY KEY, " +
                "isletme_id uuid NOT NULL, " +
                "urun_id uuid NOT NULL, " +
                "tutar numeric(19,4) NOT NULL, " +
                "kayit_zamani timestamptz NOT NULL, " +
                "CONSTRAINT ck_fiyat_id_v7 CHECK (uuid_extract_version(id) = 7), " +
                "CONSTRAINT ck_fiyat_tutar CHECK (tutar > 0), " +
                // Bilesik FK: fiyat ancak ayni isletmeye ait urune yazilabilir.
                "CONSTRAINT fk_fiyat_urun FOREIGN KEY (isletme_id, urun_id) " +
                "REFERENCES tup.urun (isletme_id, id))",

                // Aktif fiyat = isletme+urun icin en son kayit (siralamali indeks).
                "CREATE INDEX IF NOT EXISTS ix_fiyat_urun_zaman " +
                "ON tup.urun_fiyat_kaydi (isletme_id, urun_id, kayit_zamani DESC)",

                "CREATE TABLE IF NOT EXISTS tup.musteri_ozel_fiyat_kaydi (" +
                "id uuid CONSTRAINT pk_musteri_ozel_fiyat_kaydi PRIMARY KEY, " +
                "isletme_id uuid NOT NULL, " +
                "musteri_id uuid NOT NULL, " +
                "urun_id uuid NOT NULL, " +
                "tutar numeric(19,4) NOT NULL, " +
                "kayit_zamani timestamptz NOT NULL, " +
                "CONSTRAINT ck_ozel_fiyat_id_v7 CHECK (uuid_extract_version(id) = 7), " +
                "CONSTRAINT ck_ozel_fiyat_tutar CHECK (tutar > 0), " +
                "CONSTRAINT fk_ozel_musteri FOREIGN KEY (isletme_id, musteri_id) " +
                "REFERENCES tup.musteri (isletme_id, id), " +
                "CONSTRAINT fk_ozel_urun FOREIGN KEY (isletme_id, urun_id) " +
                "REFERENCES tup.urun (isletme_id, id))",

                // Ozel fiyat cozumu: isletme+musteri+urun icin en son kayit.
                "CREATE INDEX IF NOT EXISTS ix_ozel_fiyat_zaman " +
                "ON tup.musteri_ozel_fiyat_kaydi (isletme_id, musteri_id, urun_id, kayit_zamani DESC)",

                // Append-only gecmis kurali veri katmaninda zorlanir: fiyat
                // kayitlari UPDATE/DELETE edilemez; duzeltme yeni kayitla
                // yapilir (INV-FIN-002'nin fiyat gecmisi karsiligi).
                "CREATE OR REPLACE FUNCTION tup.append_only_engelle() RETURNS trigger " +
                "LANGUAGE plpgsql AS $$ BEGIN " +
                "RAISE EXCEPTION '% append-only: UPDATE/DELETE engellendi', TG_TABLE_NAME; " +
                "END $$",

                "DROP TRIGGER IF EXISTS trg_urun_fiyat_append_only ON tup.urun_fiyat_kaydi",
                "CREATE TRIGGER trg_urun_fiyat_append_only BEFORE UPDATE OR DELETE " +
                "ON tup.urun_fiyat_kaydi FOR EACH ROW EXECUTE FUNCTION tup.append_only_engelle()",
                "DROP TRIGGER IF EXISTS trg_urun_fiyat_truncate ON tup.urun_fiyat_kaydi",
                "CREATE TRIGGER trg_urun_fiyat_truncate BEFORE TRUNCATE " +
                "ON tup.urun_fiyat_kaydi FOR EACH STATEMENT EXECUTE FUNCTION tup.append_only_engelle()",

                "DROP TRIGGER IF EXISTS trg_ozel_fiyat_append_only ON tup.musteri_ozel_fiyat_kaydi",
                "CREATE TRIGGER trg_ozel_fiyat_append_only BEFORE UPDATE OR DELETE " +
                "ON tup.musteri_ozel_fiyat_kaydi FOR EACH ROW EXECUTE FUNCTION tup.append_only_engelle()",
                "DROP TRIGGER IF EXISTS trg_ozel_fiyat_truncate ON tup.musteri_ozel_fiyat_kaydi",
                "CREATE TRIGGER trg_ozel_fiyat_truncate BEFORE TRUNCATE " +
                "ON tup.musteri_ozel_fiyat_kaydi FOR EACH STATEMENT EXECUTE FUNCTION tup.append_only_engelle()",
            ]),
    ];
}
