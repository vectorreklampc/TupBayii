using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Cylinders.Altyapi;

// TBP-107 / ADR-016: Cylinders'in tup semasi DDL adimlari — diger modul
// kataloglariyla ayni kalip; SqlTenantMigrationUygulayici forward-only ve
// idempotent uygular. tup_turu.isletme_id fiziksel FK'si ayni tenant DB
// icindeki tup.isletme'ye isaret eder (moduller arasi tablo FK'si tek
// fiziksel DB'de izinlidir; sahiplik kurali yalniz yazma yetkisini sinirlar).
public static class CylindersMigrationAdimlari
{
    public const string TupTuruSurumu = "20261215100000_TupTuruSema";

    public const string TupTuruBilesikAnahtarSurumu = "20261218070000_TupTuruBilesikAnahtar";

    public const string MusteriTupEmanetiSurumu = "20261218120000_MusteriTupEmanetiSema";

    public const string DegisimKabulSurumu = "20261218180000_TupDegisimKabulSema";

    public static readonly IReadOnlyList<TenantMigrationAdimi> Adimlar =
    [
        // TBP-107 / SOT-CYL-001: tup turu katalogu — marka + kapasite + ad.
        // Canonical hareket turu sozlugu Cylinders.Sozlesmeler.HareketTuru
        // enum'udur; ledger (TBP-109) kayitlari turu varchar olarak tasir.
        new TenantMigrationAdimi(
            TupTuruSurumu,
            [
                "CREATE TABLE IF NOT EXISTS tup.tup_turu (" +
                "id uuid CONSTRAINT pk_tup_turu PRIMARY KEY, " +
                "isletme_id uuid NOT NULL, " +
                "ad varchar(80) NOT NULL, " +
                "marka varchar(60) NOT NULL, " +
                "kapasite_kg numeric(6,2) NOT NULL, " +
                "olusturma_zamani timestamptz NOT NULL, " +
                "guncelleme_zamani timestamptz NOT NULL, " +
                "pasiflestirme_zamani timestamptz, " +
                "CONSTRAINT ck_tup_turu_id_v7 CHECK (uuid_extract_version(id) = 7), " +
                "CONSTRAINT ck_tup_turu_ad " +
                "CHECK (char_length(btrim(ad, E' \t\n\r\f\v')) BETWEEN 1 AND 80), " +
                "CONSTRAINT ck_tup_turu_marka " +
                "CHECK (char_length(btrim(marka, E' \t\n\r\f\v')) BETWEEN 1 AND 60), " +
                "CONSTRAINT ck_tup_turu_kapasite CHECK (kapasite_kg > 0), " +
                "CONSTRAINT ck_tup_turu_pasif " +
                "CHECK (pasiflestirme_zamani IS NULL OR pasiflestirme_zamani >= olusturma_zamani), " +
                "CONSTRAINT fk_tup_turu_isletme FOREIGN KEY (isletme_id) REFERENCES tup.isletme(id))",

                "CREATE INDEX IF NOT EXISTS ix_tup_turu_isletme_id ON tup.tup_turu (isletme_id)",

                // Ayni isletmede iki aktif tup turu ayni adi tasiyamaz;
                // pasif kayit adi serbest birakir (duplicate ad kurali).
                "CREATE UNIQUE INDEX IF NOT EXISTS ux_tup_turu_isletme_ad " +
                "ON tup.tup_turu (isletme_id, ad) WHERE pasiflestirme_zamani IS NULL",
            ]),

        // TBP-109: hareket ve bakiye kayitlari tup turunu (isletme_id, id)
        // bilesik anahtariyla referanslar (depo/urun emsali).
        new TenantMigrationAdimi(
            TupTuruBilesikAnahtarSurumu,
            [
                "CREATE UNIQUE INDEX IF NOT EXISTS ux_tup_turu_isletme_id " +
                "ON tup.tup_turu (isletme_id, id)",
            ]),

        // TBP-111 / SOT-CYL-003: musteri-tup iliskisi ve depozito
        // sorumlulugu. Fiziksel adet burada tutulmaz — Inventory
        // ledger'indan turetilir. Aktif emanet (musteri, tup turu)
        // basina tektir; Kapali kayit degisime kapali ve silinemez.
        new TenantMigrationAdimi(
            MusteriTupEmanetiSurumu,
            [
                "CREATE TABLE IF NOT EXISTS tup.musteri_tup_emaneti (" +
                "id uuid CONSTRAINT pk_emanet PRIMARY KEY, " +
                "isletme_id uuid NOT NULL, " +
                "musteri_id uuid NOT NULL, " +
                "tup_turu_id uuid NOT NULL, " +
                "depozito_birim_tutari numeric(19,4) NOT NULL, " +
                "durum varchar(10) NOT NULL, " +
                "olusturma_zamani timestamptz NOT NULL, " +
                "kapanis_zamani timestamptz, " +
                "CONSTRAINT ck_emanet_id_v7 CHECK (uuid_extract_version(id) = 7), " +
                "CONSTRAINT ck_emanet_durum CHECK (durum IN ('Aktif', 'Kapali')), " +
                "CONSTRAINT ck_emanet_depozito CHECK (depozito_birim_tutari >= 0), " +
                "CONSTRAINT ck_emanet_kapanis CHECK (" +
                "(durum = 'Kapali') = (kapanis_zamani IS NOT NULL) AND " +
                "(kapanis_zamani IS NULL OR kapanis_zamani >= olusturma_zamani)), " +
                "CONSTRAINT fk_emanet_isletme FOREIGN KEY (isletme_id) " +
                "REFERENCES tup.isletme(id), " +
                "CONSTRAINT fk_emanet_musteri FOREIGN KEY (isletme_id, musteri_id) " +
                "REFERENCES tup.musteri (isletme_id, id), " +
                "CONSTRAINT fk_emanet_tup_turu FOREIGN KEY (isletme_id, tup_turu_id) " +
                "REFERENCES tup.tup_turu (isletme_id, id))",

                "CREATE INDEX IF NOT EXISTS ix_emanet_isletme_id " +
                "ON tup.musteri_tup_emaneti (isletme_id)",

                "CREATE INDEX IF NOT EXISTS ix_emanet_musteri " +
                "ON tup.musteri_tup_emaneti (musteri_id)",

                // Ayni musteride ayni tup turu icin tek aktif emanet
                // donemi; Kapali kayitlar yeni donemi engellemez.
                "CREATE UNIQUE INDEX IF NOT EXISTS ux_emanet_aktif " +
                "ON tup.musteri_tup_emaneti (isletme_id, musteri_id, tup_turu_id) " +
                "WHERE durum = 'Aktif'",

                // Kapali emanet degisime kapalidir; kayit silinemez
                // (iliski gecmisi audit butunlugudur).
                "CREATE OR REPLACE FUNCTION tup.emanet_kilit_engelle() " +
                "RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN " +
                "IF TG_OP = 'DELETE' THEN " +
                "RAISE EXCEPTION 'musteri_tup_emaneti kaydi silinemez'; " +
                "END IF; " +
                "IF OLD.durum = 'Kapali' THEN " +
                "RAISE EXCEPTION 'kapali emanet kaydi degistirilemez'; " +
                "END IF; " +
                "RETURN NEW; " +
                "END $$",
                "DROP TRIGGER IF EXISTS trg_emanet_kilit ON tup.musteri_tup_emaneti",
                "CREATE TRIGGER trg_emanet_kilit BEFORE UPDATE OR DELETE " +
                "ON tup.musteri_tup_emaneti FOR EACH ROW " +
                "EXECUTE FUNCTION tup.emanet_kilit_engelle()",
            ]),

        // TBP-112 / SOT-CYL-002: cross-brand degisim kabul listesi —
        // isletme hangi markanin bos tupunu takas kabul ediyor. Aktif
        // kabul (isletme, marka) basina tektir; pasif kayit markayi
        // serbest birakir. Eslesme evaluation'da TupTuru.marka
        // uzerinden yapilir (kapasite esitligi de evaluation kurali).
        new TenantMigrationAdimi(
            DegisimKabulSurumu,
            [
                "CREATE TABLE IF NOT EXISTS tup.tup_degisim_kabul (" +
                "id uuid CONSTRAINT pk_degisim_kabul PRIMARY KEY, " +
                "isletme_id uuid NOT NULL, " +
                "marka varchar(60) NOT NULL, " +
                "olusturma_zamani timestamptz NOT NULL, " +
                "pasiflestirme_zamani timestamptz, " +
                "CONSTRAINT ck_degisim_kabul_id_v7 CHECK (uuid_extract_version(id) = 7), " +
                "CONSTRAINT ck_degisim_kabul_marka " +
                "CHECK (char_length(btrim(marka, E' \t\n\r\f\v')) BETWEEN 1 AND 60), " +
                "CONSTRAINT ck_degisim_kabul_pasif " +
                "CHECK (pasiflestirme_zamani IS NULL OR pasiflestirme_zamani >= olusturma_zamani), " +
                "CONSTRAINT fk_degisim_kabul_isletme FOREIGN KEY (isletme_id) " +
                "REFERENCES tup.isletme(id))",

                "CREATE INDEX IF NOT EXISTS ix_degisim_kabul_isletme_id " +
                "ON tup.tup_degisim_kabul (isletme_id)",

                // Ayni isletmede ayni marka icin tek aktif kabul — harf
                // duyarsiz tekillik (lower(marka)): evaluation da
                // markayi harf duyarsiz eslestirir. Pasif kayit
                // markayi serbest birakir.
                "CREATE UNIQUE INDEX IF NOT EXISTS ux_degisim_kabul_marka " +
                "ON tup.tup_degisim_kabul (isletme_id, lower(marka)) " +
                "WHERE pasiflestirme_zamani IS NULL",
            ]),
    ];
}
