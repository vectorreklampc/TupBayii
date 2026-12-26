using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Notifications.Altyapi;

// TBP-185 (2/2) / SOT-NOT-001: bildirim kaydi, durable tuketim claim'i ve
// durum gecmisi. Tum tablolar tup semasindadir; isletme referansi mantiksal
// (FK kurulmaz — olay tablolari emsali). Dedup anahtari ux_bildirim_dedup
// atomik claim'dir; tuketim PK'i (message_id) ikinci claim'i engeller.
public static class NotificationsMigrationAdimlari
{
    public const string BildirimAltyapisiSurumu = "20261231120000_BildirimAltyapisi";

    public static IReadOnlyList<TenantMigrationAdimi> Adimlar { get; } =
    [
        new TenantMigrationAdimi(
            BildirimAltyapisiSurumu,
            [
                "CREATE TABLE IF NOT EXISTS tup.bildirim (" +
                "id uuid CONSTRAINT pk_bildirim PRIMARY KEY, " +
                "isletme_id uuid NOT NULL, " +
                "alici_kimligi uuid NOT NULL, " +
                "kanal varchar(20) NOT NULL, " +
                "kaynak_olay_id uuid NOT NULL, " +
                "olay_adi varchar(80) NOT NULL, " +
                "baslik varchar(200) NOT NULL, " +
                "govde varchar(500) NOT NULL, " +
                "hedef varchar(300) NOT NULL, " +
                "durum varchar(12) NOT NULL, " +
                "kullanici_durumu varchar(14) NOT NULL, " +
                "olusturma_zamani timestamptz NOT NULL, " +
                "guncelleme_zamani timestamptz NOT NULL, " +
                "CONSTRAINT ck_bildirim_id_v7 CHECK (uuid_extract_version(id) = 7), " +
                "CONSTRAINT ck_bildirim_durum CHECK " +
                "(durum IN ('Planlandi', 'Gonderiliyor', 'Iletildi', 'Susturuldu', 'Karantina')), " +
                "CONSTRAINT ck_bildirim_kullanici_durumu CHECK " +
                "(kullanici_durumu IN ('Okunmadi', 'Okundu', 'AksiyonAlindi')), " +
                "CONSTRAINT ck_bildirim_kanal CHECK (kanal = 'UYGULAMA_ICI'), " +
                "CONSTRAINT ux_bildirim_dedup " +
                "UNIQUE (kaynak_olay_id, alici_kimligi, kanal))",

                "CREATE INDEX IF NOT EXISTS ix_bildirim_isletme " +
                "ON tup.bildirim (isletme_id, id)",

                "CREATE TABLE IF NOT EXISTS tup.bildirim_tuketim (" +
                "message_id uuid CONSTRAINT pk_bildirim_tuketim PRIMARY KEY, " +
                "kaynak_tablo varchar(40) NOT NULL, " +
                "durum varchar(10) NOT NULL, " +
                "deneme_sayisi integer NOT NULL, " +
                "kilit_zamani timestamptz NOT NULL, " +
                "son_hata varchar(200), " +
                "olusturma_zamani timestamptz NOT NULL, " +
                "guncelleme_zamani timestamptz NOT NULL, " +
                "CONSTRAINT ck_bildirim_tuketim_durum CHECK " +
                "(durum IN ('Isleniyor', 'Islendi', 'Karantina')), " +
                "CONSTRAINT ck_bildirim_tuketim_kaynak CHECK " +
                "(kaynak_tablo IN ('teslimat_olay', 'gun_sonu_olay')), " +
                "CONSTRAINT ck_bildirim_tuketim_deneme CHECK (deneme_sayisi >= 1))",

                "CREATE INDEX IF NOT EXISTS ix_bildirim_tuketim_durum " +
                "ON tup.bildirim_tuketim (durum, kilit_zamani)",

                "CREATE TABLE IF NOT EXISTS tup.bildirim_durum_gecmisi (" +
                "id uuid CONSTRAINT pk_bildirim_durum_gecmisi PRIMARY KEY, " +
                "bildirim_id uuid NOT NULL, " +
                "alan varchar(20) NOT NULL, " +
                "onceki varchar(14) NOT NULL, " +
                "sonraki varchar(14) NOT NULL, " +
                "zaman timestamptz NOT NULL, " +
                "CONSTRAINT ck_bildirim_gecmis_id_v7 CHECK (uuid_extract_version(id) = 7), " +
                "CONSTRAINT fk_bildirim_gecmis_bildirim FOREIGN KEY (bildirim_id) " +
                "REFERENCES tup.bildirim (id))",

                "CREATE INDEX IF NOT EXISTS ix_bildirim_gecmis_bildirim " +
                "ON tup.bildirim_durum_gecmisi (bildirim_id)",

                "DROP TRIGGER IF EXISTS trg_bildirim_gecmis_append_only ON tup.bildirim_durum_gecmisi",

                "CREATE TRIGGER trg_bildirim_gecmis_append_only BEFORE UPDATE OR DELETE " +
                "ON tup.bildirim_durum_gecmisi FOR EACH ROW EXECUTE FUNCTION tup.append_only_engelle()",

                "DROP TRIGGER IF EXISTS trg_bildirim_gecmis_truncate ON tup.bildirim_durum_gecmisi",

                "CREATE TRIGGER trg_bildirim_gecmis_truncate BEFORE TRUNCATE " +
                "ON tup.bildirim_durum_gecmisi FOR EACH STATEMENT EXECUTE FUNCTION tup.append_only_engelle()",
            ]),
    ];
}
