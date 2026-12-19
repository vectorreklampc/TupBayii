using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Customers.Altyapi;

// TBP-96 / ADR-016: Customers'in tup semasi DDL adimlari â€” Tenant Ops
// kataloguyla ayni kalip; SqlTenantMigrationUygulayici forward-only ve
// idempotent uygular. musteri.isletme_id fiziksel FK'si ayni tenant DB
// icindeki tup.isletme'ye isaret eder (moduller arasi tablo FK'si tek
// fiziksel DB'de izinlidir; sahiplik kurali yalniz yazma yetkisini sinirlar).
public static class CustomersMigrationAdimlari
{
    public const string MusteriSurumu = "20261212060000_MusteriSema";

    public const string MusteriAdresSurumu = "20261212070000_MusteriAdresSema";

    public const string MusteriTelefonSurumu = "20261213090000_MusteriTelefonSema";

    public const string MusteriVersiyonSurumu = "20261214060000_MusteriVersiyon";

    public const string MusteriAdresFkHedefSurumu = "20261222100000_MusteriAdresFkHedef";

    public static readonly IReadOnlyList<TenantMigrationAdimi> Adimlar =
    [
        // TBP-96 / SOT-CUS-001: bireysel/ticari musteri â€” kimlik, iletisim,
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
                // degildir â€” duplicate policy karari henuz bagli degil.
                "CREATE INDEX IF NOT EXISTS ix_musteri_telefon ON tup.musteri (telefon)",
            ]),

        // TBP-97 / SOT-CUS-002: coklu adres + teslimat notu. Musteri basina
        // tek aktif birincil adres kismi unique indeksle zorlanir; pasif
        // adres birincil sayilmaz.
        new TenantMigrationAdimi(
            MusteriAdresSurumu,
            [
                // Bilesik FK hedefi once kurulur: adres kayitlari musteriyi
                // ancak ayni isletme icinde referanslayabilir (depo->sube
                // kalibi; ALTER if-not-exists yerine indeks).
                "CREATE UNIQUE INDEX IF NOT EXISTS ux_musteri_isletme_id " +
                "ON tup.musteri (isletme_id, id)",

                "CREATE TABLE IF NOT EXISTS tup.musteri_adresi (" +
                "id uuid CONSTRAINT pk_musteri_adresi PRIMARY KEY, " +
                "isletme_id uuid NOT NULL, " +
                "musteri_id uuid NOT NULL, " +
                "baslik varchar(50) NOT NULL, " +
                "mahalle varchar(120), " +
                "adres_satiri varchar(300) NOT NULL, " +
                "ilce varchar(80), " +
                "il varchar(80), " +
                "teslimat_notu varchar(500), " +
                "birincil_mi boolean NOT NULL, " +
                "olusturma_zamani timestamptz NOT NULL, " +
                "guncelleme_zamani timestamptz NOT NULL, " +
                "pasiflestirme_zamani timestamptz, " +
                "CONSTRAINT ck_adres_id_v7 CHECK (uuid_extract_version(id) = 7), " +
                "CONSTRAINT ck_adres_baslik " +
                "CHECK (char_length(btrim(baslik, E' \t\n\r\f\v')) BETWEEN 1 AND 50), " +
                "CONSTRAINT ck_adres_satiri " +
                "CHECK (char_length(btrim(adres_satiri, E' \t\n\r\f\v')) BETWEEN 1 AND 300), " +
                "CONSTRAINT ck_adres_pasif " +
                "CHECK (pasiflestirme_zamani IS NULL OR pasiflestirme_zamani >= olusturma_zamani), " +
                // Bilesik FK: adres ancak ayni isletmeye ait bir musteriye
                // baglanabilir.
                "CONSTRAINT fk_adres_musteri FOREIGN KEY (isletme_id, musteri_id) " +
                "REFERENCES tup.musteri (isletme_id, id))",

                "CREATE UNIQUE INDEX IF NOT EXISTS ux_adres_musteri_birincil " +
                "ON tup.musteri_adresi (isletme_id, musteri_id) " +
                "WHERE birincil_mi AND pasiflestirme_zamani IS NULL",

                "CREATE INDEX IF NOT EXISTS ix_adres_musteri_id ON tup.musteri_adresi (musteri_id)",
            ]),

        // TBP-98 / SOT-CUS-001 uzantisi: telefonla hizli arama + duplicate
        // policy. Telefon kanonik bicimi yalniz rakamdir (10-15); ayni
        // isletmede ayni telefonu iki AKTIF musteri tasiyamaz â€” pasif kayit
        // numarayi serbest birakir.
        new TenantMigrationAdimi(
            MusteriTelefonSurumu,
            [
                // Taze tenant'ta no-op; adim oncesi yazilmis eski bicimli
                // telefonlari kanonik rakama indirger (domain kuralinin aynisi).
                "UPDATE tup.musteri SET telefon = regexp_replace(telefon, '[^0-9]', '', 'g') " +
                "WHERE telefon IS NOT NULL",

                // Kanonik araliga girmeyen artiklar silinir â€” arama ve duplicate
                // karsilastirmasinda zaten yerleri yoktur.
                "UPDATE tup.musteri SET telefon = NULL " +
                "WHERE telefon IS NOT NULL AND telefon !~ '^[0-9]{10,15}$'",

                // Aktif tekrarlarda en eski kayit numarayi tutar; sonrakilerin
                // telefonu kaldirilir (unique index kurulabilsin diye).
                "UPDATE tup.musteri SET telefon = NULL WHERE id IN (" +
                "SELECT id FROM (SELECT id, row_number() OVER (" +
                "PARTITION BY isletme_id, telefon ORDER BY olusturma_zamani, id) AS rn " +
                "FROM tup.musteri WHERE telefon IS NOT NULL AND pasiflestirme_zamani IS NULL) s " +
                "WHERE rn > 1)",

                // ALTER ... ADD CONSTRAINT idempotent degildir; DO blogu ile
                // kosullu kurulur.
                "DO $$ BEGIN IF NOT EXISTS (" +
                "SELECT 1 FROM pg_constraint WHERE conname = 'ck_musteri_telefon_format' " +
                "AND conrelid = 'tup.musteri'::regclass) THEN " +
                "ALTER TABLE tup.musteri ADD CONSTRAINT ck_musteri_telefon_format " +
                "CHECK (telefon IS NULL OR telefon ~ '^[0-9]{10,15}$'); END IF; END $$",

                "CREATE UNIQUE INDEX IF NOT EXISTS ux_musteri_isletme_telefon " +
                "ON tup.musteri (isletme_id, telefon) " +
                "WHERE telefon IS NOT NULL AND pasiflestirme_zamani IS NULL",
            ]),

        // TBP-102: API contract'inin optimistic-concurrency versiyonu.
        // Mevcut satirlar 1 ile baslar; UPDATE kosulunda beklenti zorlanir.
        new TenantMigrationAdimi(
            MusteriVersiyonSurumu,
            [
                "ALTER TABLE tup.musteri " +
                "ADD COLUMN IF NOT EXISTS versiyon integer NOT NULL DEFAULT 1",
            ]),

        // TBP-131 / Siparis-Teslimat-Filo sozlesmesi 2.1: siparisin adres
        // referansi (isletme, musteri, adres) bilesik FK'si icin hedef —
        // adres ancak ayni isletmenin ayni musterisine baglanabilir.
        new TenantMigrationAdimi(
            MusteriAdresFkHedefSurumu,
            [
                "CREATE UNIQUE INDEX IF NOT EXISTS ux_adres_isletme_musteri_id " +
                "ON tup.musteri_adresi (isletme_id, musteri_id, id)",
            ]),
    ];
}
