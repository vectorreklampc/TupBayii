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

    // TBP-149 / SOT-ACC-002: kasa/cari/gun-sonu rapor projection'i ve
    // denetim izi. Audit hedefi tenant DB'dir — Master DB tenant
    // business verisi tasiyamaz (INV-TEN); iz islem tx'iyle atomiktir.
    public const string RaporProjectionSurumu = "20261229080000_RaporProjection";

    // TBP-183 / SOT-ACC-002: kart/banka toplami yone gore nettir — ters
    // satir orijinalini gun sonu kirilimiyla ayni kuralla geri alir.
    public const string RaporKasaNetSurumu = "20261231080000_RaporKasaNetKirilim";

    public const string GunSonuOlaySurumu = "20261231111000_GunSonuOlay";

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

        // TBP-149 / SOT-ACC-002: denetim izi + rapor projection.
        // denetim_iz bes kaynak tablonun her satir yazimini/guncellemesini
        // ayni tx'te gorunur kilar; rapor_* tablolari ledger'dan
        // turetilir, authoritative degildir ve dogrudan yazimi deger
        // denetimiyle reddedilir (stok_bakiye/TBP-115 kalibi).
        new TenantMigrationAdimi(
            RaporProjectionSurumu,
            [
                // Audit hedefi: tenant-DB-local append-only iz.
                "CREATE TABLE IF NOT EXISTS tup.denetim_iz (" +
                "id uuid CONSTRAINT pk_denetim_iz PRIMARY KEY, " +
                "isletme_id uuid NOT NULL, " +
                "kaynak_tablo varchar(24) NOT NULL, " +
                "kaynak_id uuid NOT NULL, " +
                "islem varchar(16) NOT NULL, " +
                "ozet jsonb NOT NULL, " +
                "kayit_zamani timestamptz NOT NULL, " +
                "CONSTRAINT ck_deniz_id_v7 CHECK (uuid_extract_version(id) = 7), " +
                "CONSTRAINT ck_deniz_islem CHECK (islem IN ('Eklendi', 'Guncellendi')), " +
                "CONSTRAINT fk_deniz_isletme FOREIGN KEY (isletme_id) " +
                "REFERENCES tup.isletme (id))",
                "CREATE INDEX IF NOT EXISTS ix_deniz_kaynak " +
                "ON tup.denetim_iz (isletme_id, kaynak_tablo, kaynak_id)",
                "CREATE INDEX IF NOT EXISTS ix_deniz_zaman " +
                "ON tup.denetim_iz (isletme_id, kayit_zamani)",
                "DROP TRIGGER IF EXISTS trg_deniz_append_only ON tup.denetim_iz",
                "CREATE TRIGGER trg_deniz_append_only BEFORE UPDATE OR DELETE " +
                "ON tup.denetim_iz FOR EACH ROW EXECUTE FUNCTION tup.append_only_engelle()",
                "DROP TRIGGER IF EXISTS trg_deniz_truncate ON tup.denetim_iz",
                "CREATE TRIGGER trg_deniz_truncate BEFORE TRUNCATE " +
                "ON tup.denetim_iz FOR EACH STATEMENT EXECUTE FUNCTION tup.append_only_engelle()",

                "CREATE OR REPLACE FUNCTION tup.denetim_iz_yaz() RETURNS trigger " +
                "LANGUAGE plpgsql AS $$ " +
                "BEGIN " +
                "INSERT INTO tup.denetim_iz " +
                "(id, isletme_id, kaynak_tablo, kaynak_id, islem, ozet, kayit_zamani) " +
                "VALUES (uuidv7(), NEW.isletme_id, TG_TABLE_NAME, NEW.id, " +
                "CASE TG_OP WHEN 'INSERT' THEN 'Eklendi' ELSE 'Guncellendi' END, " +
                "to_jsonb(NEW), now()); " +
                "RETURN NEW; " +
                "END $$",
                "DROP TRIGGER IF EXISTS trg_deniz_kasahareket ON tup.kasa_hareket",
                "CREATE TRIGGER trg_deniz_kasahareket AFTER INSERT OR UPDATE " +
                "ON tup.kasa_hareket FOR EACH ROW EXECUTE FUNCTION tup.denetim_iz_yaz()",
                "DROP TRIGGER IF EXISTS trg_deniz_cari ON tup.cari_hareket",
                "CREATE TRIGGER trg_deniz_cari AFTER INSERT OR UPDATE " +
                "ON tup.cari_hareket FOR EACH ROW EXECUTE FUNCTION tup.denetim_iz_yaz()",
                "DROP TRIGGER IF EXISTS trg_deniz_tahsilat ON tup.tahsilat",
                "CREATE TRIGGER trg_deniz_tahsilat AFTER INSERT OR UPDATE " +
                "ON tup.tahsilat FOR EACH ROW EXECUTE FUNCTION tup.denetim_iz_yaz()",
                "DROP TRIGGER IF EXISTS trg_deniz_gider ON tup.gider",
                "CREATE TRIGGER trg_deniz_gider AFTER INSERT OR UPDATE " +
                "ON tup.gider FOR EACH ROW EXECUTE FUNCTION tup.denetim_iz_yaz()",
                "DROP TRIGGER IF EXISTS trg_deniz_gunsonu ON tup.gun_sonu",
                "CREATE TRIGGER trg_deniz_gunsonu AFTER INSERT OR UPDATE " +
                "ON tup.gun_sonu FOR EACH ROW EXECUTE FUNCTION tup.denetim_iz_yaz()",

                // Gun-kasa rapor projection'i: nakit fiziksel akis,
                // kart/banka ayri kirilim, sayim farki isaretli toplam
                // (beklenen filtresiyle ayni kural; §2.6) + gun_sonu
                // snapshot'i.
                "CREATE TABLE IF NOT EXISTS tup.rapor_kasa_gun (" +
                "isletme_id uuid NOT NULL, " +
                "kasa_id uuid NOT NULL, " +
                "is_gunu date NOT NULL, " +
                "nakit_giris numeric(19,4) NOT NULL, " +
                "nakit_cikis numeric(19,4) NOT NULL, " +
                "kart_toplam numeric(19,4) NOT NULL, " +
                "banka_toplam numeric(19,4) NOT NULL, " +
                "sayim_farki numeric(19,4) NOT NULL, " +
                "satir_sayisi integer NOT NULL, " +
                "gun_durum varchar(24) NULL, " +
                "sayilan_tutar numeric(14,2) NULL, " +
                "beklenen_tutar numeric(14,2) NULL, " +
                "fark numeric(14,2) NULL, " +
                "guncelleme_zamani timestamptz NOT NULL, " +
                "CONSTRAINT pk_rapor_kasa_gun " +
                "PRIMARY KEY (isletme_id, kasa_id, is_gunu), " +
                "CONSTRAINT ck_rkg_sayis CHECK (satir_sayisi >= 0), " +
                "CONSTRAINT fk_rkg_kasa FOREIGN KEY (isletme_id, kasa_id) " +
                "REFERENCES tup.kasa (isletme_id, id))",

                "CREATE OR REPLACE FUNCTION tup.rapor_kasa_gun_hareket_uygula() " +
                "RETURNS trigger LANGUAGE plpgsql AS $$ " +
                "BEGIN " +
                "INSERT INTO tup.rapor_kasa_gun " +
                "(isletme_id, kasa_id, is_gunu, nakit_giris, nakit_cikis, " +
                "kart_toplam, banka_toplam, sayim_farki, satir_sayisi, guncelleme_zamani) " +
                "VALUES (NEW.isletme_id, NEW.kasa_id, NEW.is_gunu, " +
                "CASE WHEN NEW.yon = 'Giris' AND NEW.turu <> 'SayimFarki' " +
                "AND (NEW.odeme_turu IS NULL OR NEW.odeme_turu = 'Nakit') " +
                "THEN NEW.tutar ELSE 0 END, " +
                "CASE WHEN NEW.yon = 'Cikis' AND NEW.turu <> 'SayimFarki' " +
                "AND (NEW.odeme_turu IS NULL OR NEW.odeme_turu = 'Nakit') " +
                "THEN NEW.tutar ELSE 0 END, " +
                "CASE WHEN NEW.odeme_turu = 'Kart' THEN NEW.tutar ELSE 0 END, " +
                "CASE WHEN NEW.odeme_turu = 'Banka' THEN NEW.tutar ELSE 0 END, " +
                "CASE WHEN NEW.turu = 'SayimFarki' THEN " +
                "CASE WHEN NEW.yon = 'Giris' THEN NEW.tutar ELSE -NEW.tutar END " +
                "ELSE 0 END, " +
                "1, NEW.kayit_zamani) " +
                "ON CONFLICT (isletme_id, kasa_id, is_gunu) DO UPDATE SET " +
                "nakit_giris = tup.rapor_kasa_gun.nakit_giris + EXCLUDED.nakit_giris, " +
                "nakit_cikis = tup.rapor_kasa_gun.nakit_cikis + EXCLUDED.nakit_cikis, " +
                "kart_toplam = tup.rapor_kasa_gun.kart_toplam + EXCLUDED.kart_toplam, " +
                "banka_toplam = tup.rapor_kasa_gun.banka_toplam + EXCLUDED.banka_toplam, " +
                "sayim_farki = tup.rapor_kasa_gun.sayim_farki + EXCLUDED.sayim_farki, " +
                "satir_sayisi = tup.rapor_kasa_gun.satir_sayisi + 1, " +
                "guncelleme_zamani = GREATEST(tup.rapor_kasa_gun.guncelleme_zamani, " +
                "EXCLUDED.guncelleme_zamani); " +
                "RETURN NEW; " +
                "END $$",
                "DROP TRIGGER IF EXISTS trg_rkg_hareket ON tup.kasa_hareket",
                "CREATE TRIGGER trg_rkg_hareket AFTER INSERT " +
                "ON tup.kasa_hareket FOR EACH ROW " +
                "EXECUTE FUNCTION tup.rapor_kasa_gun_hareket_uygula()",

                "CREATE OR REPLACE FUNCTION tup.rapor_kasa_gun_sonuc_uygula() " +
                "RETURNS trigger LANGUAGE plpgsql AS $$ " +
                "BEGIN " +
                "INSERT INTO tup.rapor_kasa_gun " +
                "(isletme_id, kasa_id, is_gunu, nakit_giris, nakit_cikis, " +
                "kart_toplam, banka_toplam, sayim_farki, satir_sayisi, " +
                "gun_durum, sayilan_tutar, beklenen_tutar, fark, guncelleme_zamani) " +
                "VALUES (NEW.isletme_id, NEW.kasa_id, NEW.is_gunu, 0, 0, 0, 0, 0, 0, " +
                "NEW.durum, NEW.sayilan_tutar, NEW.beklenen_tutar, NEW.fark, " +
                "GREATEST(NEW.olusturma_zamani, COALESCE(NEW.fark_onay_zamani, NEW.olusturma_zamani))) " +
                "ON CONFLICT (isletme_id, kasa_id, is_gunu) DO UPDATE SET " +
                "gun_durum = EXCLUDED.gun_durum, " +
                "sayilan_tutar = EXCLUDED.sayilan_tutar, " +
                "beklenen_tutar = EXCLUDED.beklenen_tutar, " +
                "fark = EXCLUDED.fark, " +
                "guncelleme_zamani = GREATEST(tup.rapor_kasa_gun.guncelleme_zamani, " +
                "EXCLUDED.guncelleme_zamani); " +
                "RETURN NEW; " +
                "END $$",
                "DROP TRIGGER IF EXISTS trg_rkg_gunsonu ON tup.gun_sonu",
                "CREATE TRIGGER trg_rkg_gunsonu AFTER INSERT OR UPDATE " +
                "ON tup.gun_sonu FOR EACH ROW " +
                "EXECUTE FUNCTION tup.rapor_kasa_gun_sonuc_uygula()",

                // Cari bakiye projection'i: (isletme, musteri) bazinda
                // borc/alacak toplami.
                "CREATE TABLE IF NOT EXISTS tup.rapor_cari_bakiye (" +
                "isletme_id uuid NOT NULL, " +
                "musteri_id uuid NOT NULL, " +
                "borc_toplam numeric(19,4) NOT NULL, " +
                "alacak_toplam numeric(19,4) NOT NULL, " +
                "satir_sayisi integer NOT NULL, " +
                "son_kayit_zamani timestamptz NOT NULL, " +
                "CONSTRAINT pk_rapor_cari_bakiye " +
                "PRIMARY KEY (isletme_id, musteri_id), " +
                "CONSTRAINT ck_rcb_sayis CHECK (satir_sayisi >= 0), " +
                "CONSTRAINT fk_rcb_musteri FOREIGN KEY (isletme_id, musteri_id) " +
                "REFERENCES tup.musteri (isletme_id, id))",

                "CREATE OR REPLACE FUNCTION tup.rapor_cari_bakiye_uygula() " +
                "RETURNS trigger LANGUAGE plpgsql AS $$ " +
                "BEGIN " +
                "INSERT INTO tup.rapor_cari_bakiye " +
                "(isletme_id, musteri_id, borc_toplam, alacak_toplam, satir_sayisi, son_kayit_zamani) " +
                "VALUES (NEW.isletme_id, NEW.musteri_id, " +
                "CASE WHEN NEW.turu = 'Borc' THEN NEW.tutar ELSE 0 END, " +
                "CASE WHEN NEW.turu = 'Alacak' THEN NEW.tutar ELSE 0 END, " +
                "1, NEW.kayit_zamani) " +
                "ON CONFLICT (isletme_id, musteri_id) DO UPDATE SET " +
                "borc_toplam = tup.rapor_cari_bakiye.borc_toplam + EXCLUDED.borc_toplam, " +
                "alacak_toplam = tup.rapor_cari_bakiye.alacak_toplam + EXCLUDED.alacak_toplam, " +
                "satir_sayisi = tup.rapor_cari_bakiye.satir_sayisi + 1, " +
                "son_kayit_zamani = GREATEST(tup.rapor_cari_bakiye.son_kayit_zamani, " +
                "EXCLUDED.son_kayit_zamani); " +
                "RETURN NEW; " +
                "END $$",
                "DROP TRIGGER IF EXISTS trg_rcb_hareket ON tup.cari_hareket",
                "CREATE TRIGGER trg_rcb_hareket AFTER INSERT " +
                "ON tup.cari_hareket FOR EACH ROW " +
                "EXECUTE FUNCTION tup.rapor_cari_bakiye_uygula()",

                // Dogrudan-yazim guard'lari deger denetimidir: derinlik 0'da
                // ancak ledger turetilmis satirla birebir ayni yazim gecer
                // (rebuild'in urettigi satirlar); drift uretebilecek her
                // yazim ve anahtar tasiymasi reddedilir. DELETE ancak
                // kaynak satiri kalmayan kovada serbesttir.
                "CREATE OR REPLACE FUNCTION tup.rapor_cari_bakiye_dogrudan_engelle() " +
                "RETURNS trigger LANGUAGE plpgsql AS $$ " +
                "DECLARE v_borc numeric; v_alacak numeric; v_sayis integer; " +
                "v_zaman timestamptz; " +
                "BEGIN " +
                "IF TG_OP = 'DELETE' THEN " +
                "SELECT count(*) INTO v_sayis FROM tup.cari_hareket h " +
                "WHERE h.isletme_id = OLD.isletme_id AND h.musteri_id = OLD.musteri_id; " +
                "IF v_sayis = 0 THEN RETURN OLD; END IF; " +
                "ELSE " +
                "IF TG_OP = 'INSERT' OR ( " +
                "NEW.isletme_id IS NOT DISTINCT FROM OLD.isletme_id AND " +
                "NEW.musteri_id IS NOT DISTINCT FROM OLD.musteri_id) THEN " +
                "SELECT COALESCE(sum(h.tutar) FILTER (WHERE h.turu = 'Borc'), 0), " +
                "COALESCE(sum(h.tutar) FILTER (WHERE h.turu = 'Alacak'), 0), " +
                "count(*), max(h.kayit_zamani) " +
                "INTO v_borc, v_alacak, v_sayis, v_zaman FROM tup.cari_hareket h " +
                "WHERE h.isletme_id = NEW.isletme_id AND h.musteri_id = NEW.musteri_id; " +
                "IF v_borc IS NOT DISTINCT FROM NEW.borc_toplam AND " +
                "v_alacak IS NOT DISTINCT FROM NEW.alacak_toplam AND " +
                "v_sayis = NEW.satir_sayisi AND " +
                "v_zaman IS NOT DISTINCT FROM NEW.son_kayit_zamani THEN " +
                "RETURN NEW; END IF; " +
                "END IF; " +
                "END IF; " +
                "RAISE EXCEPTION 'rapor_cari_bakiye yalniz cari_hareket uzerinden yazilir'; " +
                "END $$",
                "DROP TRIGGER IF EXISTS trg_rcb_dogrudan ON tup.rapor_cari_bakiye",
                "CREATE TRIGGER trg_rcb_dogrudan BEFORE INSERT OR UPDATE OR DELETE " +
                "ON tup.rapor_cari_bakiye FOR EACH ROW WHEN (pg_trigger_depth() = 0) " +
                "EXECUTE FUNCTION tup.rapor_cari_bakiye_dogrudan_engelle()",
                "DROP TRIGGER IF EXISTS trg_rcb_truncate ON tup.rapor_cari_bakiye",
                "CREATE TRIGGER trg_rcb_truncate BEFORE TRUNCATE " +
                "ON tup.rapor_cari_bakiye FOR EACH STATEMENT " +
                "EXECUTE FUNCTION tup.append_only_engelle()",

                "CREATE OR REPLACE FUNCTION tup.rapor_kasa_gun_dogrudan_engelle() " +
                "RETURNS trigger LANGUAGE plpgsql AS $$ " +
                "DECLARE v_ng numeric; v_nc numeric; v_kart numeric; v_banka numeric; " +
                "v_fark numeric; v_sayis integer; v_zaman timestamptz; " +
                "v_durum varchar; v_sayilan numeric; v_beklenen numeric; v_gsfark numeric; " +
                "BEGIN " +
                "IF TG_OP = 'DELETE' THEN " +
                "SELECT count(*) INTO v_sayis FROM tup.kasa_hareket h " +
                "WHERE h.isletme_id = OLD.isletme_id AND h.kasa_id = OLD.kasa_id " +
                "AND h.is_gunu = OLD.is_gunu; " +
                "IF v_sayis = 0 AND NOT EXISTS ( " +
                "SELECT 1 FROM tup.gun_sonu g WHERE g.isletme_id = OLD.isletme_id " +
                "AND g.kasa_id = OLD.kasa_id AND g.is_gunu = OLD.is_gunu) " +
                "THEN RETURN OLD; END IF; " +
                "ELSE " +
                "IF TG_OP = 'INSERT' OR ( " +
                "NEW.isletme_id IS NOT DISTINCT FROM OLD.isletme_id AND " +
                "NEW.kasa_id IS NOT DISTINCT FROM OLD.kasa_id AND " +
                "NEW.is_gunu IS NOT DISTINCT FROM OLD.is_gunu) THEN " +
                "SELECT COALESCE(sum(h.tutar) FILTER (WHERE h.yon = 'Giris' " +
                "AND h.turu <> 'SayimFarki' AND (h.odeme_turu IS NULL OR h.odeme_turu = 'Nakit')), 0), " +
                "COALESCE(sum(h.tutar) FILTER (WHERE h.yon = 'Cikis' " +
                "AND h.turu <> 'SayimFarki' AND (h.odeme_turu IS NULL OR h.odeme_turu = 'Nakit')), 0), " +
                "COALESCE(sum(h.tutar) FILTER (WHERE h.odeme_turu = 'Kart'), 0), " +
                "COALESCE(sum(h.tutar) FILTER (WHERE h.odeme_turu = 'Banka'), 0), " +
                "COALESCE(sum(CASE WHEN h.yon = 'Giris' THEN h.tutar ELSE -h.tutar END) " +
                "FILTER (WHERE h.turu = 'SayimFarki'), 0), " +
                "count(*), max(h.kayit_zamani) " +
                "INTO v_ng, v_nc, v_kart, v_banka, v_fark, v_sayis, v_zaman " +
                "FROM tup.kasa_hareket h " +
                "WHERE h.isletme_id = NEW.isletme_id AND h.kasa_id = NEW.kasa_id " +
                "AND h.is_gunu = NEW.is_gunu; " +
                "SELECT g.durum, g.sayilan_tutar, g.beklenen_tutar, g.fark " +
                "INTO v_durum, v_sayilan, v_beklenen, v_gsfark FROM tup.gun_sonu g " +
                "WHERE g.isletme_id = NEW.isletme_id AND g.kasa_id = NEW.kasa_id " +
                "AND g.is_gunu = NEW.is_gunu; " +
                "v_zaman := GREATEST(v_zaman, ( " +
                "SELECT GREATEST(g.olusturma_zamani, COALESCE(g.fark_onay_zamani, g.olusturma_zamani)) " +
                "FROM tup.gun_sonu g WHERE g.isletme_id = NEW.isletme_id " +
                "AND g.kasa_id = NEW.kasa_id AND g.is_gunu = NEW.is_gunu)); " +
                "IF v_ng IS NOT DISTINCT FROM NEW.nakit_giris AND " +
                "v_nc IS NOT DISTINCT FROM NEW.nakit_cikis AND " +
                "v_kart IS NOT DISTINCT FROM NEW.kart_toplam AND " +
                "v_banka IS NOT DISTINCT FROM NEW.banka_toplam AND " +
                "v_fark IS NOT DISTINCT FROM NEW.sayim_farki AND " +
                "v_sayis = NEW.satir_sayisi AND " +
                "v_durum IS NOT DISTINCT FROM NEW.gun_durum AND " +
                "v_sayilan IS NOT DISTINCT FROM NEW.sayilan_tutar AND " +
                "v_beklenen IS NOT DISTINCT FROM NEW.beklenen_tutar AND " +
                "v_gsfark IS NOT DISTINCT FROM NEW.fark AND " +
                "v_zaman IS NOT DISTINCT FROM NEW.guncelleme_zamani THEN " +
                "RETURN NEW; END IF; " +
                "END IF; " +
                "END IF; " +
                "RAISE EXCEPTION 'rapor_kasa_gun yalniz kasa_hareket ve gun_sonu uzerinden yazilir'; " +
                "END $$",
                "DROP TRIGGER IF EXISTS trg_rkg_dogrudan ON tup.rapor_kasa_gun",
                "CREATE TRIGGER trg_rkg_dogrudan BEFORE INSERT OR UPDATE OR DELETE " +
                "ON tup.rapor_kasa_gun FOR EACH ROW WHEN (pg_trigger_depth() = 0) " +
                "EXECUTE FUNCTION tup.rapor_kasa_gun_dogrudan_engelle()",
                "DROP TRIGGER IF EXISTS trg_rkg_truncate ON tup.rapor_kasa_gun",
                "CREATE TRIGGER trg_rkg_truncate BEFORE TRUNCATE " +
                "ON tup.rapor_kasa_gun FOR EACH STATEMENT " +
                "EXECUTE FUNCTION tup.append_only_engelle()",

                // Rebuild fonksiyonlari deterministiktir: SHARE ROW
                // EXCLUSIVE kilit kaynak tablolari dondurur, ayni
                // ledger'dan ayni projection uretilir (zaman damgasi
                // kaynak satirlardan turetilir, now() kullanilmaz).
                "CREATE OR REPLACE FUNCTION tup.rapor_cari_bakiye_rebuild(p_isletme_id uuid) " +
                "RETURNS void LANGUAGE plpgsql AS $$ " +
                "BEGIN " +
                "LOCK TABLE tup.cari_hareket IN SHARE ROW EXCLUSIVE MODE; " +
                "DELETE FROM tup.rapor_cari_bakiye b " +
                "WHERE b.isletme_id = p_isletme_id AND NOT EXISTS ( " +
                "SELECT 1 FROM tup.cari_hareket h WHERE h.isletme_id = b.isletme_id " +
                "AND h.musteri_id = b.musteri_id); " +
                "INSERT INTO tup.rapor_cari_bakiye " +
                "(isletme_id, musteri_id, borc_toplam, alacak_toplam, satir_sayisi, son_kayit_zamani) " +
                "SELECT h.isletme_id, h.musteri_id, " +
                "COALESCE(sum(h.tutar) FILTER (WHERE h.turu = 'Borc'), 0), " +
                "COALESCE(sum(h.tutar) FILTER (WHERE h.turu = 'Alacak'), 0), " +
                "count(*), max(h.kayit_zamani) " +
                "FROM tup.cari_hareket h WHERE h.isletme_id = p_isletme_id " +
                "GROUP BY h.isletme_id, h.musteri_id " +
                "ON CONFLICT (isletme_id, musteri_id) DO UPDATE SET " +
                "borc_toplam = EXCLUDED.borc_toplam, " +
                "alacak_toplam = EXCLUDED.alacak_toplam, " +
                "satir_sayisi = EXCLUDED.satir_sayisi, " +
                "son_kayit_zamani = EXCLUDED.son_kayit_zamani; " +
                "END $$",

                "CREATE OR REPLACE FUNCTION tup.rapor_kasa_gun_rebuild(p_isletme_id uuid) " +
                "RETURNS void LANGUAGE plpgsql AS $$ " +
                "BEGIN " +
                "LOCK TABLE tup.kasa_hareket IN SHARE ROW EXCLUSIVE MODE; " +
                "LOCK TABLE tup.gun_sonu IN SHARE ROW EXCLUSIVE MODE; " +
                "DELETE FROM tup.rapor_kasa_gun b " +
                "WHERE b.isletme_id = p_isletme_id AND NOT EXISTS ( " +
                "SELECT 1 FROM tup.kasa_hareket h WHERE h.isletme_id = b.isletme_id " +
                "AND h.kasa_id = b.kasa_id AND h.is_gunu = b.is_gunu " +
                "UNION ALL " +
                "SELECT 1 FROM tup.gun_sonu g WHERE g.isletme_id = b.isletme_id " +
                "AND g.kasa_id = b.kasa_id AND g.is_gunu = b.is_gunu); " +
                // Tek INSERT: hareket ve gun-sonu anahtarlarinin
                // union'indan — iki kollu yazim anahtar kesisimlerini
                // dusurmez/sifirlamaz.
                "INSERT INTO tup.rapor_kasa_gun " +
                "(isletme_id, kasa_id, is_gunu, nakit_giris, nakit_cikis, " +
                "kart_toplam, banka_toplam, sayim_farki, satir_sayisi, " +
                "gun_durum, sayilan_tutar, beklenen_tutar, fark, guncelleme_zamani) " +
                "SELECT COALESCE(k.isletme_id, g.isletme_id), " +
                "COALESCE(k.kasa_id, g.kasa_id), COALESCE(k.is_gunu, g.is_gunu), " +
                "COALESCE(k.nakit_giris, 0), COALESCE(k.nakit_cikis, 0), " +
                "COALESCE(k.kart_toplam, 0), COALESCE(k.banka_toplam, 0), " +
                "COALESCE(k.sayim_farki, 0), COALESCE(k.satir_sayisi, 0), " +
                "g.durum, g.sayilan_tutar, g.beklenen_tutar, g.fark, " +
                "GREATEST(k.son_zaman, " +
                "GREATEST(g.olusturma_zamani, COALESCE(g.fark_onay_zamani, g.olusturma_zamani))) " +
                "FROM ( " +
                "SELECT h.isletme_id, h.kasa_id, h.is_gunu, " +
                "COALESCE(sum(h.tutar) FILTER (WHERE h.yon = 'Giris' " +
                "AND h.turu <> 'SayimFarki' AND (h.odeme_turu IS NULL OR h.odeme_turu = 'Nakit')), 0) AS nakit_giris, " +
                "COALESCE(sum(h.tutar) FILTER (WHERE h.yon = 'Cikis' " +
                "AND h.turu <> 'SayimFarki' AND (h.odeme_turu IS NULL OR h.odeme_turu = 'Nakit')), 0) AS nakit_cikis, " +
                "COALESCE(sum(h.tutar) FILTER (WHERE h.odeme_turu = 'Kart'), 0) AS kart_toplam, " +
                "COALESCE(sum(h.tutar) FILTER (WHERE h.odeme_turu = 'Banka'), 0) AS banka_toplam, " +
                "COALESCE(sum(CASE WHEN h.yon = 'Giris' THEN h.tutar ELSE -h.tutar END) " +
                "FILTER (WHERE h.turu = 'SayimFarki'), 0) AS sayim_farki, " +
                "count(*) AS satir_sayisi, max(h.kayit_zamani) AS son_zaman " +
                "FROM tup.kasa_hareket h WHERE h.isletme_id = p_isletme_id " +
                "GROUP BY h.isletme_id, h.kasa_id, h.is_gunu) k " +
                "FULL OUTER JOIN tup.gun_sonu g ON g.isletme_id = k.isletme_id " +
                "AND g.kasa_id = k.kasa_id AND g.is_gunu = k.is_gunu " +
                "WHERE COALESCE(k.isletme_id, g.isletme_id) = p_isletme_id " +
                "ON CONFLICT (isletme_id, kasa_id, is_gunu) DO UPDATE SET " +
                "nakit_giris = EXCLUDED.nakit_giris, " +
                "nakit_cikis = EXCLUDED.nakit_cikis, " +
                "kart_toplam = EXCLUDED.kart_toplam, " +
                "banka_toplam = EXCLUDED.banka_toplam, " +
                "sayim_farki = EXCLUDED.sayim_farki, " +
                "satir_sayisi = EXCLUDED.satir_sayisi, " +
                "gun_durum = EXCLUDED.gun_durum, " +
                "sayilan_tutar = EXCLUDED.sayilan_tutar, " +
                "beklenen_tutar = EXCLUDED.beklenen_tutar, " +
                "fark = EXCLUDED.fark, " +
                "guncelleme_zamani = EXCLUDED.guncelleme_zamani; " +
                "END $$",

                // Reconciliation calisma kaydi — stok_uyum kalibi.
                "CREATE TABLE IF NOT EXISTS tup.rapor_uyum (" +
                "id uuid NOT NULL, " +
                "isletme_id uuid NOT NULL, " +
                "kaynak varchar(16) NOT NULL, " +
                "drift_var boolean NOT NULL, " +
                "kalem_sayisi integer NOT NULL, " +
                "onarildi boolean NOT NULL, " +
                "detay varchar(4000) NOT NULL, " +
                "calisma_zamani timestamptz NOT NULL, " +
                "CONSTRAINT pk_rapor_uyum PRIMARY KEY (id), " +
                "CONSTRAINT ck_ru_kaynak CHECK (kaynak IN ('kasa_gun', 'cari_bakiye')), " +
                "CONSTRAINT ck_ru_kalem CHECK (kalem_sayisi >= 0), " +
                "CONSTRAINT ck_ru_drift_tutarli CHECK (drift_var = (kalem_sayisi > 0)), " +
                "CONSTRAINT ck_ru_onarim CHECK (onarildi = false OR drift_var), " +
                "CONSTRAINT fk_ru_isletme FOREIGN KEY (isletme_id) " +
                "REFERENCES tup.isletme (id))",
                "CREATE INDEX IF NOT EXISTS ix_rapor_uyum_isletme " +
                "ON tup.rapor_uyum (isletme_id, calisma_zamani)",
                "DROP TRIGGER IF EXISTS trg_rapor_uyum_append_only ON tup.rapor_uyum",
                "CREATE TRIGGER trg_rapor_uyum_append_only BEFORE UPDATE OR DELETE " +
                "ON tup.rapor_uyum FOR EACH ROW EXECUTE FUNCTION tup.append_only_engelle()",
                "DROP TRIGGER IF EXISTS trg_rapor_uyum_truncate ON tup.rapor_uyum",
                "CREATE TRIGGER trg_rapor_uyum_truncate BEFORE TRUNCATE " +
                "ON tup.rapor_uyum FOR EACH STATEMENT EXECUTE FUNCTION tup.append_only_engelle()",

                // Backfill: kaynak tablolar onceki surumlerden geldigi icin
                // mevcut tenant'larda tarihsel satirlar vardir; trigger'lar
                // yalniz sonraki yazimlari besler. Migration, deterministik
                // rebuild fonksiyonlarini her isletme icin bir kez
                // calistirarak projection'i aninda dogru hale getirir.
                // Rebuild'in urettigi satirlar ledger-turetilmis oldugundan
                // deger-denetimli direct-write guard'indan gecer.
                "SELECT tup.rapor_kasa_gun_rebuild(i.id) FROM tup.isletme i",
                "SELECT tup.rapor_cari_bakiye_rebuild(i.id) FROM tup.isletme i",
            ]),

        // TBP-183 / SOT-ACC-002: onceki surum kart/banka tutarini yonsuz
        // topluyordu; ters satir orijinalini geri almak yerine ikiye
        // katliyordu ve gun sonu kirilimiyla celisiyordu. Kural artik
        // gun sonuyla aynidir: Giris +tutar, Cikis -tutar.
        new TenantMigrationAdimi(
            RaporKasaNetSurumu,
            [
                "CREATE OR REPLACE FUNCTION tup.rapor_kasa_gun_hareket_uygula() " +
                "RETURNS trigger LANGUAGE plpgsql AS $$ " +
                "DECLARE v_net numeric; " +
                "BEGIN " +
                "v_net := CASE WHEN NEW.yon = 'Giris' THEN NEW.tutar ELSE -NEW.tutar END; " +
                "INSERT INTO tup.rapor_kasa_gun " +
                "(isletme_id, kasa_id, is_gunu, nakit_giris, nakit_cikis, " +
                "kart_toplam, banka_toplam, sayim_farki, satir_sayisi, guncelleme_zamani) " +
                "VALUES (NEW.isletme_id, NEW.kasa_id, NEW.is_gunu, " +
                "CASE WHEN NEW.yon = 'Giris' AND NEW.turu <> 'SayimFarki' " +
                "AND (NEW.odeme_turu IS NULL OR NEW.odeme_turu = 'Nakit') " +
                "THEN NEW.tutar ELSE 0 END, " +
                "CASE WHEN NEW.yon = 'Cikis' AND NEW.turu <> 'SayimFarki' " +
                "AND (NEW.odeme_turu IS NULL OR NEW.odeme_turu = 'Nakit') " +
                "THEN NEW.tutar ELSE 0 END, " +
                "CASE WHEN NEW.odeme_turu = 'Kart' THEN v_net ELSE 0 END, " +
                "CASE WHEN NEW.odeme_turu = 'Banka' THEN v_net ELSE 0 END, " +
                "CASE WHEN NEW.turu = 'SayimFarki' THEN v_net ELSE 0 END, " +
                "1, NEW.kayit_zamani) " +
                "ON CONFLICT (isletme_id, kasa_id, is_gunu) DO UPDATE SET " +
                "nakit_giris = tup.rapor_kasa_gun.nakit_giris + EXCLUDED.nakit_giris, " +
                "nakit_cikis = tup.rapor_kasa_gun.nakit_cikis + EXCLUDED.nakit_cikis, " +
                "kart_toplam = tup.rapor_kasa_gun.kart_toplam + EXCLUDED.kart_toplam, " +
                "banka_toplam = tup.rapor_kasa_gun.banka_toplam + EXCLUDED.banka_toplam, " +
                "sayim_farki = tup.rapor_kasa_gun.sayim_farki + EXCLUDED.sayim_farki, " +
                "satir_sayisi = tup.rapor_kasa_gun.satir_sayisi + 1, " +
                "guncelleme_zamani = GREATEST(tup.rapor_kasa_gun.guncelleme_zamani, " +
                "EXCLUDED.guncelleme_zamani); " +
                "RETURN NEW; " +
                "END $$",

                // Ledger'dan beklenen kovayi hesaplar — rebuild ve
                // dogrudan-yazim guard'i ayni fonksiyonu kullanir;
                // iki kaynak kural uretmez (rapor_satis_gun kalibi).
                "CREATE OR REPLACE FUNCTION tup.rapor_kasa_gun_beklenen( " +
                "p_isletme_id uuid, p_kasa_id uuid, p_gun date) " +
                "RETURNS TABLE (nakit_giris numeric, nakit_cikis numeric, " +
                "kart_toplam numeric, banka_toplam numeric, sayim_farki numeric, " +
                "satir_sayisi integer, gun_durum varchar, sayilan_tutar numeric, " +
                "beklenen_tutar numeric, fark numeric, guncelleme_zamani timestamptz) " +
                "LANGUAGE sql STABLE AS $$ " +
                "SELECT k.nakit_giris, k.nakit_cikis, k.kart_toplam, k.banka_toplam, " +
                "k.sayim_farki, k.satir_sayisi, " +
                "g.durum, g.sayilan_tutar, g.beklenen_tutar, g.fark, " +
                "GREATEST(k.son_zaman, g.olusturma_zamani, g.fark_onay_zamani) " +
                "FROM (SELECT " +
                "COALESCE(sum(h.tutar) FILTER (WHERE h.yon = 'Giris' AND h.turu <> 'SayimFarki' " +
                "AND (h.odeme_turu IS NULL OR h.odeme_turu = 'Nakit')), 0) AS nakit_giris, " +
                "COALESCE(sum(h.tutar) FILTER (WHERE h.yon = 'Cikis' AND h.turu <> 'SayimFarki' " +
                "AND (h.odeme_turu IS NULL OR h.odeme_turu = 'Nakit')), 0) AS nakit_cikis, " +
                "COALESCE(sum(n.net) FILTER (WHERE h.odeme_turu = 'Kart'), 0) AS kart_toplam, " +
                "COALESCE(sum(n.net) FILTER (WHERE h.odeme_turu = 'Banka'), 0) AS banka_toplam, " +
                "COALESCE(sum(n.net) FILTER (WHERE h.turu = 'SayimFarki'), 0) AS sayim_farki, " +
                "count(*)::int AS satir_sayisi, max(h.kayit_zamani) AS son_zaman " +
                "FROM tup.kasa_hareket h " +
                "CROSS JOIN LATERAL (SELECT CASE WHEN h.yon = 'Giris' " +
                "THEN h.tutar ELSE -h.tutar END AS net) n " +
                "WHERE h.isletme_id = p_isletme_id AND h.kasa_id = p_kasa_id " +
                "AND h.is_gunu = p_gun) k " +
                "LEFT JOIN tup.gun_sonu g ON g.isletme_id = p_isletme_id " +
                "AND g.kasa_id = p_kasa_id AND g.is_gunu = p_gun $$",
                "CREATE OR REPLACE FUNCTION tup.rapor_kasa_gun_dogrudan_engelle() " +
                "RETURNS trigger LANGUAGE plpgsql AS $$ " +
                "DECLARE e record; v_zaman timestamptz; " +
                "BEGIN " +
                "IF TG_OP = 'DELETE' THEN " +
                "SELECT b.guncelleme_zamani INTO v_zaman FROM " +
                "tup.rapor_kasa_gun_beklenen(OLD.isletme_id, OLD.kasa_id, OLD.is_gunu) b; " +
                "IF v_zaman IS NULL THEN RETURN OLD; END IF; " +
                "ELSIF TG_OP = 'INSERT' OR ( " +
                "NEW.isletme_id IS NOT DISTINCT FROM OLD.isletme_id AND " +
                "NEW.kasa_id IS NOT DISTINCT FROM OLD.kasa_id AND " +
                "NEW.is_gunu IS NOT DISTINCT FROM OLD.is_gunu) THEN " +
                "SELECT * INTO e FROM tup.rapor_kasa_gun_beklenen( " +
                "NEW.isletme_id, NEW.kasa_id, NEW.is_gunu); " +
                "IF e.nakit_giris IS NOT DISTINCT FROM NEW.nakit_giris AND " +
                "e.nakit_cikis IS NOT DISTINCT FROM NEW.nakit_cikis AND " +
                "e.kart_toplam IS NOT DISTINCT FROM NEW.kart_toplam AND " +
                "e.banka_toplam IS NOT DISTINCT FROM NEW.banka_toplam AND " +
                "e.sayim_farki IS NOT DISTINCT FROM NEW.sayim_farki AND " +
                "e.satir_sayisi = NEW.satir_sayisi AND " +
                "e.gun_durum IS NOT DISTINCT FROM NEW.gun_durum AND " +
                "e.sayilan_tutar IS NOT DISTINCT FROM NEW.sayilan_tutar AND " +
                "e.beklenen_tutar IS NOT DISTINCT FROM NEW.beklenen_tutar AND " +
                "e.fark IS NOT DISTINCT FROM NEW.fark AND " +
                "e.guncelleme_zamani IS NOT DISTINCT FROM NEW.guncelleme_zamani THEN " +
                "RETURN NEW; END IF; " +
                "END IF; " +
                "RAISE EXCEPTION 'rapor_kasa_gun yalniz kasa_hareket ve gun_sonu uzerinden yazilir'; " +
                "END $$",

                // Deterministik: kaynak tablolar kilitlenir, zaman
                // damgasi kaynak satirlardan turetilir (now() yok).
                "CREATE OR REPLACE FUNCTION tup.rapor_kasa_gun_rebuild(p_isletme_id uuid) " +
                "RETURNS void LANGUAGE plpgsql AS $$ " +
                "BEGIN " +
                "LOCK TABLE tup.kasa_hareket IN SHARE ROW EXCLUSIVE MODE; " +
                "LOCK TABLE tup.gun_sonu IN SHARE ROW EXCLUSIVE MODE; " +
                "DELETE FROM tup.rapor_kasa_gun b " +
                "WHERE b.isletme_id = p_isletme_id AND ( " +
                "SELECT e.guncelleme_zamani FROM tup.rapor_kasa_gun_beklenen( " +
                "b.isletme_id, b.kasa_id, b.is_gunu) e) IS NULL; " +
                "INSERT INTO tup.rapor_kasa_gun " +
                "(isletme_id, kasa_id, is_gunu, nakit_giris, nakit_cikis, " +
                "kart_toplam, banka_toplam, sayim_farki, satir_sayisi, " +
                "gun_durum, sayilan_tutar, beklenen_tutar, fark, guncelleme_zamani) " +
                "SELECT p_isletme_id, a.kasa_id, a.is_gunu, e.nakit_giris, e.nakit_cikis, " +
                "e.kart_toplam, e.banka_toplam, e.sayim_farki, e.satir_sayisi, " +
                "e.gun_durum, e.sayilan_tutar, e.beklenen_tutar, e.fark, e.guncelleme_zamani " +
                "FROM (SELECT h.kasa_id, h.is_gunu FROM tup.kasa_hareket h " +
                "WHERE h.isletme_id = p_isletme_id " +
                "UNION " +
                "SELECT g.kasa_id, g.is_gunu FROM tup.gun_sonu g " +
                "WHERE g.isletme_id = p_isletme_id) a " +
                "CROSS JOIN LATERAL tup.rapor_kasa_gun_beklenen( " +
                "p_isletme_id, a.kasa_id, a.is_gunu) e " +
                "ON CONFLICT (isletme_id, kasa_id, is_gunu) DO UPDATE SET " +
                "nakit_giris = EXCLUDED.nakit_giris, " +
                "nakit_cikis = EXCLUDED.nakit_cikis, " +
                "kart_toplam = EXCLUDED.kart_toplam, " +
                "banka_toplam = EXCLUDED.banka_toplam, " +
                "sayim_farki = EXCLUDED.sayim_farki, " +
                "satir_sayisi = EXCLUDED.satir_sayisi, " +
                "gun_durum = EXCLUDED.gun_durum, " +
                "sayilan_tutar = EXCLUDED.sayilan_tutar, " +
                "beklenen_tutar = EXCLUDED.beklenen_tutar, " +
                "fark = EXCLUDED.fark, " +
                "guncelleme_zamani = EXCLUDED.guncelleme_zamani; " +
                "END $$",

                // Rapor sozlesmesi 3.3: rebuild'in degistirecegi her deger
                // once rapor_uyum'a yazilir (detay bicimi uyumlastiriciyla
                // ayni). Kilit, karsilastirma ile rebuild'i ayni ledger'a
                // baglar; fark yoksa kayit olusmaz.
                "LOCK TABLE tup.kasa_hareket, tup.gun_sonu IN SHARE ROW EXCLUSIVE MODE",
                "INSERT INTO tup.rapor_uyum (id, isletme_id, kaynak, drift_var, " +
                "kalem_sayisi, onarildi, detay, calisma_zamani) " +
                "SELECT gen_random_uuid(), f.isletme_id, 'kasa_gun', true, count(*)::int, true, " +
                "string_agg(f.kalem, '; ' ORDER BY f.sira) FILTER (WHERE f.uzunluk <= 3900) || " +
                "CASE WHEN bool_or(f.uzunluk > 3900) THEN " +
                "' +' || count(*) FILTER (WHERE f.uzunluk > 3900) || ' fark daha' ELSE '' END, " +
                "now() " +
                "FROM (SELECT k.isletme_id, k.kalem, row_number() OVER s AS sira, " +
                "sum(length(k.kalem) + 2) OVER s AS uzunluk " +
                "FROM (SELECT r.isletme_id, r.kasa_id, r.is_gunu, y.alan, " +
                "'kasa_gun:' || r.kasa_id || ':' || to_char(r.is_gunu, 'YYYY-MM-DD') || ':' || " +
                "y.alan || ' ' || COALESCE(to_jsonb(r) ->> y.alan, 'NULL') || '->' || " +
                "COALESCE(y.deger #>> '{}', 'NULL') AS kalem " +
                "FROM tup.rapor_kasa_gun r " +
                "CROSS JOIN LATERAL tup.rapor_kasa_gun_beklenen( " +
                "r.isletme_id, r.kasa_id, r.is_gunu) e " +
                "CROSS JOIN LATERAL jsonb_each(to_jsonb(e)) y(alan, deger) " +
                "WHERE (to_jsonb(r) -> y.alan) IS DISTINCT FROM y.deger) k " +
                "WINDOW s AS (PARTITION BY k.isletme_id " +
                "ORDER BY k.is_gunu, k.kasa_id, k.alan)) f " +
                "GROUP BY f.isletme_id",

                // Onceki surumde yonsuz birikmis satirlar ledger'dan
                // yeniden uretilir; guard yeni kuralla gecer.
                "SELECT tup.rapor_kasa_gun_rebuild(i.id) FROM tup.isletme i",
            ]),
        // TBP-185: transactional outbox. Kaynak state ile ayni
        // transaction'da yazilir; yalniz ADR-014 ortak metadata'sini tasir.
        new TenantMigrationAdimi(
            GunSonuOlaySurumu,
            [
                "CREATE TABLE IF NOT EXISTS tup.gun_sonu_olay (" +
                "message_id uuid CONSTRAINT pk_gun_sonu_olay PRIMARY KEY, " +
                "isletme_id uuid NOT NULL, " +
                "olay_adi varchar(80) NOT NULL, " +
                "schema_revision integer NOT NULL, " +
                "correlation_id varchar(100) NOT NULL, " +
                "causation_id varchar(100) NOT NULL, " +
                "kaynak_id uuid NOT NULL, " +
                "kaynak_version integer NOT NULL, " +
                "olustugu_zaman timestamptz NOT NULL, " +
                "CONSTRAINT ck_gun_sonu_olay_id_v7 CHECK (uuid_extract_version(message_id) = 7), " +
                "CONSTRAINT ck_gun_sonu_olay_surum CHECK (schema_revision >= 1 AND kaynak_version >= 1), " +
                "CONSTRAINT fk_gun_sonu_olay_isletme FOREIGN KEY (isletme_id) " +
                "REFERENCES tup.isletme (id), " +
                "CONSTRAINT ux_gun_sonu_olay_kaynak " +
                "UNIQUE (isletme_id, olay_adi, kaynak_id, kaynak_version))",

                "DROP TRIGGER IF EXISTS trg_gun_sonu_olay_append_only ON tup.gun_sonu_olay",

                "CREATE TRIGGER trg_gun_sonu_olay_append_only BEFORE UPDATE OR DELETE " +
                "ON tup.gun_sonu_olay FOR EACH ROW EXECUTE FUNCTION tup.append_only_engelle()",

                "DROP TRIGGER IF EXISTS trg_gun_sonu_olay_truncate ON tup.gun_sonu_olay",

                "CREATE TRIGGER trg_gun_sonu_olay_truncate BEFORE TRUNCATE " +
                "ON tup.gun_sonu_olay FOR EACH STATEMENT EXECUTE FUNCTION tup.append_only_engelle()",
            ]),
    ];
}
