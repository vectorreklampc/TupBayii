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

    public const string KasaSurumu = "20261219160000_KasaSema";

    public const string TahsilatSurumu = "20261225100000_TahsilatSema";

    public const string GiderSurumu = "20261226080000_GiderSema";

    public const string KasaOdemeTuruSurumu = "20261226120000_KasaOdemeTuru";

    public const string GunSonuSurumu = "20261227080000_GunSonuSema";

    // TBP-148 / SOT-ACC-002 (sozlesme §2.6 adim 4, §3): kapali-donem
    // kilidi — kasa_hareket/vardiya insert'i ilgili (kasa, is_gunu)'nin
    // Kapali gun_sonu kaydi varsa GUN_KAPALI ile reddedilir.
    public const string KapaliDonemKilidiSurumu = "20261228080000_KapaliDonemKilidi";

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

        // TBP-143 / SOT-ACC-002 (sozlesme §2.1-2.2): kasa + vardiya + kasa
        // hareket ledger'i. Tek acik vardiya unique claim'dir; kasa_hareket
        // append-only (ters kayit disinda degismez); vardiya yalniz
        // Acik -> Kapali tek yonlu gecis yapar.
        new TenantMigrationAdimi(
            KasaSurumu,
            [
                "CREATE TABLE IF NOT EXISTS tup.kasa (" +
                "id uuid CONSTRAINT pk_kasa PRIMARY KEY, " +
                "isletme_id uuid NOT NULL, " +
                "sube_id uuid NOT NULL, " +
                "ad varchar(100) NOT NULL, " +
                "durum varchar(8) NOT NULL, " +
                "olusturma_zamani timestamptz NOT NULL, " +
                "guncelleme_zamani timestamptz NOT NULL, " +
                "CONSTRAINT ck_kasa_id_v7 CHECK (uuid_extract_version(id) = 7), " +
                "CONSTRAINT ck_kasa_durum CHECK (durum IN ('Aktif', 'Pasif')), " +
                "CONSTRAINT fk_kasa_isletme FOREIGN KEY (isletme_id) " +
                "REFERENCES tup.isletme(id), " +
                "CONSTRAINT fk_kasa_sube FOREIGN KEY (isletme_id, sube_id) " +
                "REFERENCES tup.sube (isletme_id, id))",

                // Bilesik anahtar: hareket/vardiya FK'lari buna dayanir.
                "CREATE UNIQUE INDEX IF NOT EXISTS ux_kasa_isletme_id " +
                "ON tup.kasa (isletme_id, id)",

                // Sube icinde aktif kasa adi tekildir.
                "CREATE UNIQUE INDEX IF NOT EXISTS ux_kasa_sube_ad " +
                "ON tup.kasa (isletme_id, sube_id, ad) WHERE durum = 'Aktif'",

                "CREATE TABLE IF NOT EXISTS tup.vardiya (" +
                "id uuid CONSTRAINT pk_vardiya PRIMARY KEY, " +
                "isletme_id uuid NOT NULL, " +
                "kasa_id uuid NOT NULL, " +
                "acilis_zamani timestamptz NOT NULL, " +
                "acilis_devir_tutari numeric(19,4) NOT NULL, " +
                "acan_kullanici_id uuid NOT NULL, " +
                "kapanis_zamani timestamptz, " +
                "kapatan_kullanici_id uuid, " +
                "kapanis_beklenen_tutari numeric(19,4), " +
                "durum varchar(8) NOT NULL, " +
                "idempotency_key varchar(64) NOT NULL, " +
                "CONSTRAINT ck_vardiya_id_v7 CHECK (uuid_extract_version(id) = 7), " +
                "CONSTRAINT ck_vardiya_durum CHECK (durum IN ('Acik', 'Kapali')), " +
                "CONSTRAINT ck_vardiya_devir CHECK (acilis_devir_tutari >= 0), " +
                "CONSTRAINT ck_vardiya_kapanis CHECK (" +
                "(durum = 'Acik' AND kapanis_zamani IS NULL AND kapatan_kullanici_id IS NULL AND kapanis_beklenen_tutari IS NULL) OR " +
                "(durum = 'Kapali' AND kapanis_zamani IS NOT NULL AND kapatan_kullanici_id IS NOT NULL AND kapanis_beklenen_tutari IS NOT NULL)), " +
                "CONSTRAINT fk_vardiya_kasa FOREIGN KEY (isletme_id, kasa_id) " +
                "REFERENCES tup.kasa (isletme_id, id))",

                "CREATE UNIQUE INDEX IF NOT EXISTS ux_vardiya_isletme_id " +
                "ON tup.vardiya (isletme_id, id)",

                // Sozlesme §2.1: bir kasada ayni anda en fazla bir acik vardiya.
                "CREATE UNIQUE INDEX IF NOT EXISTS ux_vardiya_kasa_acik " +
                "ON tup.vardiya (isletme_id, kasa_id) WHERE durum = 'Acik'",

                // INV-FIN-004: kasa-acis intent anahtari tekil.
                "CREATE UNIQUE INDEX IF NOT EXISTS ux_vardiya_idempotency " +
                "ON tup.vardiya (isletme_id, idempotency_key)",

                "CREATE TABLE IF NOT EXISTS tup.kasa_hareket (" +
                "id uuid CONSTRAINT pk_kasa_hareket PRIMARY KEY, " +
                "isletme_id uuid NOT NULL, " +
                "kasa_id uuid NOT NULL, " +
                "vardiya_id uuid, " +
                "yon varchar(8) NOT NULL, " +
                "tutar numeric(19,4) NOT NULL, " +
                "turu varchar(20) NOT NULL, " +
                "belge_no varchar(32), " +
                "aciklama varchar(300), " +
                "idempotency_key varchar(64) NOT NULL, " +
                "ters_kayit_id uuid, " +
                "is_gunu date NOT NULL, " +
                "kayit_zamani timestamptz NOT NULL, " +
                "CONSTRAINT ck_kasahareket_id_v7 CHECK (uuid_extract_version(id) = 7), " +
                "CONSTRAINT ck_kasahareket_yon CHECK (yon IN ('Giris', 'Cikis')), " +
                "CONSTRAINT ck_kasahareket_tutar CHECK (tutar > 0), " +
                "CONSTRAINT ck_kasahareket_turu CHECK (turu IN (" +
                "'AcilisDevir', 'SatisTahsilat', 'MusteriTahsilat', 'GiderOdemesi', " +
                "'KasadanCikis', 'KasayaGiris', 'SayimFarki', 'TersKayit')), " +
                "CONSTRAINT fk_kasahareket_kasa FOREIGN KEY (isletme_id, kasa_id) " +
                "REFERENCES tup.kasa (isletme_id, id), " +
                "CONSTRAINT fk_kasahareket_vardiya FOREIGN KEY (isletme_id, vardiya_id) " +
                "REFERENCES tup.vardiya (isletme_id, id))",

                "CREATE UNIQUE INDEX IF NOT EXISTS ux_kasahareket_isletme_id " +
                "ON tup.kasa_hareket (isletme_id, id)",

                // Ters kayit linki bilesik anahtar ister (cari_hareket emsali).
                "ALTER TABLE tup.kasa_hareket DROP CONSTRAINT IF EXISTS fk_kasahareket_ters",
                "ALTER TABLE tup.kasa_hareket ADD CONSTRAINT fk_kasahareket_ters " +
                "FOREIGN KEY (isletme_id, ters_kayit_id) " +
                "REFERENCES tup.kasa_hareket (isletme_id, id)",

                // INV-FIN-004: ayni anahtarli tekrar yazim ikinci etki uretmez.
                "CREATE UNIQUE INDEX IF NOT EXISTS ux_kasahareket_idempotency " +
                "ON tup.kasa_hareket (isletme_id, idempotency_key)",

                // INV-FIN-002: bir kayit en fazla bir kez terslenir.
                "CREATE UNIQUE INDEX IF NOT EXISTS ux_kasahareket_ters_tek " +
                "ON tup.kasa_hareket (isletme_id, ters_kayit_id) " +
                "WHERE ters_kayit_id IS NOT NULL",

                // Gun sonu ve beklenen-kasa sorgulari gun+bazli sirali okur.
                "CREATE INDEX IF NOT EXISTS ix_kasahareket_gun " +
                "ON tup.kasa_hareket (isletme_id, kasa_id, is_gunu)",
                "CREATE INDEX IF NOT EXISTS ix_kasahareket_vardiya " +
                "ON tup.kasa_hareket (isletme_id, vardiya_id)",

                // Vardiya tek yonlu gecis: yalniz Acik -> Kapali; kapanis
                // alanlari write-once; Kapali kayit degismez (sozlesme §2.1/§2.7).
                "CREATE OR REPLACE FUNCTION tup.vardiya_kilit_engelle() RETURNS trigger " +
                "LANGUAGE plpgsql AS $$ " +
                "BEGIN " +
                "IF TG_OP = 'DELETE' THEN " +
                "RAISE EXCEPTION 'VARDIYA_KILIT: vardiya kaydi silinemez.'; " +
                "END IF; " +
                "IF OLD.durum = 'Kapali' THEN " +
                "RAISE EXCEPTION 'VARDIYA_KILIT: kapali vardiya degistirilemez.'; " +
                "END IF; " +
                "IF NEW.durum <> 'Kapali' " +
                "OR NEW.id <> OLD.id OR NEW.isletme_id <> OLD.isletme_id OR NEW.kasa_id <> OLD.kasa_id " +
                "OR NEW.acilis_zamani <> OLD.acilis_zamani OR NEW.acilis_devir_tutari <> OLD.acilis_devir_tutari " +
                "OR NEW.acan_kullanici_id <> OLD.acan_kullanici_id OR NEW.idempotency_key <> OLD.idempotency_key THEN " +
                "RAISE EXCEPTION 'VARDIYA_KILIT: vardiya yalniz Acik->Kapali gecisiyle kapanir; kayit alanlari degismez.'; " +
                "END IF; " +
                "RETURN NEW; " +
                "END $$",
                "DROP TRIGGER IF EXISTS trg_vardiya_kilit ON tup.vardiya",
                "CREATE TRIGGER trg_vardiya_kilit BEFORE UPDATE OR DELETE " +
                "ON tup.vardiya FOR EACH ROW EXECUTE FUNCTION tup.vardiya_kilit_engelle()",
                "DROP TRIGGER IF EXISTS trg_vardiya_truncate ON tup.vardiya",
                "CREATE TRIGGER trg_vardiya_truncate BEFORE TRUNCATE " +
                "ON tup.vardiya FOR EACH STATEMENT EXECUTE FUNCTION tup.append_only_engelle()",

                // Append-only kasa ledger'i (INV-FIN-002).
                "DROP TRIGGER IF EXISTS trg_kasahareket_append_only ON tup.kasa_hareket",
                "CREATE TRIGGER trg_kasahareket_append_only BEFORE UPDATE OR DELETE " +
                "ON tup.kasa_hareket FOR EACH ROW EXECUTE FUNCTION tup.append_only_engelle()",
                "DROP TRIGGER IF EXISTS trg_kasahareket_truncate ON tup.kasa_hareket",
                "CREATE TRIGGER trg_kasahareket_truncate BEFORE TRUNCATE " +
                "ON tup.kasa_hareket FOR EACH STATEMENT EXECUTE FUNCTION tup.append_only_engelle()",
            ]),

        // TBP-144 / SOT-ACC-002 (sozlesme §2.3): musteri tahsilat makbuzu.
        // Intent anahtari tekildir; kayit yalniz Tamamlandi -> IptalEdildi
        // tek yonlu gecis yapar — ters cari/kasa satirlari ayni tx'tedir
        // (INV-FIN-002), makbuz silinmez.
        new TenantMigrationAdimi(
            TahsilatSurumu,
            [
                "CREATE TABLE IF NOT EXISTS tup.tahsilat (" +
                "id uuid CONSTRAINT pk_tahsilat PRIMARY KEY, " +
                "isletme_id uuid NOT NULL, " +
                "musteri_id uuid NOT NULL, " +
                "kasa_id uuid NOT NULL, " +
                "vardiya_id uuid NOT NULL, " +
                "tutar numeric(19,4) NOT NULL, " +
                "odeme_turu varchar(8) NOT NULL, " +
                "belge_no varchar(32) NOT NULL, " +
                "durum varchar(12) NOT NULL, " +
                "idempotency_key varchar(64) NOT NULL, " +
                "kaydeden_kullanici_id uuid NOT NULL, " +
                "kayit_zamani timestamptz NOT NULL, " +
                "is_gunu date NOT NULL, " +
                "iptal_zamani timestamptz, " +
                "iptal_eden_kullanici_id uuid, " +
                "CONSTRAINT ck_tahsilat_id_v7 CHECK (uuid_extract_version(id) = 7), " +
                "CONSTRAINT ck_tahsilat_tutar CHECK (tutar > 0), " +
                // 'Cari' tabloya yazilamaz — mahsup akisi sozlesme §5 defer.
                "CONSTRAINT ck_tahsilat_odeme CHECK (odeme_turu IN ('Nakit', 'Kart', 'Banka')), " +
                "CONSTRAINT ck_tahsilat_durum CHECK (durum IN ('Tamamlandi', 'IptalEdildi')), " +
                "CONSTRAINT ck_tahsilat_iptal CHECK (" +
                "(durum = 'Tamamlandi' AND iptal_zamani IS NULL AND iptal_eden_kullanici_id IS NULL) OR " +
                "(durum = 'IptalEdildi' AND iptal_zamani IS NOT NULL AND iptal_eden_kullanici_id IS NOT NULL)), " +
                "CONSTRAINT fk_tahsilat_musteri FOREIGN KEY (isletme_id, musteri_id) " +
                "REFERENCES tup.musteri (isletme_id, id), " +
                "CONSTRAINT fk_tahsilat_kasa FOREIGN KEY (isletme_id, kasa_id) " +
                "REFERENCES tup.kasa (isletme_id, id), " +
                "CONSTRAINT fk_tahsilat_vardiya FOREIGN KEY (isletme_id, vardiya_id) " +
                "REFERENCES tup.vardiya (isletme_id, id))",

                "CREATE UNIQUE INDEX IF NOT EXISTS ux_tahsilat_isletme_id " +
                "ON tup.tahsilat (isletme_id, id)",

                // INV-FIN-004: tahsilat intent anahtari tenant icinde tekildir.
                "CREATE UNIQUE INDEX IF NOT EXISTS ux_tahsilat_idempotency " +
                "ON tup.tahsilat (isletme_id, idempotency_key)",

                // Makbuz ve gun sonu raporlari kasa+gun bazli sirali okur.
                "CREATE INDEX IF NOT EXISTS ix_tahsilat_kasa_gun " +
                "ON tup.tahsilat (isletme_id, kasa_id, is_gunu)",
                "CREATE INDEX IF NOT EXISTS ix_tahsilat_musteri " +
                "ON tup.tahsilat (isletme_id, musteri_id, kayit_zamani)",

                // Tek yonlu gecis: yalniz Tamamlandi -> IptalEdildi; iptal
                // alanlari disinda kayit alani degismez; iptal edilmis
                // makbuz immutable'dir (vardiya_kilit_engelle emsali).
                "CREATE OR REPLACE FUNCTION tup.tahsilat_kilit_engelle() RETURNS trigger " +
                "LANGUAGE plpgsql AS $$ " +
                "BEGIN " +
                "IF TG_OP = 'DELETE' THEN " +
                "RAISE EXCEPTION 'TAHSILAT_KILIT: tahsilat makbuzu silinemez.'; " +
                "END IF; " +
                "IF OLD.durum = 'IptalEdildi' THEN " +
                "RAISE EXCEPTION 'TAHSILAT_KILIT: iptal edilmis tahsilat degistirilemez.'; " +
                "END IF; " +
                "IF NEW.durum <> 'IptalEdildi' " +
                "OR NEW.id <> OLD.id OR NEW.isletme_id <> OLD.isletme_id " +
                "OR NEW.musteri_id <> OLD.musteri_id OR NEW.kasa_id <> OLD.kasa_id " +
                "OR NEW.vardiya_id <> OLD.vardiya_id OR NEW.tutar <> OLD.tutar " +
                "OR NEW.odeme_turu <> OLD.odeme_turu OR NEW.belge_no <> OLD.belge_no " +
                "OR NEW.idempotency_key <> OLD.idempotency_key " +
                "OR NEW.kaydeden_kullanici_id <> OLD.kaydeden_kullanici_id " +
                "OR NEW.kayit_zamani <> OLD.kayit_zamani OR NEW.is_gunu <> OLD.is_gunu THEN " +
                "RAISE EXCEPTION 'TAHSILAT_KILIT: tahsilat yalniz iptal gecisiyle kapanir; kayit alanlari degismez.'; " +
                "END IF; " +
                "RETURN NEW; " +
                "END $$",
                "DROP TRIGGER IF EXISTS trg_tahsilat_kilit ON tup.tahsilat",
                "CREATE TRIGGER trg_tahsilat_kilit BEFORE UPDATE OR DELETE " +
                "ON tup.tahsilat FOR EACH ROW EXECUTE FUNCTION tup.tahsilat_kilit_engelle()",
                "DROP TRIGGER IF EXISTS trg_tahsilat_truncate ON tup.tahsilat",
                "CREATE TRIGGER trg_tahsilat_truncate BEFORE TRUNCATE " +
                "ON tup.tahsilat FOR EACH STATEMENT EXECUTE FUNCTION tup.append_only_engelle()",
            ]),

        // TBP-145 / SOT-ACC-002 (sozlesme §2.4): operasyonel gider kaydi.
        // Tur kapali kumedir; kayit yalniz Kaydedildi -> IptalEdildi tek
        // yonlu gecis yapar — ters kasa hareketi ayni tx'tedir
        // (INV-FIN-002), kayit silinmez. Belge numarasi uretilmez
        // (§5 defer); 'Diger' turu aciklama zorunludur.
        new TenantMigrationAdimi(
            GiderSurumu,
            [
                "CREATE TABLE IF NOT EXISTS tup.gider (" +
                "id uuid CONSTRAINT pk_gider PRIMARY KEY, " +
                "isletme_id uuid NOT NULL, " +
                "kasa_id uuid NOT NULL, " +
                "vardiya_id uuid NOT NULL, " +
                "turu varchar(12) NOT NULL, " +
                "tutar numeric(19,4) NOT NULL, " +
                "aciklama varchar(200), " +
                "durum varchar(12) NOT NULL, " +
                "idempotency_key varchar(64) NOT NULL, " +
                "kaydeden_kullanici_id uuid NOT NULL, " +
                "kayit_zamani timestamptz NOT NULL, " +
                "is_gunu date NOT NULL, " +
                "iptal_zamani timestamptz, " +
                "iptal_eden_kullanici_id uuid, " +
                "CONSTRAINT ck_gider_id_v7 CHECK (uuid_extract_version(id) = 7), " +
                "CONSTRAINT ck_gider_tutar CHECK (tutar > 0), " +
                "CONSTRAINT ck_gider_tur CHECK (" +
                "turu IN ('Personel', 'Yakit', 'Bakim', 'Kira', 'VergiResmi', 'Nakliye', 'Diger')), " +
                "CONSTRAINT ck_gider_aciklama CHECK (turu <> 'Diger' OR aciklama IS NOT NULL), " +
                "CONSTRAINT ck_gider_durum CHECK (durum IN ('Kaydedildi', 'IptalEdildi')), " +
                "CONSTRAINT ck_gider_iptal CHECK (" +
                "(durum = 'Kaydedildi' AND iptal_zamani IS NULL AND iptal_eden_kullanici_id IS NULL) OR " +
                "(durum = 'IptalEdildi' AND iptal_zamani IS NOT NULL AND iptal_eden_kullanici_id IS NOT NULL)), " +
                "CONSTRAINT fk_gider_kasa FOREIGN KEY (isletme_id, kasa_id) " +
                "REFERENCES tup.kasa (isletme_id, id), " +
                "CONSTRAINT fk_gider_vardiya FOREIGN KEY (isletme_id, vardiya_id) " +
                "REFERENCES tup.vardiya (isletme_id, id))",

                "CREATE UNIQUE INDEX IF NOT EXISTS ux_gider_isletme_id " +
                "ON tup.gider (isletme_id, id)",

                // INV-FIN-004: gider intent anahtari tenant icinde tekildir.
                "CREATE UNIQUE INDEX IF NOT EXISTS ux_gider_idempotency " +
                "ON tup.gider (isletme_id, idempotency_key)",

                // Gun sonu ve rapor okumalari kasa+gun bazli sirali okur.
                "CREATE INDEX IF NOT EXISTS ix_gider_kasa_gun " +
                "ON tup.gider (isletme_id, kasa_id, is_gunu)",

                // Tek yonlu gecis: yalniz Kaydedildi -> IptalEdildi; iptal
                // alanlari disinda kayit alani degismez; iptal edilmis
                // kayit immutable'dir (tahsilat_kilit_engelle emsali).
                "CREATE OR REPLACE FUNCTION tup.gider_kilit_engelle() RETURNS trigger " +
                "LANGUAGE plpgsql AS $$ " +
                "BEGIN " +
                "IF TG_OP = 'DELETE' THEN " +
                "RAISE EXCEPTION 'GIDER_KILIT: gider kaydi silinemez.'; " +
                "END IF; " +
                "IF OLD.durum = 'IptalEdildi' THEN " +
                "RAISE EXCEPTION 'GIDER_KILIT: iptal edilmis gider degistirilemez.'; " +
                "END IF; " +
                "IF NEW.durum <> 'IptalEdildi' " +
                "OR NEW.id <> OLD.id OR NEW.isletme_id <> OLD.isletme_id " +
                "OR NEW.kasa_id <> OLD.kasa_id OR NEW.vardiya_id <> OLD.vardiya_id " +
                "OR NEW.turu <> OLD.turu OR NEW.tutar <> OLD.tutar " +
                "OR NEW.aciklama IS DISTINCT FROM OLD.aciklama " +
                "OR NEW.idempotency_key <> OLD.idempotency_key " +
                "OR NEW.kaydeden_kullanici_id <> OLD.kaydeden_kullanici_id " +
                "OR NEW.kayit_zamani <> OLD.kayit_zamani OR NEW.is_gunu <> OLD.is_gunu THEN " +
                "RAISE EXCEPTION 'GIDER_KILIT: gider yalniz iptal gecisiyle kapanir; kayit alanlari degismez.'; " +
                "END IF; " +
                "RETURN NEW; " +
                "END $$",
                "DROP TRIGGER IF EXISTS trg_gider_kilit ON tup.gider",
                "CREATE TRIGGER trg_gider_kilit BEFORE UPDATE OR DELETE " +
                "ON tup.gider FOR EACH ROW EXECUTE FUNCTION tup.gider_kilit_engelle()",
                "DROP TRIGGER IF EXISTS trg_gider_truncate ON tup.gider",
                "CREATE TRIGGER trg_gider_truncate BEFORE TRUNCATE " +
                "ON tup.gider FOR EACH STATEMENT EXECUTE FUNCTION tup.append_only_engelle()",
            ]),

        // Kasa kurali duzeltmesi (insan bulgusu, 2026-12-20): beklenen
        // FIZIKSEL kasa kart/banka odemeleri icermemeli — odeme turu
        // satira yazilir ki beklenen ve yontem kirilimi ayrissin.
        // SatisTahsilat/MusteriTahsilat satirlari Nakit/Kart/Banka tasir;
        // diger turlerde NULL'dir.
        new TenantMigrationAdimi(
            KasaOdemeTuruSurumu,
            [
                "ALTER TABLE tup.kasa_hareket " +
                "ADD COLUMN IF NOT EXISTS odeme_turu varchar(8)",

                "ALTER TABLE tup.kasa_hareket " +
                "DROP CONSTRAINT IF EXISTS ck_kasahareket_odeme",
                "ALTER TABLE tup.kasa_hareket " +
                "ADD CONSTRAINT ck_kasahareket_odeme CHECK (" +
                "odeme_turu IS NULL OR odeme_turu IN ('Nakit', 'Kart', 'Banka'))",

                // Geriye donuk doldurma: mevcut MusteriTahsilat satirlarinin
                // odeme turu makbuz kaydindan (tahsilat:{id}:kasa anahtar
                // kalibi); SatisTahsilat satirlari satis_odeme kaydindan
                // (kasa-satis:{satisId}:{sira} kalibi — bugun yazici
                // olmadigi icin no-op, ileri koruma); ters satirlar
                // orijinalin turunu kopyalar.
                "UPDATE tup.kasa_hareket kh SET odeme_turu = t.odeme_turu " +
                "FROM tup.tahsilat t " +
                "WHERE kh.turu = 'MusteriTahsilat' AND kh.odeme_turu IS NULL " +
                "AND kh.idempotency_key = 'tahsilat:' || t.id || ':kasa'",

                // satis_odeme baska modulun tablosu — adim sirasina
                // bagimsiz kalmasi icin varsa calisir (yoksa no-op).
                "DO $$ BEGIN " +
                "IF to_regclass('tup.satis_odeme') IS NOT NULL THEN " +
                "UPDATE tup.kasa_hareket kh SET odeme_turu = so.odeme_turu " +
                "FROM tup.satis_odeme so " +
                "WHERE kh.turu = 'SatisTahsilat' AND kh.odeme_turu IS NULL " +
                "AND kh.isletme_id = so.isletme_id " +
                "AND kh.idempotency_key = 'kasa-satis:' || so.satis_id || ':' || so.sira " +
                "AND so.odeme_turu IN ('Nakit', 'Kart', 'Banka'); " +
                "END IF; END $$",

                "UPDATE tup.kasa_hareket kh SET odeme_turu = o.odeme_turu " +
                "FROM tup.kasa_hareket o " +
                "WHERE kh.turu = 'TersKayit' AND kh.odeme_turu IS NULL " +
                "AND kh.ters_kayit_id = o.id",
            ]),

        // TBP-147 / SOT-ACC-002 (sozlesme §2.6/§2.7): (kasa, is_gunu)
        // basina tek gun sonu mutabakat kaydi. Sayim + beklenen snapshot
        // + fark + onay alanlari write-once'tur; durum tek yonlu gecis
        // tasir (Acik -> Kapali | Acik -> FarkOnayiBekliyor -> Kapali).
        new TenantMigrationAdimi(
            GunSonuSurumu,
            [
                "CREATE TABLE IF NOT EXISTS tup.gun_sonu (" +
                "id uuid PRIMARY KEY, " +
                "isletme_id uuid NOT NULL, " +
                "kasa_id uuid NOT NULL, " +
                "is_gunu date NOT NULL, " +
                "sayilan_tutar numeric(14,2) NOT NULL, " +
                "beklenen_tutar numeric(14,2) NOT NULL, " +
                "fark numeric(14,2) NOT NULL, " +
                "durum varchar(24) NOT NULL, " +
                "sayim_yapan_kullanici_id uuid NOT NULL, " +
                "fark_onay_kullanici_id uuid NULL, " +
                "fark_onay_zamani timestamptz NULL, " +
                "olusturma_zamani timestamptz NOT NULL, " +
                "CONSTRAINT fk_gunsonu_kasa FOREIGN KEY (isletme_id, kasa_id) " +
                "REFERENCES tup.kasa (isletme_id, id))",

                "ALTER TABLE tup.gun_sonu " +
                "DROP CONSTRAINT IF EXISTS ck_gunsonu_durum",
                "ALTER TABLE tup.gun_sonu " +
                "ADD CONSTRAINT ck_gunsonu_durum CHECK (" +
                "durum IN ('Acik', 'FarkOnayiBekliyor', 'Kapali'))",
                "ALTER TABLE tup.gun_sonu " +
                "DROP CONSTRAINT IF EXISTS ck_gunsonu_sayilan",
                "ALTER TABLE tup.gun_sonu " +
                "ADD CONSTRAINT ck_gunsonu_sayilan CHECK (sayilan_tutar >= 0)",

                // §2.6: (kasa, is_gunu) basina tek kapanis kaydi — idempotency
                // anahtari 'gun-sonu:{kasaId}:{isGunu}'nin fiziksel karsiligi.
                "CREATE UNIQUE INDEX IF NOT EXISTS ux_gunsonu_kasa_gun " +
                "ON tup.gun_sonu (isletme_id, kasa_id, is_gunu)",

                // §2.7 terminal kural: yalniz durum tek yonlu gecisleri ve
                // onay alanlari degisir; sayim/snapshot alanlari
                // write-once'tur, silme/truncate yasaktir.
                "CREATE OR REPLACE FUNCTION tup.gunsonu_kilit_engelle() RETURNS trigger " +
                "LANGUAGE plpgsql AS $$ " +
                "BEGIN " +
                "IF TG_OP = 'DELETE' THEN " +
                "RAISE EXCEPTION 'GUN_SONU_KILIT: gun sonu kaydi silinemez.'; " +
                "END IF; " +
                "IF OLD.durum = 'Kapali' THEN " +
                "RAISE EXCEPTION 'GUN_SONU_KILIT: kapali gun sonu kaydi degistirilemez.'; " +
                "END IF; " +
                "IF NOT (OLD.durum = 'Acik' AND NEW.durum IN ('FarkOnayiBekliyor', 'Kapali') " +
                "OR OLD.durum = 'FarkOnayiBekliyor' AND NEW.durum = 'Kapali') THEN " +
                "RAISE EXCEPTION 'GUN_SONU_KILIT: durum yalniz Acik->FarkOnayiBekliyor->Kapali yonunde ilerler.'; " +
                "END IF; " +
                "IF NEW.id <> OLD.id OR NEW.isletme_id <> OLD.isletme_id OR NEW.kasa_id <> OLD.kasa_id " +
                "OR NEW.is_gunu <> OLD.is_gunu OR NEW.sayilan_tutar <> OLD.sayilan_tutar " +
                "OR NEW.beklenen_tutar <> OLD.beklenen_tutar OR NEW.fark <> OLD.fark " +
                "OR NEW.sayim_yapan_kullanici_id <> OLD.sayim_yapan_kullanici_id " +
                "OR NEW.olusturma_zamani <> OLD.olusturma_zamani THEN " +
                "RAISE EXCEPTION 'GUN_SONU_KILIT: sayim ve beklenen alanlari write-once alanlardir.'; " +
                "END IF; " +
                "RETURN NEW; " +
                "END $$",
                "DROP TRIGGER IF EXISTS trg_gunsonu_kilit ON tup.gun_sonu",
                "CREATE TRIGGER trg_gunsonu_kilit BEFORE UPDATE OR DELETE " +
                "ON tup.gun_sonu FOR EACH ROW EXECUTE FUNCTION tup.gunsonu_kilit_engelle()",
                "DROP TRIGGER IF EXISTS trg_gunsonu_truncate ON tup.gun_sonu",
                "CREATE TRIGGER trg_gunsonu_truncate BEFORE TRUNCATE " +
                "ON tup.gun_sonu FOR EACH STATEMENT EXECUTE FUNCTION tup.append_only_engelle()",
            ]),
        // TBP-148 / §2.6 adim 4: kapali-donem kilidi. Trigger gun_sonu
        // satirini SELECT FOR UPDATE ile kilitler — kapanis iddiasi
        // commit'lenirse GUN_KAPALI, rollback olursa yazim gecer;
        // boylece kapanisla yaris eden hareket/vardiya sessizce kapali
        // gune dusmez. Kapanis tx'inin kendi SayimFarki satiri gecer
        // cunku trigger gorunur durumu sorgular — durum Kapali'ya en
        // son yazilir.
        new TenantMigrationAdimi(
            KapaliDonemKilidiSurumu,
            [
                "CREATE OR REPLACE FUNCTION tup.kasahareket_gun_kilit_engelle() RETURNS trigger " +
                "LANGUAGE plpgsql AS $$ " +
                "DECLARE kilit_durum varchar; " +
                "BEGIN " +
                "SELECT durum INTO kilit_durum FROM tup.gun_sonu " +
                "WHERE isletme_id = NEW.isletme_id AND kasa_id = NEW.kasa_id " +
                "AND is_gunu = NEW.is_gunu FOR UPDATE; " +
                "IF kilit_durum = 'Kapali' THEN " +
                "RAISE EXCEPTION 'GUN_KAPALI: kapali gune kasa hareketi yazilamaz.'; " +
                "END IF; " +
                "RETURN NEW; " +
                "END $$",
                "DROP TRIGGER IF EXISTS trg_kasahareket_gun_kilit ON tup.kasa_hareket",
                "CREATE TRIGGER trg_kasahareket_gun_kilit BEFORE INSERT " +
                "ON tup.kasa_hareket FOR EACH ROW EXECUTE FUNCTION tup.kasahareket_gun_kilit_engelle()",
                // Vardiyanin gunu acilis_zamani'nin Istanbul tarihidir
                // (KasaHareket.IsGunuTuret ile ayni dilim) — kapali gune
                // yeni vardiya acilmaz (§2.6 adim 4).
                "CREATE OR REPLACE FUNCTION tup.vardiya_gun_kilit_engelle() RETURNS trigger " +
                "LANGUAGE plpgsql AS $$ " +
                "DECLARE kilit_durum varchar; " +
                "BEGIN " +
                "SELECT durum INTO kilit_durum FROM tup.gun_sonu " +
                "WHERE isletme_id = NEW.isletme_id AND kasa_id = NEW.kasa_id " +
                "AND is_gunu = (NEW.acilis_zamani AT TIME ZONE 'Europe/Istanbul')::date " +
                "FOR UPDATE; " +
                "IF kilit_durum = 'Kapali' THEN " +
                "RAISE EXCEPTION 'GUN_KAPALI: kapali gune vardiya acilamaz.'; " +
                "END IF; " +
                "RETURN NEW; " +
                "END $$",
                "DROP TRIGGER IF EXISTS trg_vardiya_gun_kilit ON tup.vardiya",
                "CREATE TRIGGER trg_vardiya_gun_kilit BEFORE INSERT " +
                "ON tup.vardiya FOR EACH ROW EXECUTE FUNCTION tup.vardiya_gun_kilit_engelle()",
            ]),
    ];
}
