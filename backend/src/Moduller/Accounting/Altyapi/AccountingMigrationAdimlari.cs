using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Accounting.Altyapi;

// TBP-100 / ADR-016: Accounting'in tup semasi DDL adimlari — diger modul
// kataloglariyla ayni kalip; SqlTenantMigrationUygulayici forward-only ve
// idempotent uygular. tup.append_only_engelle() fonksiyonu Pricing'in
// 20261213120000_FiyatSema adimiyla kurulur; bu adim ondan sonradir
// (surum id'leri sirali uygulanir).
public static class AccountingMigrationAdimlari
{
    public const string CariSurumu = "20261213130000_CariSema";

    public const string KrediSurumu = "20261213140000_KrediSema";

    public const string KrediVadeSinirSurumu = "20261215060000_KrediVadeSinir";

    public static readonly IReadOnlyList<TenantMigrationAdimi> Adimlar =
    [
        // TBP-100 / SOT-ACC-001: cari ledger cekirdegi — append-only hareket
        // defteri; bakiye kayitlardan turetilir (INV-FIN-001), duzeltme ters
        // kayitla (INV-FIN-002), idempotency anahtari tekil (INV-FIN-004).
        new TenantMigrationAdimi(
            CariSurumu,
            [
                "CREATE TABLE IF NOT EXISTS tup.cari_hareket (" +
                "id uuid CONSTRAINT pk_cari_hareket PRIMARY KEY, " +
                "isletme_id uuid NOT NULL, " +
                "musteri_id uuid NOT NULL, " +
                "turu varchar(8) NOT NULL, " +
                "tutar numeric(19,4) NOT NULL, " +
                "belge_no varchar(32), " +
                "aciklama varchar(300), " +
                "idempotency_key varchar(64) NOT NULL, " +
                "ters_kayit_id uuid, " +
                "kayit_zamani timestamptz NOT NULL, " +
                "CONSTRAINT ck_cari_id_v7 CHECK (uuid_extract_version(id) = 7), " +
                "CONSTRAINT ck_cari_turu CHECK (turu IN ('Borc', 'Alacak')), " +
                "CONSTRAINT ck_cari_tutar CHECK (tutar > 0), " +
                // Bilesik FK: hareket ancak ayni isletmeye ait musteriye yazilir.
                "CONSTRAINT fk_cari_musteri FOREIGN KEY (isletme_id, musteri_id) " +
                "REFERENCES tup.musteri (isletme_id, id))",

                // Ters kayit linki bilesik anahtar ister.
                "CREATE UNIQUE INDEX IF NOT EXISTS ux_cari_isletme_id " +
                "ON tup.cari_hareket (isletme_id, id)",

                "ALTER TABLE tup.cari_hareket DROP CONSTRAINT IF EXISTS fk_cari_ters",
                "ALTER TABLE tup.cari_hareket ADD CONSTRAINT fk_cari_ters " +
                "FOREIGN KEY (isletme_id, ters_kayit_id) " +
                "REFERENCES tup.cari_hareket (isletme_id, id)",

                // INV-FIN-004: ayni anahtarli tekrar posting ikinci etki uretmez.
                "CREATE UNIQUE INDEX IF NOT EXISTS ux_cari_idempotency " +
                "ON tup.cari_hareket (isletme_id, idempotency_key)",

                // INV-FIN-002: bir kayit en fazla bir kez ters kayitla
                // duzeltilir — ikinci reversal yanlis bakiye uretir.
                "CREATE UNIQUE INDEX IF NOT EXISTS ux_cari_ters_tek " +
                "ON tup.cari_hareket (isletme_id, ters_kayit_id) " +
                "WHERE ters_kayit_id IS NOT NULL",

                // Bakiye sorgusu: isletme+musteri icin zamana sirali defter.
                "CREATE INDEX IF NOT EXISTS ix_cari_musteri_zaman " +
                "ON tup.cari_hareket (isletme_id, musteri_id, kayit_zamani)",

                // Append-only: tamamlanmis cari kayit UPDATE/DELETE/TRUNCATE
                // edilemez (INV-FIN-002; tup.append_only_engelle FiyatSema
                // adiminda kuruldu).
                "DROP TRIGGER IF EXISTS trg_cari_append_only ON tup.cari_hareket",
                "CREATE TRIGGER trg_cari_append_only BEFORE UPDATE OR DELETE " +
                "ON tup.cari_hareket FOR EACH ROW EXECUTE FUNCTION tup.append_only_engelle()",
                "DROP TRIGGER IF EXISTS trg_cari_truncate ON tup.cari_hareket",
                "CREATE TRIGGER trg_cari_truncate BEFORE TRUNCATE " +
                "ON tup.cari_hareket FOR EACH STATEMENT EXECUTE FUNCTION tup.append_only_engelle()",
            ]),

        // TBP-101 / SOT-ACC-001: kredi limiti, vade ve aging — vade_tarihi
        // aging'in dayanagi olarak borc posting'ine yazilir; kredi sarti
        // musteri basina tek kayitlik ayar tablosudur (ledger degil).
        new TenantMigrationAdimi(
            KrediSurumu,
            [
                "ALTER TABLE tup.cari_hareket " +
                "ADD COLUMN IF NOT EXISTS vade_tarihi date",

                // Vade yalniz borc kaydininidir; tahsilat aging'e vadeyle girmez.
                "ALTER TABLE tup.cari_hareket DROP CONSTRAINT IF EXISTS ck_cari_vade_borc",
                "ALTER TABLE tup.cari_hareket ADD CONSTRAINT ck_cari_vade_borc " +
                "CHECK (vade_tarihi IS NULL OR turu = 'Borc')",

                // Aging sorgusu: vadesi gelmis borclarin dilimlere dagilimi.
                "CREATE INDEX IF NOT EXISTS ix_cari_vade " +
                "ON tup.cari_hareket (isletme_id, musteri_id, vade_tarihi) " +
                "WHERE vade_tarihi IS NOT NULL",

                "CREATE TABLE IF NOT EXISTS tup.musteri_kredi_sarti (" +
                "isletme_id uuid NOT NULL, " +
                "musteri_id uuid NOT NULL, " +
                "kredi_limiti numeric(19,4), " +
                "vade_gunu integer, " +
                "olusturma_zamani timestamptz NOT NULL, " +
                "guncelleme_zamani timestamptz NOT NULL, " +
                "CONSTRAINT pk_musteri_kredi_sarti PRIMARY KEY (isletme_id, musteri_id), " +
                "CONSTRAINT ck_kredi_limit CHECK (kredi_limiti IS NULL OR kredi_limiti >= 0), " +
                "CONSTRAINT ck_kredi_vade CHECK (vade_gunu IS NULL OR (vade_gunu >= 0 AND vade_gunu <= 3650)), " +
                // Bilesik FK: sart ancak ayni isletmeye ait musteriye yazilir.
                "CONSTRAINT fk_kredi_musteri FOREIGN KEY (isletme_id, musteri_id) " +
                "REFERENCES tup.musteri (isletme_id, id))",
            ]),

        // TBP-103 / contract minimum:1: KrediSurumu'ndaki ck_kredi_vade 0'a
        // izin veriyordu; domain (1-3650) ve openapi minimum:1 ile uyum icin
        // kisit sikilastirildi. pesin = NULL.
        new TenantMigrationAdimi(
            KrediVadeSinirSurumu,
            [
                // Eski semantikte 0 = pesin; yeni modelde pesin NULL'dur.
                // Sifir satirlari anlam korunarak NULL'a normalize edilir.
                "UPDATE tup.musteri_kredi_sarti SET vade_gunu = NULL WHERE vade_gunu = 0",
                "ALTER TABLE tup.musteri_kredi_sarti DROP CONSTRAINT IF EXISTS ck_kredi_vade",
                "ALTER TABLE tup.musteri_kredi_sarti ADD CONSTRAINT ck_kredi_vade " +
                "CHECK (vade_gunu IS NULL OR (vade_gunu >= 1 AND vade_gunu <= 3650))",
            ]),
    ];
}
