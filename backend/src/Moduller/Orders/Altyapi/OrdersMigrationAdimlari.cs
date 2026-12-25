using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Orders.Altyapi;

// TBP-131 / SOT-ORD-001..002 + Siparis-Teslimat-Filo sahiplik sozlesmesi:
// Orders modulunun tenant DB DDL adimlari. siparis basligi atomik
// olusturma + kapali durum makinesi; siparis_kalemi snapshot satirlari
// yalniz olusturma transaction'inda yazilir (age(xmin)=0 kurali).
public static class OrdersMigrationAdimlari
{
    public const string SiparisSemaSurumu = "20261222110000_SiparisSema";

    public const string DispatchSemaSurumu = "20261223110000_DispatchSema";

    public const string GorevIadeKapanisSurumu = "20261224100000_GorevIadeKapanis";

    public const string GorevKapanisIndeksiSurumu = "20261231091000_GorevKapanisIndeksi";

    public static IReadOnlyList<TenantMigrationAdimi> Adimlar { get; } =
    [
        new TenantMigrationAdimi(
            SiparisSemaSurumu,
            [
                "CREATE TABLE IF NOT EXISTS tup.siparis (" +
                "id uuid CONSTRAINT pk_siparis PRIMARY KEY, " +
                "isletme_id uuid NOT NULL, " +
                "musteri_id uuid NOT NULL, " +
                "musteri_adres_id uuid NOT NULL, " +
                "musteri_lokasyon_id uuid NOT NULL, " +
                "belge_no varchar(16) NOT NULL, " +
                "durum varchar(12) NOT NULL, " +
                "tahmini_toplam numeric(19,4) NOT NULL, " +
                "siparis_notu varchar(500), " +
                "idempotency_key varchar(128) NOT NULL, " +
                "istek_ozeti varchar(64) NOT NULL, " +
                "olusturma_zamani timestamptz NOT NULL, " +
                "guncelleme_zamani timestamptz NOT NULL, " +
                "kapanis_zamani timestamptz, " +
                "CONSTRAINT ck_siparis_id_v7 CHECK (uuid_extract_version(id) = 7), " +
                "CONSTRAINT ck_siparis_durum " +
                "CHECK (durum IN ('Olusturuldu', 'Atandi', 'Yolda', 'TeslimEdildi', " +
                "'Basarisiz', 'Iptal')), " +
                "CONSTRAINT ck_siparis_toplam CHECK (tahmini_toplam >= 0), " +
                "CONSTRAINT ck_siparis_idempotency " +
                "CHECK (char_length(btrim(idempotency_key, E' \t\n\r\f\v')) " +
                "BETWEEN 1 AND 128), " +
                "CONSTRAINT ck_siparis_zamanlar CHECK (" +
                "guncelleme_zamani >= olusturma_zamani AND " +
                "(kapanis_zamani IS NULL OR kapanis_zamani >= olusturma_zamani) AND " +
                "((durum IN ('Olusturuldu', 'Atandi', 'Yolda') AND kapanis_zamani IS NULL) OR " +
                "(durum IN ('TeslimEdildi', 'Basarisiz', 'Iptal') AND " +
                "kapanis_zamani IS NOT NULL))), " +
                "CONSTRAINT fk_siparis_isletme FOREIGN KEY (isletme_id) " +
                "REFERENCES tup.isletme(id), " +
                "CONSTRAINT fk_siparis_musteri FOREIGN KEY (isletme_id, musteri_id) " +
                "REFERENCES tup.musteri (isletme_id, id), " +
                "CONSTRAINT fk_siparis_adres " +
                "FOREIGN KEY (isletme_id, musteri_id, musteri_adres_id) " +
                "REFERENCES tup.musteri_adresi (isletme_id, musteri_id, id), " +
                "CONSTRAINT fk_siparis_lokasyon " +
                "FOREIGN KEY (isletme_id, musteri_lokasyon_id) " +
                "REFERENCES tup.stok_lokasyon (isletme_id, id))",

                "CREATE UNIQUE INDEX IF NOT EXISTS ux_siparis_isletme_id " +
                "ON tup.siparis (isletme_id, id)",

                // Intent-key atomik claim — ayni anahtar + ayni istek replay,
                // farkli istek kararli conflict (sozlesme 4.1).
                "CREATE UNIQUE INDEX IF NOT EXISTS ux_siparis_idempotency " +
                "ON tup.siparis (isletme_id, idempotency_key)",

                "CREATE UNIQUE INDEX IF NOT EXISTS ux_siparis_belge_no " +
                "ON tup.siparis (isletme_id, belge_no)",

                "CREATE INDEX IF NOT EXISTS ix_siparis_isletme_id " +
                "ON tup.siparis (isletme_id)",

                "CREATE INDEX IF NOT EXISTS ix_siparis_durum " +
                "ON tup.siparis (isletme_id, durum)",

                "CREATE TABLE IF NOT EXISTS tup.siparis_kalemi (" +
                "siparis_id uuid NOT NULL, " +
                "sira integer NOT NULL, " +
                "isletme_id uuid NOT NULL, " +
                "urun_id uuid NOT NULL, " +
                "tup_turu_id uuid NOT NULL, " +
                "miktar integer NOT NULL, " +
                "birim_fiyat numeric(19,4) NOT NULL, " +
                "fiyat_kaynak_turu varchar(16) NOT NULL, " +
                "fiyat_kaynak_id uuid NOT NULL, " +
                "tutar numeric(19,4) NOT NULL, " +
                "CONSTRAINT pk_siparis_kalemi PRIMARY KEY (siparis_id, sira), " +
                "CONSTRAINT ck_skalem_sira CHECK (sira >= 1), " +
                "CONSTRAINT ck_skalem_miktar CHECK (miktar > 0), " +
                "CONSTRAINT ck_skalem_birim_fiyat CHECK (birim_fiyat > 0), " +
                "CONSTRAINT ck_skalem_kaynak_turu " +
                "CHECK (fiyat_kaynak_turu IN ('Liste', 'MusteriOzel')), " +
                "CONSTRAINT ck_skalem_tutar CHECK (tutar = miktar * birim_fiyat), " +
                "CONSTRAINT fk_skalem_siparis FOREIGN KEY (isletme_id, siparis_id) " +
                "REFERENCES tup.siparis (isletme_id, id), " +
                "CONSTRAINT fk_skalem_urun FOREIGN KEY (isletme_id, urun_id) " +
                "REFERENCES tup.urun (isletme_id, id), " +
                "CONSTRAINT fk_skalem_tup FOREIGN KEY (isletme_id, tup_turu_id) " +
                "REFERENCES tup.tup_turu (isletme_id, id))",

                "CREATE INDEX IF NOT EXISTS ix_skalem_isletme_id " +
                "ON tup.siparis_kalemi (isletme_id)",

                // SOT-ORD-002 kayit koruma: siparis silinemez; kimlik,
                // idempotency ve islem alanlari (musteri/adres/lokasyon/
                // belge/toplam/not) olusturma sonrasi degistirilemez —
                // tek degisebilen alanlar durum, guncelleme_zamani ve
                // kapanis_zamani'dir. Kapali gecis haritasi domaindeki
                // haritayla bire bir aynidir (cift katman).
                "CREATE OR REPLACE FUNCTION tup.siparis_kilit_engelle() " +
                "RETURNS trigger LANGUAGE plpgsql AS $$ " +
                "BEGIN " +
                "IF TG_OP = 'DELETE' THEN " +
                "RAISE EXCEPTION 'siparis kaydi silinemez (kayit korunur)'; " +
                "END IF; " +
                "IF OLD.durum IN ('TeslimEdildi', 'Basarisiz', 'Iptal') THEN " +
                "RAISE EXCEPTION 'terminal durumdaki siparis degistirilemez'; " +
                "END IF; " +
                "IF NEW.id IS DISTINCT FROM OLD.id OR " +
                "NEW.isletme_id IS DISTINCT FROM OLD.isletme_id OR " +
                "NEW.musteri_id IS DISTINCT FROM OLD.musteri_id OR " +
                "NEW.musteri_adres_id IS DISTINCT FROM OLD.musteri_adres_id OR " +
                "NEW.musteri_lokasyon_id IS DISTINCT FROM OLD.musteri_lokasyon_id OR " +
                "NEW.belge_no IS DISTINCT FROM OLD.belge_no OR " +
                "NEW.tahmini_toplam IS DISTINCT FROM OLD.tahmini_toplam OR " +
                "NEW.siparis_notu IS DISTINCT FROM OLD.siparis_notu OR " +
                "NEW.idempotency_key IS DISTINCT FROM OLD.idempotency_key OR " +
                "NEW.istek_ozeti IS DISTINCT FROM OLD.istek_ozeti OR " +
                "NEW.olusturma_zamani IS DISTINCT FROM OLD.olusturma_zamani THEN " +
                "RAISE EXCEPTION 'olusturulmus siparisin kayit alanlari degistirilemez'; " +
                "END IF; " +
                "IF NEW.durum IS DISTINCT FROM OLD.durum AND NOT (" +
                "(OLD.durum = 'Olusturuldu' AND NEW.durum IN ('Atandi', 'Iptal')) OR " +
                "(OLD.durum = 'Atandi' AND NEW.durum IN ('Yolda', 'Iptal')) OR " +
                "(OLD.durum = 'Yolda' AND NEW.durum IN ('TeslimEdildi', 'Basarisiz'))) THEN " +
                "RAISE EXCEPTION 'gecersiz siparis durum gecisi'; " +
                "END IF; " +
                "IF OLD.durum = 'Olusturuldu' AND NEW.durum = 'Atandi' THEN " +
                "IF NOT EXISTS (SELECT 1 FROM tup.siparis_kalemi " +
                "WHERE siparis_id = NEW.id) THEN " +
                "RAISE EXCEPTION 'atanacak siparis en az bir kalem gerektirir'; " +
                "END IF; " +
                "IF (SELECT coalesce(sum(tutar), 0) FROM tup.siparis_kalemi " +
                "WHERE siparis_id = NEW.id) <> NEW.tahmini_toplam THEN " +
                "RAISE EXCEPTION 'atanacak siparis toplami kalem toplamina esit olmalidir'; " +
                "END IF; " +
                "END IF; " +
                "RETURN NEW; " +
                "END $$",
                "DROP TRIGGER IF EXISTS trg_siparis_kilit ON tup.siparis",
                "CREATE TRIGGER trg_siparis_kilit BEFORE UPDATE OR DELETE " +
                "ON tup.siparis FOR EACH ROW " +
                "EXECUTE FUNCTION tup.siparis_kilit_engelle()",

                // Kalem satirlari yalniz siparisin olusturuldugu
                // transaction'da yazilir (age(xmin)=0 — xmin satiri yazan
                // xact'tir); UPDATE/DELETE tamamen yasak — snapshot
                // satirlari degismez. FOR SHARE ust kayit kilidi
                // eszamanli siparis UPDATE'iyle serilestirir.
                "CREATE OR REPLACE FUNCTION tup.siparis_kalem_kilit_engelle() " +
                "RETURNS trigger LANGUAGE plpgsql AS $$ " +
                "DECLARE ust_xmin xid; " +
                "BEGIN " +
                "IF TG_OP <> 'INSERT' THEN " +
                "RAISE EXCEPTION 'siparis kalemleri degistirilemez veya silinemez'; " +
                "END IF; " +
                "SELECT xmin INTO ust_xmin FROM tup.siparis " +
                "WHERE id = NEW.siparis_id FOR SHARE; " +
                "IF ust_xmin IS NULL OR age(ust_xmin) > 0 THEN " +
                "RAISE EXCEPTION 'siparis kalemleri yalniz olusturma isleminde yazilir'; " +
                "END IF; " +
                "RETURN NEW; " +
                "END $$",
                "DROP TRIGGER IF EXISTS trg_skalem_kilit ON tup.siparis_kalemi",
                "CREATE TRIGGER trg_skalem_kilit BEFORE INSERT OR UPDATE OR DELETE " +
                "ON tup.siparis_kalemi FOR EACH ROW " +
                "EXECUTE FUNCTION tup.siparis_kalem_kilit_engelle()",
            ]),

        // TBP-132 / sozlesme 2.2: dispatch gorevi. Siparis basina tek
        // aktif gorev (Bekliyor|Atandi); kurye ve arac uzerinde tek aktif
        // atama — uc unique partial kisit atomic claim'in DB tarafi.
        // arac referansi Fleet'e bilesik FK; arac_lokasyon_id Inventory
        // snapshot'i; kurye_id Identity mantiksal referansi (FK'siz).
        new TenantMigrationAdimi(
            DispatchSemaSurumu,
            [
                "CREATE TABLE IF NOT EXISTS tup.teslimat_gorev (" +
                "id uuid CONSTRAINT pk_teslimat_gorev PRIMARY KEY, " +
                "isletme_id uuid NOT NULL, " +
                "siparis_id uuid NOT NULL, " +
                "durum varchar(12) NOT NULL, " +
                "kurye_id uuid, " +
                "arac_id uuid, " +
                "arac_lokasyon_id uuid, " +
                "gerekli_kapasite_kg numeric(9,2), " +
                "olusturma_zamani timestamptz NOT NULL, " +
                "guncelleme_zamani timestamptz NOT NULL, " +
                "kapanis_zamani timestamptz, " +
                "CONSTRAINT ck_gorev_id_v7 CHECK (uuid_extract_version(id) = 7), " +
                "CONSTRAINT ck_gorev_durum " +
                "CHECK (durum IN ('Bekliyor', 'Atandi', 'Tamamlandi', 'Iptal', 'Basarisiz')), " +
                // Atama alanlari hep birlikte dolu ya da bos; Atandi'da
                // dolu zorunlu, snapshot kapasiteleriyle birlikte.
                "CONSTRAINT ck_gorev_atama_alanlari CHECK (" +
                "(kurye_id IS NULL AND arac_id IS NULL AND arac_lokasyon_id IS NULL " +
                "AND gerekli_kapasite_kg IS NULL) OR " +
                "(kurye_id IS NOT NULL AND arac_id IS NOT NULL " +
                "AND arac_lokasyon_id IS NOT NULL AND gerekli_kapasite_kg IS NOT NULL)), " +
                "CONSTRAINT ck_gorev_atandi_dolu " +
                "CHECK (durum <> 'Atandi' OR kurye_id IS NOT NULL), " +
                "CONSTRAINT ck_gorev_zamanlar CHECK (" +
                "guncelleme_zamani >= olusturma_zamani AND " +
                "(kapanis_zamani IS NULL OR kapanis_zamani >= olusturma_zamani) AND " +
                "((durum IN ('Bekliyor', 'Atandi') AND kapanis_zamani IS NULL) OR " +
                "(durum IN ('Tamamlandi', 'Iptal', 'Basarisiz') AND kapanis_zamani IS NOT NULL))), " +
                "CONSTRAINT fk_gorev_isletme FOREIGN KEY (isletme_id) " +
                "REFERENCES tup.isletme(id), " +
                "CONSTRAINT fk_gorev_siparis FOREIGN KEY (isletme_id, siparis_id) " +
                "REFERENCES tup.siparis (isletme_id, id), " +
                "CONSTRAINT fk_gorev_arac FOREIGN KEY (isletme_id, arac_id) " +
                "REFERENCES tup.arac (isletme_id, id), " +
                "CONSTRAINT fk_gorev_lokasyon FOREIGN KEY (isletme_id, arac_lokasyon_id) " +
                "REFERENCES tup.stok_lokasyon (isletme_id, id))",

                // Atomic claim kisitlari: check-then-act yerine DB'nin
                // unique ihlali ATAMA_CAKISMA'ya cevrilir.
                "CREATE UNIQUE INDEX IF NOT EXISTS ux_gorev_siparis_aktif " +
                "ON tup.teslimat_gorev (isletme_id, siparis_id) " +
                "WHERE durum IN ('Bekliyor', 'Atandi')",
                "CREATE UNIQUE INDEX IF NOT EXISTS ux_gorev_kurye_aktif " +
                "ON tup.teslimat_gorev (isletme_id, kurye_id) " +
                "WHERE durum = 'Atandi'",
                "CREATE UNIQUE INDEX IF NOT EXISTS ux_gorev_arac_aktif " +
                "ON tup.teslimat_gorev (isletme_id, arac_id) " +
                "WHERE durum = 'Atandi'",

                "CREATE INDEX IF NOT EXISTS ix_gorev_kuyruk " +
                "ON tup.teslimat_gorev (isletme_id, durum, olusturma_zamani)",

                // Kayit koruma: gorev silinemez; kimlik/siparis/olusturma
                // degismez; atama snapshot'i (kurye/arac/lokasyon/
                // kapasite) atandiktan sonra degismez; kapali gecis
                // haritasi domainle bire bir.
                "CREATE OR REPLACE FUNCTION tup.gorev_kilit_engelle() " +
                "RETURNS trigger LANGUAGE plpgsql AS $$ " +
                "BEGIN " +
                "IF TG_OP = 'DELETE' THEN " +
                "RAISE EXCEPTION 'teslimat gorevi silinemez (kayit korunur)'; " +
                "END IF; " +
                "IF OLD.durum IN ('Tamamlandi', 'Iptal', 'Basarisiz') THEN " +
                "RAISE EXCEPTION 'terminal durumdaki gorev degistirilemez'; " +
                "END IF; " +
                "IF NEW.id IS DISTINCT FROM OLD.id OR " +
                "NEW.isletme_id IS DISTINCT FROM OLD.isletme_id OR " +
                "NEW.siparis_id IS DISTINCT FROM OLD.siparis_id OR " +
                "NEW.olusturma_zamani IS DISTINCT FROM OLD.olusturma_zamani THEN " +
                "RAISE EXCEPTION 'gorev kayit alanlari degistirilemez'; " +
                "END IF; " +
                "IF OLD.kurye_id IS NOT NULL AND (" +
                "NEW.kurye_id IS DISTINCT FROM OLD.kurye_id OR " +
                "NEW.arac_id IS DISTINCT FROM OLD.arac_id OR " +
                "NEW.arac_lokasyon_id IS DISTINCT FROM OLD.arac_lokasyon_id OR " +
                "NEW.gerekli_kapasite_kg IS DISTINCT FROM OLD.gerekli_kapasite_kg) THEN " +
                "RAISE EXCEPTION 'atama snapshoti degistirilemez'; " +
                "END IF; " +
                "IF NEW.durum IS DISTINCT FROM OLD.durum AND NOT (" +
                "(OLD.durum = 'Bekliyor' AND NEW.durum IN ('Atandi', 'Iptal')) OR " +
                "(OLD.durum = 'Atandi' AND NEW.durum IN ('Tamamlandi', 'Iptal', 'Basarisiz'))) THEN " +
                "RAISE EXCEPTION 'gecersiz gorev durum gecisi'; " +
                "END IF; " +
                "RETURN NEW; " +
                "END $$",
                "DROP TRIGGER IF EXISTS trg_gorev_kilit ON tup.teslimat_gorev",
                "CREATE TRIGGER trg_gorev_kilit BEFORE UPDATE OR DELETE " +
                "ON tup.teslimat_gorev FOR EACH ROW " +
                "EXECUTE FUNCTION tup.gorev_kilit_engelle()",
            ]),

        // TBP-138 / sozlesme 2.5: arac-iade kapanis kaydi — tur
        // donusunde sayim kapanisinin yapildigini gosteren write-once
        // alan. ck_gorev_iade: iade kapanisi yalniz terminal gorevde
        // yazilabilir. Kilit fonksiyonu genisletilir: terminal gorevde
        // diger tum alanlar ayni kalmak sartiyla yalniz
        // iade_kapanis_zamani NULL->deger gecisi serbest; yazilmis
        // kapanis degistirilemez.
        new TenantMigrationAdimi(
            GorevIadeKapanisSurumu,
            [
                "ALTER TABLE tup.teslimat_gorev " +
                "ADD COLUMN IF NOT EXISTS iade_kapanis_zamani timestamptz, " +
                "ADD CONSTRAINT ck_gorev_iade " +
                "CHECK (iade_kapanis_zamani IS NULL OR " +
                "durum IN ('Tamamlandi', 'Iptal', 'Basarisiz'))",
                "CREATE OR REPLACE FUNCTION tup.gorev_kilit_engelle() " +
                "RETURNS trigger LANGUAGE plpgsql AS $$ " +
                "BEGIN " +
                "IF TG_OP = 'DELETE' THEN " +
                "RAISE EXCEPTION 'teslimat gorevi silinemez (kayit korunur)'; " +
                "END IF; " +
                "IF NEW.iade_kapanis_zamani IS DISTINCT FROM OLD.iade_kapanis_zamani " +
                "AND OLD.iade_kapanis_zamani IS NOT NULL THEN " +
                "RAISE EXCEPTION 'iade kapanisi degistirilemez'; " +
                "END IF; " +
                "IF OLD.durum IN ('Tamamlandi', 'Iptal', 'Basarisiz') THEN " +
                "IF NOT (" +
                "OLD.iade_kapanis_zamani IS NULL AND " +
                "NEW.iade_kapanis_zamani IS NOT NULL AND " +
                "NEW.id IS NOT DISTINCT FROM OLD.id AND " +
                "NEW.isletme_id IS NOT DISTINCT FROM OLD.isletme_id AND " +
                "NEW.siparis_id IS NOT DISTINCT FROM OLD.siparis_id AND " +
                "NEW.durum IS NOT DISTINCT FROM OLD.durum AND " +
                "NEW.kurye_id IS NOT DISTINCT FROM OLD.kurye_id AND " +
                "NEW.arac_id IS NOT DISTINCT FROM OLD.arac_id AND " +
                "NEW.arac_lokasyon_id IS NOT DISTINCT FROM OLD.arac_lokasyon_id AND " +
                "NEW.gerekli_kapasite_kg IS NOT DISTINCT FROM OLD.gerekli_kapasite_kg AND " +
                "NEW.olusturma_zamani IS NOT DISTINCT FROM OLD.olusturma_zamani AND " +
                "NEW.kapanis_zamani IS NOT DISTINCT FROM OLD.kapanis_zamani" +
                ") THEN " +
                "RAISE EXCEPTION 'terminal durumdaki gorev degistirilemez'; " +
                "END IF; " +
                "END IF; " +
                "IF NEW.id IS DISTINCT FROM OLD.id OR " +
                "NEW.isletme_id IS DISTINCT FROM OLD.isletme_id OR " +
                "NEW.siparis_id IS DISTINCT FROM OLD.siparis_id OR " +
                "NEW.olusturma_zamani IS DISTINCT FROM OLD.olusturma_zamani THEN " +
                "RAISE EXCEPTION 'gorev kayit alanlari degistirilemez'; " +
                "END IF; " +
                "IF OLD.kurye_id IS NOT NULL AND (" +
                "NEW.kurye_id IS DISTINCT FROM OLD.kurye_id OR " +
                "NEW.arac_id IS DISTINCT FROM OLD.arac_id OR " +
                "NEW.arac_lokasyon_id IS DISTINCT FROM OLD.arac_lokasyon_id OR " +
                "NEW.gerekli_kapasite_kg IS DISTINCT FROM OLD.gerekli_kapasite_kg) THEN " +
                "RAISE EXCEPTION 'atama snapshoti degistirilemez'; " +
                "END IF; " +
                "IF NEW.durum IS DISTINCT FROM OLD.durum AND NOT (" +
                "(OLD.durum = 'Bekliyor' AND NEW.durum IN ('Atandi', 'Iptal')) OR " +
                "(OLD.durum = 'Atandi' AND NEW.durum IN " +
                "('Tamamlandi', 'Iptal', 'Basarisiz'))) THEN " +
                "RAISE EXCEPTION 'gecersiz gorev durum gecisi'; " +
                "END IF; " +
                "RETURN NEW; " +
                "END $$",
            ]),

        // TBP-184: kurye raporu kapanan gorevleri gun araligiyla okur.
        new TenantMigrationAdimi(
            GorevKapanisIndeksiSurumu,
            [
                "CREATE INDEX IF NOT EXISTS ix_gorev_kapanis " +
                "ON tup.teslimat_gorev (isletme_id, kapanis_zamani) " +
                "WHERE kapanis_zamani IS NOT NULL",
            ]),
    ];
}
