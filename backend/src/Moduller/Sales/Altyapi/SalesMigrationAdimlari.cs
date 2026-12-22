using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Sales.Altyapi;

// TBP-119 / SOT-SAL-001..002 / Satis-POS sozlesmesi: Sales'in tup semasi
// DDL adimlari — diger modul kataloglariyla ayni kalip;
// SqlTenantMigrationUygulayici forward-only ve idempotent uygular.
// musteri/tup_turu/ters referanslari ayni tenant DB icindeki sahip modul
// tablolarina bilesik FK tasir (sahiplik kurali yalniz yazma yetkisini
// sinirlar).
public static class SalesMigrationAdimlari
{
    public const string SatisSemaSurumu = "20261219120000_SatisSema";

    public const string SatisDepozitoSurumu = "20261219220000_SatisDepozito";

    public const string SatisDegisimSurumu = "20261220080000_SatisDegisimKarari";

    public const string SatisFiyatYetkiSurumu = "20261221200000_SatisFiyatYetki";

    public const string SatisRaporSurumu = "20261222150000_SatisRapor";

    public static readonly IReadOnlyList<TenantMigrationAdimi> Adimlar =
    [
        new TenantMigrationAdimi(
            SatisSemaSurumu,
            [
                // SOT-SAL-001: satis aggregate basligi — kapali durum
                // kumesi, belge no, idempotency anahtari + istek ozeti,
                // reversal baglantisi (ters_satis_id, TBP-125).
                "CREATE TABLE IF NOT EXISTS tup.satis (" +
                "id uuid CONSTRAINT pk_satis PRIMARY KEY, " +
                "isletme_id uuid NOT NULL, " +
                "musteri_id uuid, " +
                "belge_no varchar(16), " +
                "durum varchar(12) NOT NULL, " +
                "genel_toplam numeric(19,4) NOT NULL, " +
                "idempotency_key varchar(128) NOT NULL, " +
                "istek_ozeti varchar(64) NOT NULL, " +
                "ters_satis_id uuid, " +
                "olusturma_zamani timestamptz NOT NULL, " +
                "tamamlanma_zamani timestamptz, " +
                "iptal_zamani timestamptz, " +
                "ters_zamani timestamptz, " +
                "CONSTRAINT ck_satis_id_v7 CHECK (uuid_extract_version(id) = 7), " +
                "CONSTRAINT ck_satis_durum " +
                "CHECK (durum IN ('Taslak', 'Tamamlandi', 'Iptal', 'Ters')), " +
                "CONSTRAINT ck_satis_toplam CHECK (genel_toplam >= 0), " +
                "CONSTRAINT ck_satis_idempotency " +
                "CHECK (char_length(btrim(idempotency_key, E' \t\n\r\f\v')) BETWEEN 1 AND 128), " +
                "CONSTRAINT ck_satis_zamanlar CHECK (" +
                "(durum <> 'Taslak' OR (belge_no IS NULL AND tamamlanma_zamani IS NULL AND " +
                "iptal_zamani IS NULL AND ters_zamani IS NULL AND ters_satis_id IS NULL)) AND " +
                "(durum <> 'Tamamlandi' OR (belge_no IS NOT NULL AND tamamlanma_zamani IS NOT NULL AND " +
                "iptal_zamani IS NULL AND ters_zamani IS NULL)) AND " +
                "(durum <> 'Iptal' OR iptal_zamani IS NOT NULL) AND " +
                "(durum <> 'Ters' OR (ters_zamani IS NOT NULL AND ters_satis_id IS NOT NULL)) AND " +
                "(tamamlanma_zamani IS NULL OR tamamlanma_zamani >= olusturma_zamani) AND " +
                "(iptal_zamani IS NULL OR iptal_zamani >= olusturma_zamani) AND " +
                "(ters_zamani IS NULL OR ters_zamani >= tamamlanma_zamani)), " +
                "CONSTRAINT fk_satis_isletme FOREIGN KEY (isletme_id) " +
                "REFERENCES tup.isletme(id), " +
                "CONSTRAINT fk_satis_musteri FOREIGN KEY (isletme_id, musteri_id) " +
                "REFERENCES tup.musteri (isletme_id, id))",

                "CREATE INDEX IF NOT EXISTS ix_satis_isletme_id " +
                "ON tup.satis (isletme_id)",

                // Bilesik FK hedefleri (satis_kalemi/odeme/ters self-FK).
                "CREATE UNIQUE INDEX IF NOT EXISTS ux_satis_isletme_id " +
                "ON tup.satis (isletme_id, id)",

                // Atomik idempotency claim'i — ayni anahtar ikinci
                // mantiksal satisi veri katmaninda reddeder.
                "CREATE UNIQUE INDEX IF NOT EXISTS ux_satis_idempotency " +
                "ON tup.satis (isletme_id, idempotency_key)",

                "CREATE UNIQUE INDEX IF NOT EXISTS ux_satis_belge_no " +
                "ON tup.satis (isletme_id, belge_no) " +
                "WHERE belge_no IS NOT NULL",

                // SOT-SAL-002: orijinal satisin tek aktif reversal'i.
                "CREATE UNIQUE INDEX IF NOT EXISTS ux_satis_ters_tek " +
                "ON tup.satis (ters_satis_id) " +
                "WHERE ters_satis_id IS NOT NULL",

                "ALTER TABLE tup.satis " +
                "ADD CONSTRAINT fk_satis_ters FOREIGN KEY (isletme_id, ters_satis_id) " +
                "REFERENCES tup.satis (isletme_id, id)",

                // Satis kalemleri — fiyat snapshot'i satis aninda
                // kopyalanir; bos_iade_miktari parasal etki uretmez.
                "CREATE TABLE IF NOT EXISTS tup.satis_kalemi (" +
                "satis_id uuid NOT NULL, " +
                "sira integer NOT NULL, " +
                "isletme_id uuid NOT NULL, " +
                "tup_turu_id uuid NOT NULL, " +
                "miktar integer NOT NULL, " +
                "bos_iade_miktari integer NOT NULL DEFAULT 0, " +
                "birim_fiyat numeric(19,4) NOT NULL, " +
                "tutar numeric(19,4) NOT NULL, " +
                "CONSTRAINT pk_satis_kalemi PRIMARY KEY (satis_id, sira), " +
                "CONSTRAINT ck_skalem_sira CHECK (sira >= 1), " +
                "CONSTRAINT ck_skalem_miktar CHECK (miktar > 0), " +
                "CONSTRAINT ck_skalem_bos_iade CHECK (bos_iade_miktari >= 0), " +
                "CONSTRAINT ck_skalem_birim_fiyat CHECK (birim_fiyat >= 0), " +
                "CONSTRAINT ck_skalem_tutar CHECK (tutar = miktar * birim_fiyat), " +
                "CONSTRAINT fk_skalem_isletme FOREIGN KEY (isletme_id) " +
                "REFERENCES tup.isletme(id), " +
                "CONSTRAINT fk_skalem_satis FOREIGN KEY (isletme_id, satis_id) " +
                "REFERENCES tup.satis (isletme_id, id), " +
                "CONSTRAINT fk_skalem_tup_turu FOREIGN KEY (isletme_id, tup_turu_id) " +
                "REFERENCES tup.tup_turu (isletme_id, id))",

                // Odeme satirlari — parcali odeme kompozisyonu; her satir
                // tek kapali tur + pozitif tutar.
                "CREATE TABLE IF NOT EXISTS tup.satis_odeme (" +
                "satis_id uuid NOT NULL, " +
                "sira integer NOT NULL, " +
                "isletme_id uuid NOT NULL, " +
                "odeme_turu varchar(10) NOT NULL, " +
                "tutar numeric(19,4) NOT NULL, " +
                "CONSTRAINT pk_satis_odeme PRIMARY KEY (satis_id, sira), " +
                "CONSTRAINT ck_sodeme_sira CHECK (sira >= 1), " +
                "CONSTRAINT ck_sodeme_turu " +
                "CHECK (odeme_turu IN ('Nakit', 'Kart', 'Banka', 'Cari')), " +
                "CONSTRAINT ck_sodeme_tutar CHECK (tutar > 0), " +
                "CONSTRAINT fk_sodeme_isletme FOREIGN KEY (isletme_id) " +
                "REFERENCES tup.isletme(id), " +
                "CONSTRAINT fk_sodeme_satis FOREIGN KEY (isletme_id, satis_id) " +
                "REFERENCES tup.satis (isletme_id, id))",

                // Tek kanonik giris: satis yalniz Taslak olarak dogar —
                // Tamamlandi'ye dogrudan insert ile gecilemez; boylece
                // tutarlilik kontrolleri her zaman UPDATE tetikleyicisinde
                // (odeme/kalem satirlari o anda mevcut) calisir.
                "CREATE OR REPLACE FUNCTION tup.satis_giris_engelle() " +
                "RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN " +
                "IF NEW.durum <> 'Taslak' THEN " +
                "RAISE EXCEPTION 'satis yalniz Taslak durumuyla olusturulur'; " +
                "END IF; " +
                "RETURN NEW; " +
                "END $$",
                "DROP TRIGGER IF EXISTS trg_satis_giris ON tup.satis",
                "CREATE TRIGGER trg_satis_giris BEFORE INSERT " +
                "ON tup.satis FOR EACH ROW " +
                "EXECUTE FUNCTION tup.satis_giris_engelle()",

                // Satis silinemez (kayit korunur, SOT-SAL-002); terminal
                // durumlar degisime kapali; gecisler kapali kumeyle
                // sinirli; Tamamlandi sonrasi kayit alanlari donmus;
                // Tamamlandi'ye geciste odeme/kalem tutarliligi zorlanir.
                "CREATE OR REPLACE FUNCTION tup.satis_kilit_engelle() " +
                "RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN " +
                "IF TG_OP = 'DELETE' THEN " +
                "RAISE EXCEPTION 'satis kaydi silinemez (kayit korunur)'; " +
                "END IF; " +
                "IF OLD.durum IN ('Iptal', 'Ters') THEN " +
                "RAISE EXCEPTION 'terminal durumdaki satis degistirilemez'; " +
                "END IF; " +
                "IF NEW.id IS DISTINCT FROM OLD.id OR " +
                "NEW.isletme_id IS DISTINCT FROM OLD.isletme_id OR " +
                "NEW.idempotency_key IS DISTINCT FROM OLD.idempotency_key OR " +
                "NEW.istek_ozeti IS DISTINCT FROM OLD.istek_ozeti OR " +
                "NEW.olusturma_zamani IS DISTINCT FROM OLD.olusturma_zamani THEN " +
                "RAISE EXCEPTION 'satis kimlik/idempotency alanlari degistirilemez'; " +
                "END IF; " +
                "IF NEW.durum IS DISTINCT FROM OLD.durum AND NOT (" +
                "(OLD.durum = 'Taslak' AND NEW.durum IN ('Tamamlandi', 'Iptal')) OR " +
                "(OLD.durum = 'Tamamlandi' AND NEW.durum IN ('Iptal', 'Ters'))) THEN " +
                "RAISE EXCEPTION 'gecersiz satis durum gecisi'; " +
                "END IF; " +
                "IF OLD.durum = 'Tamamlandi' AND (" +
                "NEW.belge_no IS DISTINCT FROM OLD.belge_no OR " +
                "NEW.genel_toplam IS DISTINCT FROM OLD.genel_toplam OR " +
                "NEW.musteri_id IS DISTINCT FROM OLD.musteri_id OR " +
                "NEW.tamamlanma_zamani IS DISTINCT FROM OLD.tamamlanma_zamani) THEN " +
                "RAISE EXCEPTION 'tamamlanmis satisin kayit alanlari degistirilemez'; " +
                "END IF; " +
                "IF OLD.durum = 'Taslak' AND NEW.durum = 'Tamamlandi' THEN " +
                "IF NEW.belge_no IS NULL THEN " +
                "RAISE EXCEPTION 'tamamlanan satis belge numarasi gerektirir'; " +
                "END IF; " +
                "IF NOT EXISTS (SELECT 1 FROM tup.satis_kalemi WHERE satis_id = NEW.id) THEN " +
                "RAISE EXCEPTION 'tamamlanan satis en az bir kalem gerektirir'; " +
                "END IF; " +
                "IF (SELECT coalesce(sum(tutar), 0) FROM tup.satis_kalemi " +
                "WHERE satis_id = NEW.id) <> NEW.genel_toplam THEN " +
                "RAISE EXCEPTION 'tamamlanan satisin genel toplami kalem toplamina esit olmalidir'; " +
                "END IF; " +
                "IF (SELECT coalesce(sum(tutar), 0) FROM tup.satis_odeme " +
                "WHERE satis_id = NEW.id) <> NEW.genel_toplam THEN " +
                "RAISE EXCEPTION 'tamamlanan satisin odeme toplami genel toplama esit olmalidir'; " +
                "END IF; " +
                "IF NEW.musteri_id IS NULL AND EXISTS (SELECT 1 FROM tup.satis_odeme " +
                "WHERE satis_id = NEW.id AND odeme_turu = 'Cari') THEN " +
                "RAISE EXCEPTION 'cari odeme satiri musteri baglantisi gerektirir'; " +
                "END IF; " +
                "END IF; " +
                "RETURN NEW; " +
                "END $$",
                "DROP TRIGGER IF EXISTS trg_satis_kilit ON tup.satis",
                "CREATE TRIGGER trg_satis_kilit BEFORE UPDATE OR DELETE " +
                "ON tup.satis FOR EACH ROW " +
                "EXECUTE FUNCTION tup.satis_kilit_engelle()",

                // Kalem/odeme satirlari yalniz satis Taslak'tayken
                // degistirilebilir; tamamlanmis satis dondurulur.
                // FOR SHARE satir kilidi durum okumasini eszamanli satis
                // UPDATE'iyle serilestirir (stok_sayim kalibi).
                "CREATE OR REPLACE FUNCTION tup.satis_satir_kilit_engelle() " +
                "RETURNS trigger LANGUAGE plpgsql AS $$ " +
                "DECLARE ust_satis_id uuid; ust_durum varchar(12); " +
                "BEGIN " +
                "ust_satis_id := CASE WHEN TG_OP = 'DELETE' THEN OLD.satis_id " +
                "ELSE NEW.satis_id END; " +
                "SELECT durum INTO ust_durum FROM tup.satis " +
                "WHERE id = ust_satis_id FOR SHARE; " +
                "IF ust_durum IS DISTINCT FROM 'Taslak' THEN " +
                "RAISE EXCEPTION 'satis satirlari yalniz Taslak durumdayken degistirilebilir'; " +
                "END IF; " +
                "IF TG_OP = 'DELETE' THEN RETURN OLD; END IF; " +
                "RETURN NEW; " +
                "END $$",
                "DROP TRIGGER IF EXISTS trg_skalem_kilit ON tup.satis_kalemi",
                "CREATE TRIGGER trg_skalem_kilit BEFORE INSERT OR UPDATE OR DELETE " +
                "ON tup.satis_kalemi FOR EACH ROW " +
                "EXECUTE FUNCTION tup.satis_satir_kilit_engelle()",
                "DROP TRIGGER IF EXISTS trg_sodeme_kilit ON tup.satis_odeme",
                "CREATE TRIGGER trg_sodeme_kilit BEFORE INSERT OR UPDATE OR DELETE " +
                "ON tup.satis_odeme FOR EACH ROW " +
                "EXECUTE FUNCTION tup.satis_satir_kilit_engelle()",
            ]),

        // TBP-122 / SOT-CYL-003 + sozlesme 2.1: kaleme depozito
        // snapshot'i — net adet (teslim - bos iade) uzerinden depozito
        // tutari; genel_toplam kontrolu depozito dahil sum'e genisler.
        // bos_iade <= miktar sinirlama: net negatif depozito iadesi
        // demektir; iade/mahsup akisi defer'da oldugundan reddedilir.
        new TenantMigrationAdimi(
            SatisDepozitoSurumu,
            [
                "ALTER TABLE tup.satis_kalemi " +
                "ADD COLUMN IF NOT EXISTS depozito_birim_tutari numeric(19,4) NOT NULL DEFAULT 0, " +
                "ADD COLUMN IF NOT EXISTS depozito_tutari numeric(19,4) NOT NULL DEFAULT 0",

                "ALTER TABLE tup.satis_kalemi " +
                "ADD CONSTRAINT ck_skalem_bos_sinir CHECK (bos_iade_miktari <= miktar)",

                "ALTER TABLE tup.satis_kalemi " +
                "ADD CONSTRAINT ck_skalem_depozito_birim CHECK (depozito_birim_tutari >= 0)",

                "ALTER TABLE tup.satis_kalemi " +
                "ADD CONSTRAINT ck_skalem_depozito_tutar " +
                "CHECK (depozito_tutari = (miktar - bos_iade_miktari) * depozito_birim_tutari)",

                // Tamamlandi gecisindeki tutarlilik kontrolu: genel
                // toplam kalem tutarlari + depozito tutarlarinin
                // toplamidir; depozito tasiyan kalem musteri baglantisi
                // gerektirir (emanet takibi — fail-closed).
                "CREATE OR REPLACE FUNCTION tup.satis_kilit_engelle() " +
                "RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN " +
                "IF TG_OP = 'DELETE' THEN " +
                "RAISE EXCEPTION 'satis kaydi silinemez (kayit korunur)'; " +
                "END IF; " +
                "IF OLD.durum IN ('Iptal', 'Ters') THEN " +
                "RAISE EXCEPTION 'terminal durumdaki satis degistirilemez'; " +
                "END IF; " +
                "IF NEW.id IS DISTINCT FROM OLD.id OR " +
                "NEW.isletme_id IS DISTINCT FROM OLD.isletme_id OR " +
                "NEW.idempotency_key IS DISTINCT FROM OLD.idempotency_key OR " +
                "NEW.istek_ozeti IS DISTINCT FROM OLD.istek_ozeti OR " +
                "NEW.olusturma_zamani IS DISTINCT FROM OLD.olusturma_zamani THEN " +
                "RAISE EXCEPTION 'satis kimlik/idempotency alanlari degistirilemez'; " +
                "END IF; " +
                "IF NEW.durum IS DISTINCT FROM OLD.durum AND NOT (" +
                "(OLD.durum = 'Taslak' AND NEW.durum IN ('Tamamlandi', 'Iptal')) OR " +
                "(OLD.durum = 'Tamamlandi' AND NEW.durum IN ('Iptal', 'Ters'))) THEN " +
                "RAISE EXCEPTION 'gecersiz satis durum gecisi'; " +
                "END IF; " +
                "IF OLD.durum = 'Tamamlandi' AND (" +
                "NEW.belge_no IS DISTINCT FROM OLD.belge_no OR " +
                "NEW.genel_toplam IS DISTINCT FROM OLD.genel_toplam OR " +
                "NEW.musteri_id IS DISTINCT FROM OLD.musteri_id OR " +
                "NEW.tamamlanma_zamani IS DISTINCT FROM OLD.tamamlanma_zamani) THEN " +
                "RAISE EXCEPTION 'tamamlanmis satisin kayit alanlari degistirilemez'; " +
                "END IF; " +
                "IF OLD.durum = 'Taslak' AND NEW.durum = 'Tamamlandi' THEN " +
                "IF NEW.belge_no IS NULL THEN " +
                "RAISE EXCEPTION 'tamamlanan satis belge numarasi gerektirir'; " +
                "END IF; " +
                "IF NOT EXISTS (SELECT 1 FROM tup.satis_kalemi WHERE satis_id = NEW.id) THEN " +
                "RAISE EXCEPTION 'tamamlanan satis en az bir kalem gerektirir'; " +
                "END IF; " +
                "IF (SELECT coalesce(sum(tutar + depozito_tutari), 0) FROM tup.satis_kalemi " +
                "WHERE satis_id = NEW.id) <> NEW.genel_toplam THEN " +
                "RAISE EXCEPTION 'tamamlanan satisin genel toplami kalem ve depozito toplamina esit olmalidir'; " +
                "END IF; " +
                "IF (SELECT coalesce(sum(tutar), 0) FROM tup.satis_odeme " +
                "WHERE satis_id = NEW.id) <> NEW.genel_toplam THEN " +
                "RAISE EXCEPTION 'tamamlanan satisin odeme toplami genel toplama esit olmalidir'; " +
                "END IF; " +
                "IF NEW.musteri_id IS NULL AND EXISTS (SELECT 1 FROM tup.satis_odeme " +
                "WHERE satis_id = NEW.id AND odeme_turu = 'Cari') THEN " +
                "RAISE EXCEPTION 'cari odeme satiri musteri baglantisi gerektirir'; " +
                "END IF; " +
                "IF NEW.musteri_id IS NULL AND EXISTS (SELECT 1 FROM tup.satis_kalemi " +
                "WHERE satis_id = NEW.id AND depozito_birim_tutari > 0) THEN " +
                "RAISE EXCEPTION 'depozito kalemi musteri baglantisi gerektirir'; " +
                "END IF; " +
                "END IF; " +
                "RETURN NEW; " +
                "END $$",
            ]),

        // TBP-123 / SOT-CYL-002 + sozlesme 2.5: capraz-tur iade icin
        // iade tup turu referansi ve degisim degerlendirme kararinin
        // snapshot'i (iade markasi + kapasite + izin sonucu). Karar
        // satis aninda satira yazilir; bos iade tasiyan satir
        // Tamamlandi'ye kararsiz gecemez.
        new TenantMigrationAdimi(
            SatisDegisimSurumu,
            [
                "ALTER TABLE tup.satis_kalemi " +
                "ADD COLUMN IF NOT EXISTS iade_tup_turu_id uuid, " +
                "ADD COLUMN IF NOT EXISTS iade_marka varchar(60), " +
                "ADD COLUMN IF NOT EXISTS iade_kapasite_kg numeric(6,2), " +
                "ADD COLUMN IF NOT EXISTS degisim_sonucu varchar(14)",

                "ALTER TABLE tup.satis_kalemi " +
                "ADD CONSTRAINT fk_skalem_iade_tup_turu " +
                "FOREIGN KEY (isletme_id, iade_tup_turu_id) " +
                "REFERENCES tup.tup_turu (isletme_id, id)",

                // Iade turu yalniz bos iade adedi olan kaleme verilir.
                "ALTER TABLE tup.satis_kalemi " +
                "ADD CONSTRAINT ck_skalem_iade_tur " +
                "CHECK (iade_tup_turu_id IS NULL OR bos_iade_miktari > 0)",

                // Karar snapshot'i hep-birlikte yazilir: sonuc null'sa
                // marka+kapasite de null; degilse uc alan da dolu ve
                // sonuc iade turuyle uyumlu — ayni-tur iade (iade_tup_turu_id
                // null) ImplicitIzin, capraz-tur KabulIzin tasir.
                "ALTER TABLE tup.satis_kalemi " +
                "ADD CONSTRAINT ck_skalem_degisim CHECK (" +
                "(degisim_sonucu IS NULL AND iade_marka IS NULL AND iade_kapasite_kg IS NULL) OR " +
                "(degisim_sonucu IN ('ImplicitIzin', 'KabulIzin') AND " +
                "iade_marka IS NOT NULL AND iade_kapasite_kg IS NOT NULL AND " +
                "(degisim_sonucu = 'ImplicitIzin') = (iade_tup_turu_id IS NULL)))",

                // Tamamlandi gecisine karar snapshot'i kontrolu eklenir:
                // bos iade tasiyan satir degerlendirme karari olmadan
                // tamamlanamaz (karar-ani kurali, sozlesme 2.5).
                "CREATE OR REPLACE FUNCTION tup.satis_kilit_engelle() " +
                "RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN " +
                "IF TG_OP = 'DELETE' THEN " +
                "RAISE EXCEPTION 'satis kaydi silinemez (kayit korunur)'; " +
                "END IF; " +
                "IF OLD.durum IN ('Iptal', 'Ters') THEN " +
                "RAISE EXCEPTION 'terminal durumdaki satis degistirilemez'; " +
                "END IF; " +
                "IF NEW.id IS DISTINCT FROM OLD.id OR " +
                "NEW.isletme_id IS DISTINCT FROM OLD.isletme_id OR " +
                "NEW.idempotency_key IS DISTINCT FROM OLD.idempotency_key OR " +
                "NEW.istek_ozeti IS DISTINCT FROM OLD.istek_ozeti OR " +
                "NEW.olusturma_zamani IS DISTINCT FROM OLD.olusturma_zamani THEN " +
                "RAISE EXCEPTION 'satis kimlik/idempotency alanlari degistirilemez'; " +
                "END IF; " +
                "IF NEW.durum IS DISTINCT FROM OLD.durum AND NOT (" +
                "(OLD.durum = 'Taslak' AND NEW.durum IN ('Tamamlandi', 'Iptal')) OR " +
                "(OLD.durum = 'Tamamlandi' AND NEW.durum IN ('Iptal', 'Ters'))) THEN " +
                "RAISE EXCEPTION 'gecersiz satis durum gecisi'; " +
                "END IF; " +
                "IF OLD.durum = 'Tamamlandi' AND (" +
                "NEW.belge_no IS DISTINCT FROM OLD.belge_no OR " +
                "NEW.genel_toplam IS DISTINCT FROM OLD.genel_toplam OR " +
                "NEW.musteri_id IS DISTINCT FROM OLD.musteri_id OR " +
                "NEW.tamamlanma_zamani IS DISTINCT FROM OLD.tamamlanma_zamani) THEN " +
                "RAISE EXCEPTION 'tamamlanmis satisin kayit alanlari degistirilemez'; " +
                "END IF; " +
                "IF OLD.durum = 'Taslak' AND NEW.durum = 'Tamamlandi' THEN " +
                "IF NEW.belge_no IS NULL THEN " +
                "RAISE EXCEPTION 'tamamlanan satis belge numarasi gerektirir'; " +
                "END IF; " +
                "IF NOT EXISTS (SELECT 1 FROM tup.satis_kalemi WHERE satis_id = NEW.id) THEN " +
                "RAISE EXCEPTION 'tamamlanan satis en az bir kalem gerektirir'; " +
                "END IF; " +
                "IF (SELECT coalesce(sum(tutar + depozito_tutari), 0) FROM tup.satis_kalemi " +
                "WHERE satis_id = NEW.id) <> NEW.genel_toplam THEN " +
                "RAISE EXCEPTION 'tamamlanan satisin genel toplami kalem ve depozito toplamina esit olmalidir'; " +
                "END IF; " +
                "IF (SELECT coalesce(sum(tutar), 0) FROM tup.satis_odeme " +
                "WHERE satis_id = NEW.id) <> NEW.genel_toplam THEN " +
                "RAISE EXCEPTION 'tamamlanan satisin odeme toplami genel toplama esit olmalidir'; " +
                "END IF; " +
                "IF NEW.musteri_id IS NULL AND EXISTS (SELECT 1 FROM tup.satis_odeme " +
                "WHERE satis_id = NEW.id AND odeme_turu = 'Cari') THEN " +
                "RAISE EXCEPTION 'cari odeme satiri musteri baglantisi gerektirir'; " +
                "END IF; " +
                "IF NEW.musteri_id IS NULL AND EXISTS (SELECT 1 FROM tup.satis_kalemi " +
                "WHERE satis_id = NEW.id AND depozito_birim_tutari > 0) THEN " +
                "RAISE EXCEPTION 'depozito kalemi musteri baglantisi gerektirir'; " +
                "END IF; " +
                "IF EXISTS (SELECT 1 FROM tup.satis_kalemi " +
                "WHERE satis_id = NEW.id AND bos_iade_miktari > 0 AND " +
                "degisim_sonucu IS NULL) THEN " +
                "RAISE EXCEPTION 'bos iade kalemi degisim degerlendirme karari gerektirir'; " +
                "END IF; " +
                "END IF; " +
                "RETURN NEW; " +
                "END $$",
            ]),

        // TBP-124 / Satis-POS sozlesmesi 4: fiyat override + indirim +
        // yetkilendirme. satis basligina indirim/gerekce/onaylayan
        // kullanici snapshot'i; kaleme referans liste fiyati snapshot'i
        // (override = liste <> birim_fiyat). genel_toplam kontrolu
        // 'sum(tutar + depozito_tutari) - indirim_tutari' formülüne
        // genisler (Figma 7:609 Tutar Ozeti); indirim urun ara
        // toplamini asamaz — depozito indirilemez. Yetki kurali DB'de
        // de zorlanir: fiyat_degisikligi_yonetici_onayi_zorunlu acikken
        // (ayar satiri yoksa fail-closed zorunlu sayilir) indirim>0
        // veya override'li kalem onaysiz tamamlanamaz. isletme ayari
        // okumasi yalniz okumadir — sahiplik kurali yazma yetkisini
        // sinirlar.
        new TenantMigrationAdimi(
            SatisFiyatYetkiSurumu,
            [
                "ALTER TABLE tup.satis " +
                "ADD COLUMN IF NOT EXISTS indirim_tutari numeric(19,4) NOT NULL DEFAULT 0",
                "ALTER TABLE tup.satis " +
                "ADD COLUMN IF NOT EXISTS indirim_gerekcesi varchar(200)",
                "ALTER TABLE tup.satis " +
                "ADD COLUMN IF NOT EXISTS fiyat_onay_kullanici_id uuid",
                "ALTER TABLE tup.satis_kalemi " +
                "ADD COLUMN IF NOT EXISTS liste_birim_fiyat numeric(19,4)",
                "ALTER TABLE tup.satis " +
                "ADD CONSTRAINT ck_satis_indirim_tutar CHECK (indirim_tutari >= 0)",
                "ALTER TABLE tup.satis " +
                "ADD CONSTRAINT ck_satis_indirim_gerekce CHECK (" +
                "(indirim_tutari = 0 AND indirim_gerekcesi IS NULL) OR " +
                "(indirim_tutari > 0 AND indirim_gerekcesi IS NOT NULL))",
                "ALTER TABLE tup.satis_kalemi " +
                "ADD CONSTRAINT ck_skalem_liste_fiyat CHECK (" +
                "liste_birim_fiyat IS NULL OR liste_birim_fiyat >= 0)",

                // Tamamlandi gecisine indirim sinirlari + yetki kurali;
                // tamamlanmis satista yeni alanlar da dondurulur.
                "CREATE OR REPLACE FUNCTION tup.satis_kilit_engelle() " +
                "RETURNS trigger LANGUAGE plpgsql AS $$ " +
                "DECLARE ayar_zorunlu boolean; " +
                "BEGIN " +
                "IF TG_OP = 'DELETE' THEN " +
                "RAISE EXCEPTION 'satis kaydi silinemez (kayit korunur)'; " +
                "END IF; " +
                "IF OLD.durum IN ('Iptal', 'Ters') THEN " +
                "RAISE EXCEPTION 'terminal durumdaki satis degistirilemez'; " +
                "END IF; " +
                "IF NEW.id IS DISTINCT FROM OLD.id OR " +
                "NEW.isletme_id IS DISTINCT FROM OLD.isletme_id OR " +
                "NEW.idempotency_key IS DISTINCT FROM OLD.idempotency_key OR " +
                "NEW.istek_ozeti IS DISTINCT FROM OLD.istek_ozeti OR " +
                "NEW.olusturma_zamani IS DISTINCT FROM OLD.olusturma_zamani THEN " +
                "RAISE EXCEPTION 'satis kimlik/idempotency alanlari degistirilemez'; " +
                "END IF; " +
                "IF NEW.durum IS DISTINCT FROM OLD.durum AND NOT (" +
                "(OLD.durum = 'Taslak' AND NEW.durum IN ('Tamamlandi', 'Iptal')) OR " +
                "(OLD.durum = 'Tamamlandi' AND NEW.durum IN ('Iptal', 'Ters'))) THEN " +
                "RAISE EXCEPTION 'gecersiz satis durum gecisi'; " +
                "END IF; " +
                "IF OLD.durum = 'Tamamlandi' AND (" +
                "NEW.belge_no IS DISTINCT FROM OLD.belge_no OR " +
                "NEW.genel_toplam IS DISTINCT FROM OLD.genel_toplam OR " +
                "NEW.musteri_id IS DISTINCT FROM OLD.musteri_id OR " +
                "NEW.indirim_tutari IS DISTINCT FROM OLD.indirim_tutari OR " +
                "NEW.indirim_gerekcesi IS DISTINCT FROM OLD.indirim_gerekcesi OR " +
                "NEW.fiyat_onay_kullanici_id IS DISTINCT FROM OLD.fiyat_onay_kullanici_id OR " +
                "NEW.tamamlanma_zamani IS DISTINCT FROM OLD.tamamlanma_zamani) THEN " +
                "RAISE EXCEPTION 'tamamlanmis satisin kayit alanlari degistirilemez'; " +
                "END IF; " +
                "IF OLD.durum = 'Taslak' AND NEW.durum = 'Tamamlandi' THEN " +
                "IF NEW.belge_no IS NULL THEN " +
                "RAISE EXCEPTION 'tamamlanan satis belge numarasi gerektirir'; " +
                "END IF; " +
                "IF NOT EXISTS (SELECT 1 FROM tup.satis_kalemi WHERE satis_id = NEW.id) THEN " +
                "RAISE EXCEPTION 'tamamlanan satis en az bir kalem gerektirir'; " +
                "END IF; " +
                "IF (SELECT coalesce(sum(tutar + depozito_tutari), 0) FROM tup.satis_kalemi " +
                "WHERE satis_id = NEW.id) - NEW.indirim_tutari <> NEW.genel_toplam THEN " +
                "RAISE EXCEPTION 'tamamlanan satisin genel toplami ara toplam eksi indirim arti depozitoya esit olmalidir'; " +
                "END IF; " +
                "IF NEW.indirim_tutari > (SELECT coalesce(sum(tutar), 0) FROM tup.satis_kalemi " +
                "WHERE satis_id = NEW.id) THEN " +
                "RAISE EXCEPTION 'indirim urun ara toplamini asamaz (depozito indirilemez)'; " +
                "END IF; " +
                "IF (SELECT coalesce(sum(tutar), 0) FROM tup.satis_odeme " +
                "WHERE satis_id = NEW.id) <> NEW.genel_toplam THEN " +
                "RAISE EXCEPTION 'tamamlanan satisin odeme toplami genel toplama esit olmalidir'; " +
                "END IF; " +
                "IF NEW.musteri_id IS NULL AND EXISTS (SELECT 1 FROM tup.satis_odeme " +
                "WHERE satis_id = NEW.id AND odeme_turu = 'Cari') THEN " +
                "RAISE EXCEPTION 'cari odeme satiri musteri baglantisi gerektirir'; " +
                "END IF; " +
                "IF NEW.musteri_id IS NULL AND EXISTS (SELECT 1 FROM tup.satis_kalemi " +
                "WHERE satis_id = NEW.id AND depozito_birim_tutari > 0) THEN " +
                "RAISE EXCEPTION 'depozito kalemi musteri baglantisi gerektirir'; " +
                "END IF; " +
                "IF EXISTS (SELECT 1 FROM tup.satis_kalemi " +
                "WHERE satis_id = NEW.id AND bos_iade_miktari > 0 AND " +
                "degisim_sonucu IS NULL) THEN " +
                "RAISE EXCEPTION 'bos iade kalemi degisim degerlendirme karari gerektirir'; " +
                "END IF; " +
                "SELECT fiyat_degisikligi_yonetici_onayi_zorunlu INTO ayar_zorunlu " +
                "FROM tup.isletme_operasyon_ayarlari WHERE isletme_id = NEW.isletme_id; " +
                "IF coalesce(ayar_zorunlu, true) AND NEW.fiyat_onay_kullanici_id IS NULL AND (" +
                "NEW.indirim_tutari > 0 OR EXISTS (SELECT 1 FROM tup.satis_kalemi " +
                "WHERE satis_id = NEW.id AND liste_birim_fiyat IS NOT NULL AND " +
                "liste_birim_fiyat <> birim_fiyat)) THEN " +
                "RAISE EXCEPTION 'fiyat degisikligi veya indirim icin yonetici onayi gereklidir'; " +
                "END IF; " +
                "END IF; " +
                "RETURN NEW; " +
                "END $$",
            ]),
        new TenantMigrationAdimi(
            SatisRaporSurumu,
            [
                // TBP-181 / SOT-REP-001: gunluk satis rapor projection'i.
                // Kova (isletme, is_gunu): brut tamamlananlar
                // tamamlanma_zamani gununde (reversal satirlari
                // 'satis-ters:%' idempotency kalibiyla haric tutulur);
                // iptal/ters duzeltmeleri kendi gecis gununde ayri
                // kolonlara yazilir — brut netlestirilmez.
                "CREATE TABLE IF NOT EXISTS tup.rapor_satis_gun (" +
                "isletme_id uuid NOT NULL, " +
                "is_gunu date NOT NULL, " +
                "tamamlanan_adet integer NOT NULL, " +
                "tamamlanan_tutar numeric(19,4) NOT NULL, " +
                "nakit_tutar numeric(19,4) NOT NULL, " +
                "kart_tutar numeric(19,4) NOT NULL, " +
                "banka_tutar numeric(19,4) NOT NULL, " +
                "cari_tutar numeric(19,4) NOT NULL, " +
                "iptal_adet integer NOT NULL, " +
                "iptal_tutar numeric(19,4) NOT NULL, " +
                "ters_adet integer NOT NULL, " +
                "ters_tutar numeric(19,4) NOT NULL, " +
                "guncelleme_zamani timestamptz NOT NULL, " +
                "CONSTRAINT pk_rapor_satis_gun " +
                "PRIMARY KEY (isletme_id, is_gunu), " +
                "CONSTRAINT ck_rsg_adetler CHECK (tamamlanan_adet >= 0 AND " +
                "iptal_adet >= 0 AND ters_adet >= 0), " +
                "CONSTRAINT fk_rsg_isletme FOREIGN KEY (isletme_id) " +
                "REFERENCES tup.isletme (id))",

                // Besleme: satis durum gecisleri ayni tx'te kovaya toplar.
                // Taslak->Tamamlandi: tamamlanma gunune brut + odeme
                // kirilimi (satis_odeme satirlari gecis aninda mevcut —
                // kilit trigger'i onu zorlar). Tamamlandi->Iptal: iptal
                // gunune duzeltme. Tamamlandi->Ters: ters gunune
                // duzeltme. Reversal satirin kendi Tamamlandi gecisi
                // brut sayilmaz (idempotency_key 'satis-ters:%').
                "CREATE OR REPLACE FUNCTION tup.rapor_satis_gun_uygula() " +
                "RETURNS trigger LANGUAGE plpgsql AS $$ " +
                "DECLARE v_gun date; v_nakit numeric; v_kart numeric; " +
                "v_banka numeric; v_cari numeric; " +
                "BEGIN " +
                "IF NEW.durum = 'Tamamlandi' AND OLD.durum = 'Taslak' AND " +
                "NEW.idempotency_key NOT LIKE 'satis-ters:%' THEN " +
                "v_gun := (NEW.tamamlanma_zamani AT TIME ZONE 'Europe/Istanbul')::date; " +
                "SELECT COALESCE(sum(o.tutar) FILTER (WHERE o.odeme_turu = 'Nakit'), 0), " +
                "COALESCE(sum(o.tutar) FILTER (WHERE o.odeme_turu = 'Kart'), 0), " +
                "COALESCE(sum(o.tutar) FILTER (WHERE o.odeme_turu = 'Banka'), 0), " +
                "COALESCE(sum(o.tutar) FILTER (WHERE o.odeme_turu = 'Cari'), 0) " +
                "INTO v_nakit, v_kart, v_banka, v_cari " +
                "FROM tup.satis_odeme o WHERE o.satis_id = NEW.id; " +
                "INSERT INTO tup.rapor_satis_gun " +
                "(isletme_id, is_gunu, tamamlanan_adet, tamamlanan_tutar, " +
                "nakit_tutar, kart_tutar, banka_tutar, cari_tutar, " +
                "iptal_adet, iptal_tutar, ters_adet, ters_tutar, guncelleme_zamani) " +
                "VALUES (NEW.isletme_id, v_gun, 1, NEW.genel_toplam, " +
                "v_nakit, v_kart, v_banka, v_cari, 0, 0, 0, 0, " +
                "NEW.tamamlanma_zamani) " +
                "ON CONFLICT (isletme_id, is_gunu) DO UPDATE SET " +
                "tamamlanan_adet = tup.rapor_satis_gun.tamamlanan_adet + 1, " +
                "tamamlanan_tutar = tup.rapor_satis_gun.tamamlanan_tutar + EXCLUDED.tamamlanan_tutar, " +
                "nakit_tutar = tup.rapor_satis_gun.nakit_tutar + EXCLUDED.nakit_tutar, " +
                "kart_tutar = tup.rapor_satis_gun.kart_tutar + EXCLUDED.kart_tutar, " +
                "banka_tutar = tup.rapor_satis_gun.banka_tutar + EXCLUDED.banka_tutar, " +
                "cari_tutar = tup.rapor_satis_gun.cari_tutar + EXCLUDED.cari_tutar, " +
                "guncelleme_zamani = GREATEST(tup.rapor_satis_gun.guncelleme_zamani, " +
                "EXCLUDED.guncelleme_zamani); " +
                "ELSIF NEW.durum = 'Iptal' AND OLD.durum = 'Tamamlandi' THEN " +
                "v_gun := (NEW.iptal_zamani AT TIME ZONE 'Europe/Istanbul')::date; " +
                "INSERT INTO tup.rapor_satis_gun " +
                "(isletme_id, is_gunu, tamamlanan_adet, tamamlanan_tutar, " +
                "nakit_tutar, kart_tutar, banka_tutar, cari_tutar, " +
                "iptal_adet, iptal_tutar, ters_adet, ters_tutar, guncelleme_zamani) " +
                "VALUES (NEW.isletme_id, v_gun, 0, 0, 0, 0, 0, 0, 1, " +
                "NEW.genel_toplam, 0, 0, NEW.iptal_zamani) " +
                "ON CONFLICT (isletme_id, is_gunu) DO UPDATE SET " +
                "iptal_adet = tup.rapor_satis_gun.iptal_adet + 1, " +
                "iptal_tutar = tup.rapor_satis_gun.iptal_tutar + EXCLUDED.iptal_tutar, " +
                "guncelleme_zamani = GREATEST(tup.rapor_satis_gun.guncelleme_zamani, " +
                "EXCLUDED.guncelleme_zamani); " +
                "ELSIF NEW.durum = 'Ters' AND OLD.durum = 'Tamamlandi' THEN " +
                "v_gun := (NEW.ters_zamani AT TIME ZONE 'Europe/Istanbul')::date; " +
                "INSERT INTO tup.rapor_satis_gun " +
                "(isletme_id, is_gunu, tamamlanan_adet, tamamlanan_tutar, " +
                "nakit_tutar, kart_tutar, banka_tutar, cari_tutar, " +
                "iptal_adet, iptal_tutar, ters_adet, ters_tutar, guncelleme_zamani) " +
                "VALUES (NEW.isletme_id, v_gun, 0, 0, 0, 0, 0, 0, 0, 0, 1, " +
                "NEW.genel_toplam, NEW.ters_zamani) " +
                "ON CONFLICT (isletme_id, is_gunu) DO UPDATE SET " +
                "ters_adet = tup.rapor_satis_gun.ters_adet + 1, " +
                "ters_tutar = tup.rapor_satis_gun.ters_tutar + EXCLUDED.ters_tutar, " +
                "guncelleme_zamani = GREATEST(tup.rapor_satis_gun.guncelleme_zamani, " +
                "EXCLUDED.guncelleme_zamani); " +
                "END IF; " +
                "RETURN NEW; " +
                "END $$",
                "DROP TRIGGER IF EXISTS trg_rsg_satis ON tup.satis",
                "CREATE TRIGGER trg_rsg_satis AFTER UPDATE " +
                "ON tup.satis FOR EACH ROW " +
                "EXECUTE FUNCTION tup.rapor_satis_gun_uygula()",

                // Ledger'dan beklenen kovayi hesaplar — rebuild ve
                // dogrudan-yazim guard'i ayni fonksiyonu kullanir;
                // iki kaynak kural uretmez.
                "CREATE OR REPLACE FUNCTION tup.rapor_satis_gun_beklenen(" +
                "p_isletme_id uuid, p_gun date) " +
                "RETURNS TABLE (tamamlanan_adet integer, tamamlanan_tutar numeric, " +
                "nakit_tutar numeric, kart_tutar numeric, banka_tutar numeric, " +
                "cari_tutar numeric, iptal_adet integer, iptal_tutar numeric, " +
                "ters_adet integer, ters_tutar numeric, guncelleme_zamani timestamptz) " +
                "LANGUAGE sql STABLE AS $$ " +
                "SELECT COALESCE(t.adet, 0), COALESCE(t.tutar, 0), " +
                "COALESCE(o.nakit, 0), COALESCE(o.kart, 0), " +
                "COALESCE(o.banka, 0), COALESCE(o.cari, 0), " +
                "COALESCE(i.adet, 0), COALESCE(i.tutar, 0), " +
                "COALESCE(r.adet, 0), COALESCE(r.tutar, 0), " +
                "GREATEST(t.son_zaman, i.son_zaman, r.son_zaman) " +
                "FROM (SELECT count(*)::int AS adet, COALESCE(sum(s.genel_toplam), 0) AS tutar, " +
                "max(s.tamamlanma_zamani) AS son_zaman FROM tup.satis s " +
                "WHERE s.isletme_id = p_isletme_id AND " +
                "(s.tamamlanma_zamani AT TIME ZONE 'Europe/Istanbul')::date = p_gun AND " +
                "s.idempotency_key NOT LIKE 'satis-ters:%') t " +
                "LEFT JOIN (SELECT sum(p.tutar) FILTER (WHERE p.odeme_turu = 'Nakit') AS nakit, " +
                "sum(p.tutar) FILTER (WHERE p.odeme_turu = 'Kart') AS kart, " +
                "sum(p.tutar) FILTER (WHERE p.odeme_turu = 'Banka') AS banka, " +
                "sum(p.tutar) FILTER (WHERE p.odeme_turu = 'Cari') AS cari " +
                "FROM tup.satis_odeme p JOIN tup.satis s ON s.id = p.satis_id " +
                "WHERE s.isletme_id = p_isletme_id AND " +
                "(s.tamamlanma_zamani AT TIME ZONE 'Europe/Istanbul')::date = p_gun AND " +
                "s.idempotency_key NOT LIKE 'satis-ters:%') o ON true " +
                "LEFT JOIN (SELECT count(*)::int AS adet, COALESCE(sum(s.genel_toplam), 0) AS tutar, " +
                "max(s.iptal_zamani) AS son_zaman FROM tup.satis s " +
                "WHERE s.isletme_id = p_isletme_id AND s.durum = 'Iptal' AND " +
                "s.tamamlanma_zamani IS NOT NULL AND " +
                "(s.iptal_zamani AT TIME ZONE 'Europe/Istanbul')::date = p_gun) i ON true " +
                "LEFT JOIN (SELECT count(*)::int AS adet, COALESCE(sum(s.genel_toplam), 0) AS tutar, " +
                "max(s.ters_zamani) AS son_zaman FROM tup.satis s " +
                "WHERE s.isletme_id = p_isletme_id AND s.durum = 'Ters' AND " +
                "(s.ters_zamani AT TIME ZONE 'Europe/Istanbul')::date = p_gun) r ON true $$",

                // Rebuild deterministiktir: SHARE ROW EXCLUSIVE kilit
                // kaynak tablolari dondurur, ayni ledger'dan ayni
                // projection uretilir (zaman kaynak satirlardan
                // turetilir, now() kullanilmaz).
                "CREATE OR REPLACE FUNCTION tup.rapor_satis_gun_rebuild(p_isletme_id uuid) " +
                "RETURNS void LANGUAGE plpgsql AS $$ " +
                "BEGIN " +
                "LOCK TABLE tup.satis, tup.satis_odeme IN SHARE ROW EXCLUSIVE MODE; " +
                "DELETE FROM tup.rapor_satis_gun b " +
                "WHERE b.isletme_id = p_isletme_id AND ( " +
                "SELECT e.guncelleme_zamani FROM tup.rapor_satis_gun_beklenen(" +
                "b.isletme_id, b.is_gunu) e) IS NULL; " +
                "INSERT INTO tup.rapor_satis_gun " +
                "(isletme_id, is_gunu, tamamlanan_adet, tamamlanan_tutar, " +
                "nakit_tutar, kart_tutar, banka_tutar, cari_tutar, " +
                "iptal_adet, iptal_tutar, ters_adet, ters_tutar, guncelleme_zamani) " +
                "SELECT p_isletme_id, gunleri.gun, e.tamamlanan_adet, " +
                "e.tamamlanan_tutar, e.nakit_tutar, e.kart_tutar, " +
                "e.banka_tutar, e.cari_tutar, e.iptal_adet, e.iptal_tutar, " +
                "e.ters_adet, e.ters_tutar, e.guncelleme_zamani " +
                "FROM (SELECT DISTINCT gun FROM ( " +
                "SELECT (s.tamamlanma_zamani AT TIME ZONE 'Europe/Istanbul')::date AS gun FROM tup.satis s " +
                "WHERE s.isletme_id = p_isletme_id AND s.tamamlanma_zamani IS NOT NULL " +
                "UNION ALL " +
                "SELECT (s.iptal_zamani AT TIME ZONE 'Europe/Istanbul')::date FROM tup.satis s " +
                "WHERE s.isletme_id = p_isletme_id AND s.iptal_zamani IS NOT NULL " +
                "UNION ALL " +
                "SELECT (s.ters_zamani AT TIME ZONE 'Europe/Istanbul')::date FROM tup.satis s " +
                "WHERE s.isletme_id = p_isletme_id AND s.ters_zamani IS NOT NULL) g) gunleri " +
                "CROSS JOIN LATERAL (SELECT * FROM tup.rapor_satis_gun_beklenen(" +
                "p_isletme_id, gunleri.gun)) e " +
                // Taslak->Iptal gunleri (taslak silme) kaynak katki
                // uretmez; sifir-NULL zamani kova yazilmaz.
                "WHERE e.guncelleme_zamani IS NOT NULL " +
                "ON CONFLICT (isletme_id, is_gunu) DO UPDATE SET " +
                "tamamlanan_adet = EXCLUDED.tamamlanan_adet, " +
                "tamamlanan_tutar = EXCLUDED.tamamlanan_tutar, " +
                "nakit_tutar = EXCLUDED.nakit_tutar, " +
                "kart_tutar = EXCLUDED.kart_tutar, " +
                "banka_tutar = EXCLUDED.banka_tutar, " +
                "cari_tutar = EXCLUDED.cari_tutar, " +
                "iptal_adet = EXCLUDED.iptal_adet, " +
                "iptal_tutar = EXCLUDED.iptal_tutar, " +
                "ters_adet = EXCLUDED.ters_adet, " +
                "ters_tutar = EXCLUDED.ters_tutar, " +
                "guncelleme_zamani = EXCLUDED.guncelleme_zamani; " +
                "END $$",

                // Dogrudan-yazim guard'i deger denetimidir: derinlik
                // 0'da ancak ledger-turetilmis beklenen satirla birebir
                // ayni yazim gecer (rebuild'in urettigi satirlar);
                // drift uretebilecek her yazim ve anahtar tasimasi
                // reddedilir. DELETE ancak kovada kaynak satiri
                // kalmadiginda serbesttir.
                "CREATE OR REPLACE FUNCTION tup.rapor_satis_gun_dogrudan_engelle() " +
                "RETURNS trigger LANGUAGE plpgsql AS $$ " +
                "DECLARE e record; v_zaman timestamptz; " +
                "BEGIN " +
                "IF TG_OP = 'DELETE' THEN " +
                "SELECT e.guncelleme_zamani INTO v_zaman FROM " +
                "tup.rapor_satis_gun_beklenen(OLD.isletme_id, OLD.is_gunu) e; " +
                "IF v_zaman IS NULL THEN RETURN OLD; END IF; " +
                "ELSE " +
                "IF TG_OP = 'INSERT' OR ( " +
                "NEW.isletme_id IS NOT DISTINCT FROM OLD.isletme_id AND " +
                "NEW.is_gunu IS NOT DISTINCT FROM OLD.is_gunu) THEN " +
                "SELECT * INTO e FROM tup.rapor_satis_gun_beklenen(" +
                "NEW.isletme_id, NEW.is_gunu); " +
                "IF e.tamamlanan_adet = NEW.tamamlanan_adet AND " +
                "e.tamamlanan_tutar IS NOT DISTINCT FROM NEW.tamamlanan_tutar AND " +
                "e.nakit_tutar IS NOT DISTINCT FROM NEW.nakit_tutar AND " +
                "e.kart_tutar IS NOT DISTINCT FROM NEW.kart_tutar AND " +
                "e.banka_tutar IS NOT DISTINCT FROM NEW.banka_tutar AND " +
                "e.cari_tutar IS NOT DISTINCT FROM NEW.cari_tutar AND " +
                "e.iptal_adet = NEW.iptal_adet AND " +
                "e.iptal_tutar IS NOT DISTINCT FROM NEW.iptal_tutar AND " +
                "e.ters_adet = NEW.ters_adet AND " +
                "e.ters_tutar IS NOT DISTINCT FROM NEW.ters_tutar AND " +
                "e.guncelleme_zamani IS NOT DISTINCT FROM NEW.guncelleme_zamani THEN " +
                "RETURN NEW; END IF; " +
                "END IF; " +
                "END IF; " +
                "RAISE EXCEPTION 'rapor_satis_gun yalniz satis gecisleri uzerinden yazilir'; " +
                "END $$",
                "DROP TRIGGER IF EXISTS trg_rsg_dogrudan ON tup.rapor_satis_gun",
                "CREATE TRIGGER trg_rsg_dogrudan BEFORE INSERT OR UPDATE OR DELETE " +
                "ON tup.rapor_satis_gun FOR EACH ROW WHEN (pg_trigger_depth() = 0) " +
                "EXECUTE FUNCTION tup.rapor_satis_gun_dogrudan_engelle()",

                // Uyum calisma kaydi — Accounting rapor_uyum kalibi;
                // kaynak tek deger 'satis_gun'.
                "CREATE TABLE IF NOT EXISTS tup.rapor_satis_uyum (" +
                "id uuid NOT NULL, " +
                "isletme_id uuid NOT NULL, " +
                "kaynak varchar(16) NOT NULL, " +
                "drift_var boolean NOT NULL, " +
                "kalem_sayisi integer NOT NULL, " +
                "onarildi boolean NOT NULL, " +
                "detay varchar(4000) NOT NULL, " +
                "calisma_zamani timestamptz NOT NULL, " +
                "CONSTRAINT pk_rapor_satis_uyum PRIMARY KEY (id), " +
                "CONSTRAINT ck_ru_kaynak CHECK (kaynak IN ('satis_gun')), " +
                "CONSTRAINT ck_ru_kalem CHECK (kalem_sayisi >= 0), " +
                "CONSTRAINT ck_ru_drift_tutarli CHECK (drift_var = (kalem_sayisi > 0)), " +
                "CONSTRAINT ck_ru_onarim CHECK (onarildi = false OR drift_var), " +
                "CONSTRAINT fk_ru_isletme FOREIGN KEY (isletme_id) " +
                "REFERENCES tup.isletme (id))",
                "CREATE INDEX IF NOT EXISTS ix_rapor_satis_uyum_isletme " +
                "ON tup.rapor_satis_uyum (isletme_id, calisma_zamani)",
                "DROP TRIGGER IF EXISTS trg_rsu_append_only ON tup.rapor_satis_uyum",
                "CREATE TRIGGER trg_rsu_append_only BEFORE UPDATE OR DELETE " +
                "ON tup.rapor_satis_uyum FOR EACH ROW EXECUTE FUNCTION tup.append_only_engelle()",
                "DROP TRIGGER IF EXISTS trg_rsu_truncate ON tup.rapor_satis_uyum",
                "CREATE TRIGGER trg_rsu_truncate BEFORE TRUNCATE " +
                "ON tup.rapor_satis_uyum FOR EACH STATEMENT EXECUTE FUNCTION tup.append_only_engelle()",

                // Backfill: kaynak tablolar onceki surumlerden geldigi
                // icin mevcut tenant'larda tarihsel satirlar vardir;
                // trigger'lar yalniz sonraki yazimlari besler.
                // Rebuild'in urettigi satirlar ledger-turetilmis
                // oldugundan deger-denetimli direct-write guard'indan
                // gecer.
                "SELECT tup.rapor_satis_gun_rebuild(i.id) FROM tup.isletme i",
            ]),
    ];
}
