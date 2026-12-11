using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Customers.Altyapi;

// TBP-96 / ADR-016: Customers'in tup semasi DDL adimlari — Tenant Ops
// kataloguyla ayni kalip; SqlTenantMigrationUygulayici forward-only ve
// idempotent uygular. musteri.isletme_id fiziksel FK'si ayni tenant DB
// icindeki tup.isletme'ye isaret eder (moduller arasi tablo FK'si tek
// fiziksel DB'de izinlidir; sahiplik kurali yalniz yazma yetkisini sinirlar).
public static class CustomersMigrationAdimlari
{
    public const string MusteriSurumu = "20261212060000_MusteriSema";

    public static readonly IReadOnlyList<TenantMigrationAdimi> Adimlar =
    [
        // TBP-96 / SOT-CUS-001: bireysel/ticari musteri — kimlik, iletisim,
        // durum. Adres TBP-97'de, arama/duplicate policy TBP-98'de; cari
        // bakiye bu tabloda tutulmaz (SOT-ACC-001).
        new TenantMigrationAdimi(
            MusteriSurumu,
            [
                "CREATE TABLE IF NOT EXISTS tup.musteri (" +
                "id uuid CONSTRAINT pk_musteri PRIMARY KEY, " +
                "isletme_id uuid NOT NULL, " +
                "turu varchar(16) NOT NULL, " +
                "ad varchar(200) NOT NULL, " +
                "telefon varchar(32), " +
                "vergi_numarasi varchar(32), " +
                "olusturma_zamani timestamptz NOT NULL, " +
                "guncelleme_zamani timestamptz NOT NULL, " +
                "pasiflestirme_zamani timestamptz, " +
                "CONSTRAINT ck_musteri_id_v7 CHECK (uuid_extract_version(id) = 7), " +
                "CONSTRAINT ck_musteri_ad " +
                "CHECK (char_length(btrim(ad, E' \t\n\r\f\v')) BETWEEN 1 AND 200), " +
                "CONSTRAINT ck_musteri_turu CHECK (turu IN ('Bireysel', 'Ticari')), " +
                "CONSTRAINT ck_musteri_pasif " +
                "CHECK (pasiflestirme_zamani IS NULL OR pasiflestirme_zamani >= olusturma_zamani), " +
                "CONSTRAINT fk_musteri_isletme FOREIGN KEY (isletme_id) REFERENCES tup.isletme(id))",

                "CREATE INDEX IF NOT EXISTS ix_musteri_isletme_id ON tup.musteri (isletme_id)",

                // Telefonla hizli aramanin (TBP-98) fiziksel dayanagi; tekil
                // degildir — duplicate policy karari henuz bagli degil.
                "CREATE INDEX IF NOT EXISTS ix_musteri_telefon ON tup.musteri (telefon)",
            ]),
    ];
}
