using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Sync.Altyapi;

// TBP-158 / SOT-SYN-001 / ADR-008: Sync'in tup semasi DDL adimlari —
// diger modul kataloglariyla ayni kalip; SqlTenantMigrationUygulayici
// forward-only ve idempotent uygular. tup.append_only_engelle()
// fonksiyonu Pricing'in 20261213120000_FiyatSema adimiyla kurulur;
// bu adim ondan sonradir (surum id'leri sirali uygulanir).
public static class SyncMigrationAdimlari
{
    public const string SenkronSurumu = "20261230080000_SenkronSema";

    public const string CozumSurumu = "20261230090000_SenkronCozumSlot";

    public static readonly IReadOnlyList<TenantMigrationAdimi> Adimlar =
    [
        // Sozlesme §2/§4/§5: islenen-komut defteri (komutId + idempotencyKey
        // dedupe otoritesi), cihaz sira sayaci, cihaz kaydi ve append-only
        // sira-bosluk izi. senkron_komut senkron_sira_boslugu ile birlikte
        // append-only'dir — terminal karar sonradan degistirilemez.
        new TenantMigrationAdimi(
            SenkronSurumu,
            [
                "CREATE TABLE IF NOT EXISTS tup.senkron_komut (" +
                "komut_id uuid CONSTRAINT pk_senkron_komut PRIMARY KEY, " +
                "idempotency_key varchar(128) NOT NULL, " +
                "payload_json jsonb NOT NULL, " +
                "payload_hash varchar(64) NOT NULL, " +
                "actor_kullanici_id uuid NOT NULL, " +
                "cihaz_id uuid NOT NULL, " +
                "cihaz_sirasi bigint NOT NULL, " +
                "komut_tipi varchar(40) NOT NULL, " +
                "zarf_revizyonu integer NOT NULL, " +
                "durum varchar(16) NOT NULL, " +
                "terminal_kod varchar(32) NULL, " +
                "kabul_zamani timestamptz NOT NULL, " +
                "onceki_komut_id uuid NULL, " +
                "CONSTRAINT ck_senkom_id_v7 CHECK (uuid_extract_version(komut_id) = 7), " +
                "CONSTRAINT ck_senkom_sira CHECK (cihaz_sirasi > 0), " +
                "CONSTRAINT ck_senkom_durum CHECK (durum IN ('KabulEdildi', 'Rejected', 'Conflicted')), " +
                "CONSTRAINT uq_senkom_idem UNIQUE (idempotency_key))",
                "CREATE INDEX IF NOT EXISTS ix_senkom_cihaz " +
                "ON tup.senkron_komut (cihaz_id, cihaz_sirasi)",
                // §5 tek-tuketim invariant'i: kabul edilmis komut basina
                // (cihaz, sira) tek satir; ret kayitlari ayni sirayi
                // tasiyabildiginden kisit filtered'dir.
                "CREATE UNIQUE INDEX IF NOT EXISTS uq_senkom_cihaz_sira " +
                "ON tup.senkron_komut (cihaz_id, cihaz_sirasi) " +
                "WHERE durum = 'KabulEdildi'",
                "DROP TRIGGER IF EXISTS trg_senkom_append_only ON tup.senkron_komut",
                "CREATE TRIGGER trg_senkom_append_only BEFORE UPDATE OR DELETE " +
                "ON tup.senkron_komut FOR EACH ROW EXECUTE FUNCTION tup.append_only_engelle()",
                "DROP TRIGGER IF EXISTS trg_senkom_truncate ON tup.senkron_komut",
                "CREATE TRIGGER trg_senkom_truncate BEFORE TRUNCATE " +
                "ON tup.senkron_komut FOR EACH STATEMENT EXECUTE FUNCTION tup.append_only_engelle()",

                "CREATE TABLE IF NOT EXISTS tup.senkron_cihaz_durum (" +
                "cihaz_id uuid CONSTRAINT pk_senkron_cihaz_durum PRIMARY KEY, " +
                "son_islenen_sira bigint NOT NULL, " +
                "guncelleme_zamani timestamptz NOT NULL, " +
                "CONSTRAINT ck_sencd_sira CHECK (son_islenen_sira >= 0))",

                "CREATE TABLE IF NOT EXISTS tup.senkron_cihaz (" +
                "cihaz_id uuid CONSTRAINT pk_senkron_cihaz PRIMARY KEY, " +
                "aktif boolean NOT NULL, " +
                "kayit_zamani timestamptz NOT NULL)",

                "CREATE TABLE IF NOT EXISTS tup.senkron_sira_boslugu (" +
                "id uuid CONSTRAINT pk_senkron_sira_boslugu PRIMARY KEY, " +
                "cihaz_id uuid NOT NULL, " +
                "komut_id uuid NOT NULL, " +
                "beklenen_sira bigint NOT NULL, " +
                "gelen_sira bigint NOT NULL, " +
                "kayit_zamani timestamptz NOT NULL, " +
                "CONSTRAINT ck_sensb_id_v7 CHECK (uuid_extract_version(id) = 7))",
                "CREATE INDEX IF NOT EXISTS ix_sensb_cihaz " +
                "ON tup.senkron_sira_boslugu (cihaz_id, kayit_zamani)",
                "DROP TRIGGER IF EXISTS trg_sensb_append_only ON tup.senkron_sira_boslugu",
                "CREATE TRIGGER trg_sensb_append_only BEFORE UPDATE OR DELETE " +
                "ON tup.senkron_sira_boslugu FOR EACH ROW EXECUTE FUNCTION tup.append_only_engelle()",
                "DROP TRIGGER IF EXISTS trg_sensb_truncate ON tup.senkron_sira_boslugu",
                "CREATE TRIGGER trg_sensb_truncate BEFORE TRUNCATE " +
                "ON tup.senkron_sira_boslugu FOR EACH STATEMENT EXECUTE FUNCTION tup.append_only_engelle()",
            ]),

        // TBP-160 / §4-§5: Conflicted komut da sira slot'unu tuketir —
        // tek-tuketim kisiti KabulEdildi + Conflicted'i kapsar (ret
        // kayitlari hala ayni sirayi tasiyabilir). Index varsa dusurulup
        // yeni predicate ile yeniden kurulur.
        new TenantMigrationAdimi(
            CozumSurumu,
            [
                "DROP INDEX IF EXISTS tup.uq_senkom_cihaz_sira",
                "CREATE UNIQUE INDEX uq_senkom_cihaz_sira " +
                "ON tup.senkron_komut (cihaz_id, cihaz_sirasi) " +
                "WHERE durum IN ('KabulEdildi', 'Conflicted')",
            ]),
    ];
}
