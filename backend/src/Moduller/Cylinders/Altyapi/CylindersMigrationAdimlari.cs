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
    ];
}
