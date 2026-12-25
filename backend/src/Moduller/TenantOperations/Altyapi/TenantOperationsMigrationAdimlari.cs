using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.TenantOperations.Altyapi;

// TBP-86 / ADR-016: Tenant Operations'in tup semasi DDL adimlari. SqlTenantMigrationUygulayici
// bu katalogu forward-only ve idempotent uygular; her komut IF NOT EXISTS ile tekrar guvenlidir.
// isletme.tek_kayit sabit sutunu tenant basina tek isletme kaydini DB seviyesinde zorlar —
// EF modelinde alan karsiligi yoktur, varsayilan deger insert'leri kirilmaz.
public static class TenantOperationsMigrationAdimlari
{
    public const string IsletmeVeSubeSurumu = "20261212000000_IsletmeVeSubeIlkSema";
    public const string DepoSurumu = "20261212010000_DepoSema";
    public const string KullaniciAtamaSurumu = "20261212020000_KullaniciAtamaSema";
    public const string UrunSurumu = "20261212030000_UrunSema";

    public const string OperasyonAyarSurumu = "20261212040000_OperasyonAyarSema";

    public const string BelgeNumaraSurumu = "20261212050000_BelgeNumaraSema";

    public const string UrunBilesikAnahtarSurumu = "20261213110000_UrunBilesikAnahtar";

    public const string DepoBilesikAnahtarSurumu = "20261218080000_DepoBilesikAnahtar";

    public const string UrunKatalogSurumu = "20261231100000_UrunKatalogAlanlari";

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
                "CONSTRAINT ck_isletme_unvan CHECK (char_length(btrim(unvan, E' \t\n\r\f\v')) BETWEEN 1 AND 200), " +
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
                "CONSTRAINT ck_sube_ad CHECK (char_length(btrim(ad, E' \t\n\r\f\v')) BETWEEN 1 AND 120), " +
                "CONSTRAINT ck_sube_pasif " +
                "CHECK (pasiflestirme_zamani IS NULL OR pasiflestirme_zamani >= olusturma_zamani))",

                "CREATE UNIQUE INDEX IF NOT EXISTS ux_sube_isletme_ad ON tup.sube (isletme_id, ad)",

                "CREATE INDEX IF NOT EXISTS ix_sube_isletme_id ON tup.sube (isletme_id)",
            ]),

        // TBP-87 / SOT-OPS-002: depo tanimi ve depo turu. turu kapali kume varchar'tir;
        // SubeDepo sube_id zorunlu kilar, diger turlerde sube_id NULL olur (ck_depo_sube_turu).
        // FK'ler yalniz ayni tenant DB icindedir (cross-DB FK yasagi korunur).
        new TenantMigrationAdimi(
            DepoSurumu,
            [
                // TBP-86'da sube.isletme_id FK'siz kalmisti; bu adimda fiziksel butunluk
                // ayni tenant DB icinde tamamlanir (cross-DB FK yasagi korunur).
                "ALTER TABLE tup.sube " +
                "ADD CONSTRAINT fk_sube_isletme FOREIGN KEY (isletme_id) REFERENCES tup.isletme(id)",

                // Bilesik FK hedefi: depo (isletme_id, sube_id) -> sube (isletme_id, id).
                // Unique index FK referansi icin yeterlidir ve IF NOT EXISTS idempotent kalir.
                "CREATE UNIQUE INDEX IF NOT EXISTS ux_sube_isletme_id ON tup.sube (isletme_id, id)",

                "CREATE TABLE IF NOT EXISTS tup.depo (" +
                "id uuid PRIMARY KEY, " +
                "isletme_id uuid NOT NULL, " +
                "sube_id uuid, " +
                "ad varchar(120) NOT NULL, " +
                "turu varchar(16) NOT NULL, " +
                "olusturma_zamani timestamptz NOT NULL, " +
                "guncelleme_zamani timestamptz NOT NULL, " +
                "pasiflestirme_zamani timestamptz, " +
                "CONSTRAINT ck_depo_id_v7 CHECK (uuid_extract_version(id) = 7), " +
                "CONSTRAINT ck_depo_ad CHECK (char_length(btrim(ad, E' \t\n\r\f\v')) BETWEEN 1 AND 120), " +
                "CONSTRAINT ck_depo_turu CHECK (turu IN ('AnaDepo', 'SubeDepo', 'AracDepo')), " +
                "CONSTRAINT ck_depo_sube_turu " +
                "CHECK ((turu = 'SubeDepo') = (sube_id IS NOT NULL)), " +
                "CONSTRAINT ck_depo_pasif " +
                "CHECK (pasiflestirme_zamani IS NULL OR pasiflestirme_zamani >= olusturma_zamani), " +
                "CONSTRAINT fk_depo_isletme FOREIGN KEY (isletme_id) REFERENCES tup.isletme(id), " +
                // Bilesik FK: deponun sube referansi ancak ayni isletmeye ait bir
                // subeye isaret edebilir; ayri FK'ler tutarsiz eslesmeye izin verirdi.
                "CONSTRAINT fk_depo_sube FOREIGN KEY (isletme_id, sube_id) " +
                "REFERENCES tup.sube (isletme_id, id))",

                "CREATE INDEX IF NOT EXISTS ix_depo_isletme_id ON tup.depo (isletme_id)",

                "CREATE INDEX IF NOT EXISTS ix_depo_sube_id ON tup.depo (sube_id)",

                "CREATE INDEX IF NOT EXISTS ix_depo_turu ON tup.depo (turu)",
            ]),

        // TBP-88 / SOT-OPS-003: tenant kullanici referansi ve sube atamasi.
        // kullanici_id Identity kullanicisina mantiksal referanstir; tenant-Master DB
        // arasi fiziksel FK kurulamaz (sozlesme 2.3) — bilerek FK'siz uuid birakilir.
        new TenantMigrationAdimi(
            KullaniciAtamaSurumu,
            [
                "CREATE TABLE IF NOT EXISTS tup.kullanici_sube_atamasi (" +
                "id uuid PRIMARY KEY, " +
                "isletme_id uuid NOT NULL, " +
                "sube_id uuid NOT NULL, " +
                "kullanici_id uuid NOT NULL, " +
                "olusturma_zamani timestamptz NOT NULL, " +
                "pasiflestirme_zamani timestamptz, " +
                "CONSTRAINT ck_atama_id_v7 CHECK (uuid_extract_version(id) = 7), " +
                "CONSTRAINT ck_atama_pasif " +
                "CHECK (pasiflestirme_zamani IS NULL OR pasiflestirme_zamani >= olusturma_zamani), " +
                "CONSTRAINT fk_atama_isletme FOREIGN KEY (isletme_id) REFERENCES tup.isletme(id), " +
                // Bilesik FK: atamanin sube referansi ancak ayni isletmeye ait bir
                // subeye isaret edebilir (depo'daki kalip).
                "CONSTRAINT fk_atama_sube FOREIGN KEY (isletme_id, sube_id) " +
                "REFERENCES tup.sube (isletme_id, id))",

                // Ayni kullanicinin ayni subeye tek aktif atamasi; pasiflestirme
                // sonrasi yeniden atamaya izin verir.
                "CREATE UNIQUE INDEX IF NOT EXISTS ux_atama_kullanici_sube_aktif " +
                "ON tup.kullanici_sube_atamasi (kullanici_id, sube_id) " +
                "WHERE pasiflestirme_zamani IS NULL",

                "CREATE INDEX IF NOT EXISTS ix_atama_sube_id ON tup.kullanici_sube_atamasi (sube_id)",

                "CREATE INDEX IF NOT EXISTS ix_atama_kullanici_id " +
                "ON tup.kullanici_sube_atamasi (kullanici_id)",
            ]),

        // TBP-89 / SOT-OPS-004: urun katalog temeli. Yalniz ad + kapali tur kumesi
        // tasir; fiyat Pricing'in, stok Inventory'nin, tup turu registry'si
        // Cylinders'in konusudur — bu tabloda o alanlar yoktur.
        new TenantMigrationAdimi(
            UrunSurumu,
            [
                "CREATE TABLE IF NOT EXISTS tup.urun (" +
                "id uuid PRIMARY KEY, " +
                "isletme_id uuid NOT NULL, " +
                "ad varchar(120) NOT NULL, " +
                "turu varchar(16) NOT NULL, " +
                "olusturma_zamani timestamptz NOT NULL, " +
                "guncelleme_zamani timestamptz NOT NULL, " +
                "pasiflestirme_zamani timestamptz, " +
                "CONSTRAINT ck_urun_id_v7 CHECK (uuid_extract_version(id) = 7), " +
                "CONSTRAINT ck_urun_ad CHECK (char_length(btrim(ad, E' \t\n\r\f\v')) BETWEEN 1 AND 120), " +
                "CONSTRAINT ck_urun_turu CHECK (turu IN ('Tup', 'Diger')), " +
                "CONSTRAINT ck_urun_pasif " +
                "CHECK (pasiflestirme_zamani IS NULL OR pasiflestirme_zamani >= olusturma_zamani), " +
                "CONSTRAINT fk_urun_isletme FOREIGN KEY (isletme_id) REFERENCES tup.isletme(id))",

                "CREATE UNIQUE INDEX IF NOT EXISTS ux_urun_isletme_ad ON tup.urun (isletme_id, ad)",

                "CREATE INDEX IF NOT EXISTS ix_urun_turu ON tup.urun (turu)",
            ]),

        // TBP-90 / SOT-OPS-001: isletme operasyon ayarlari — isletme basina tek
        // kayit. Politika kumesi Figma 'Ayarlar / Isletme ve Operasyon'
        // ekraninin kapali listesidir; farkli marka degisim eslesme tablosunun
        // kendisi SOT-CYL-002'nin konusudur, burada yalniz izin tutulur.
        new TenantMigrationAdimi(
            OperasyonAyarSurumu,
            [
                "CREATE TABLE IF NOT EXISTS tup.isletme_operasyon_ayarlari (" +
                "id uuid PRIMARY KEY, " +
                "isletme_id uuid NOT NULL, " +
                "negatif_stok_izinli boolean NOT NULL, " +
                "fiyat_degisikligi_yonetici_onayi_zorunlu boolean NOT NULL, " +
                "kredi_limit_asimi_yonetici_onayi_zorunlu boolean NOT NULL, " +
                "sayim_farki_gerekce_zorunlu boolean NOT NULL, " +
                "farkli_marka_degisimi_izinli boolean NOT NULL, " +
                "gun_sonu_fark_onayi_zorunlu boolean NOT NULL, " +
                "olusturma_zamani timestamptz NOT NULL, " +
                "guncelleme_zamani timestamptz NOT NULL, " +
                "CONSTRAINT ck_ayar_id_v7 CHECK (uuid_extract_version(id) = 7), " +
                "CONSTRAINT fk_ayar_isletme FOREIGN KEY (isletme_id) REFERENCES tup.isletme(id))",

                "CREATE UNIQUE INDEX IF NOT EXISTS ux_ayar_isletme " +
                "ON tup.isletme_operasyon_ayarlari (isletme_id)",
            ]),

        // TBP-91 / SOT sozlesmesi 2 madde: insan okunabilir belge
        // numaralandirmasi — isletme + tur + yil basina tek sayac. turu
        // kolonunda numara metnine yazilan prefix tutulur (SAT/ORD/TAH/IA/DUZ).
        new TenantMigrationAdimi(
            BelgeNumaraSurumu,
            [
                "CREATE TABLE IF NOT EXISTS tup.belge_numara_sayaci (" +
                "id uuid CONSTRAINT pk_belge_numara_sayaci PRIMARY KEY, " +
                "isletme_id uuid NOT NULL, " +
                "turu varchar(4) NOT NULL, " +
                "yil integer NOT NULL, " +
                "son_sira bigint NOT NULL, " +
                "olusturma_zamani timestamptz NOT NULL, " +
                "CONSTRAINT ck_belge_sayac_id_v7 CHECK (uuid_extract_version(id) = 7), " +
                "CONSTRAINT ck_belge_sayac_turu CHECK (turu IN ('SAT', 'ORD', 'TAH', 'IA', 'DUZ')), " +
                "CONSTRAINT ck_belge_sayac_sira CHECK (son_sira > 0), " +
                "CONSTRAINT fk_belge_sayac_isletme FOREIGN KEY (isletme_id) REFERENCES tup.isletme(id))",

                "CREATE UNIQUE INDEX IF NOT EXISTS ux_belge_sayac " +
                "ON tup.belge_numara_sayaci (isletme_id, turu, yil)",
            ]),

        // TBP-99: fiyat kayitlari urunu (isletme_id, id) bilesik anahtariyla
        // referanslar — baska isletmenin urunune fiyat yazilamaz (depo->sube
        // kalibi). Indeks olarak kurulur (ALTER if-not-exists yerine).
        new TenantMigrationAdimi(
            UrunBilesikAnahtarSurumu,
            [
                "CREATE UNIQUE INDEX IF NOT EXISTS ux_urun_isletme_id " +
                "ON tup.urun (isletme_id, id)",
            ]),

        // TBP-108: stok lokasyonu depoyu (isletme_id, id) bilesik anahtariyla
        // referanslar — baska isletmenin deposuna lokasyon kurulamaz
        // (urun->bilesik anahtar kalibi).
        new TenantMigrationAdimi(
            DepoBilesikAnahtarSurumu,
            [
                "CREATE UNIQUE INDEX IF NOT EXISTS ux_depo_isletme_id " +
                "ON tup.depo (isletme_id, id)",
            ]),

        // TBP-270: POS katalog alanlari. Yalniz ekler; onceki surumun
        // yazdigi INSERT'ler varsayilan birimle gecerli kalir. tup_turu_id
        // Cylinders'e FK'siz mantiksal referanstir (kullanici_id kalibi).
        new TenantMigrationAdimi(
            UrunKatalogSurumu,
            [
                "ALTER TABLE tup.urun " +
                "ADD COLUMN IF NOT EXISTS birim varchar(16) NOT NULL DEFAULT 'Adet', " +
                "ADD COLUMN IF NOT EXISTS barkod varchar(64), " +
                "ADD COLUMN IF NOT EXISTS ozellik varchar(60), " +
                "ADD COLUMN IF NOT EXISTS gorsel_anahtari varchar(40), " +
                "ADD COLUMN IF NOT EXISTS tup_turu_id uuid",

                "ALTER TABLE tup.urun " +
                "DROP CONSTRAINT IF EXISTS ck_urun_birim, " +
                "DROP CONSTRAINT IF EXISTS ck_urun_barkod, " +
                "DROP CONSTRAINT IF EXISTS ck_urun_ozellik, " +
                "DROP CONSTRAINT IF EXISTS ck_urun_gorsel_anahtari, " +
                "DROP CONSTRAINT IF EXISTS ck_urun_tup_turu",

                "ALTER TABLE tup.urun " +
                "ADD CONSTRAINT ck_urun_birim CHECK " +
                "(birim IN ('Adet', 'Kilogram', 'Metre', 'Litre', 'Paket') AND (turu <> 'Tup' OR birim = 'Adet')), " +
                "ADD CONSTRAINT ck_urun_barkod CHECK (barkod COLLATE \"C\" ~ '^[!-~]+$'), " +
                "ADD CONSTRAINT ck_urun_ozellik CHECK (char_length(btrim(ozellik, E' \t\n\r\f\v')) > 0), " +
                "ADD CONSTRAINT ck_urun_gorsel_anahtari CHECK " +
                "(gorsel_anahtari COLLATE \"C\" ~ '^[a-z0-9]+(-[a-z0-9]+)*$'), " +
                "ADD CONSTRAINT ck_urun_tup_turu CHECK (tup_turu_id IS NULL OR turu = 'Tup')",

                "CREATE UNIQUE INDEX IF NOT EXISTS ux_urun_isletme_barkod " +
                "ON tup.urun (isletme_id, barkod) WHERE barkod IS NOT NULL",
            ]),
    ];
}
