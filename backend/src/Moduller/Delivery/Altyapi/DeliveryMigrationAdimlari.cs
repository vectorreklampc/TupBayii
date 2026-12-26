using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Delivery.Altyapi;

// TBP-133 / SOT-DEL-001 + Siparis-Teslimat-Filo sahiplik sozlesmesi
// 2.3/2.5: Delivery modulunun tenant DB DDL adimlari. teslimat
// aggregate'i siparis basina tektir (ux_teslimat_siparis — retry ayni
// teslimat altinda reconcile edilir, SOT-DEL-002). Kapali durum
// makinesi domain haritasiyla bire bir trigger'da zorlanir.
// gorev_id Orders teslimat_gorev kaydina mantiksal referanstir —
// modul sinirlari arasinda fiziksel FK kurulmaz (kurye_id emsali).
public static class DeliveryMigrationAdimlari
{
    public const string TeslimatSemaSurumu = "20261223120000_TeslimatSema";

    public const string TeslimatDenemesiSurumu = "20261223121000_TeslimatDenemesi";

    public const string TeslimatDenemesiKanitSurumu =
        "20261223122000_TeslimatDenemesiKanit";

    public const string TeslimatDenemesiNedenSurumu =
        "20261223123000_TeslimatDenemesiNeden";

    public const string TeslimatGorevBaglantiSurumu =
        "20261223124000_TeslimatGorevBaglanti";

    public const string TeslimatIadeKapanisSurumu =
        "20261224101000_TeslimatIadeKapanis";

    public const string RaporTeslimatSurumu = "20261231090000_RaporTeslimat";

    public const string TeslimatOlaySurumu = "20261231110000_TeslimatOlay";

    public static IReadOnlyList<TenantMigrationAdimi> Adimlar { get; } =
    [
        new TenantMigrationAdimi(
            TeslimatSemaSurumu,
            [
                "CREATE TABLE IF NOT EXISTS tup.teslimat (" +
                "id uuid CONSTRAINT pk_teslimat PRIMARY KEY, " +
                "isletme_id uuid NOT NULL, " +
                "siparis_id uuid NOT NULL, " +
                "gorev_id uuid NOT NULL, " +
                "durum varchar(12) NOT NULL, " +
                "olusturma_zamani timestamptz NOT NULL, " +
                "guncelleme_zamani timestamptz NOT NULL, " +
                "kapanis_zamani timestamptz, " +
                "CONSTRAINT ck_teslimat_id_v7 CHECK (uuid_extract_version(id) = 7), " +
                "CONSTRAINT ck_teslimat_durum " +
                "CHECK (durum IN ('Planlandi', 'Yuklendi', 'Yolda', 'TeslimEdildi', " +
                "'Basarisiz')), " +
                "CONSTRAINT ck_teslimat_zamanlar CHECK (" +
                "guncelleme_zamani >= olusturma_zamani AND " +
                "(kapanis_zamani IS NULL OR kapanis_zamani >= olusturma_zamani) AND " +
                "((durum IN ('Planlandi', 'Yuklendi', 'Yolda') AND kapanis_zamani IS NULL) OR " +
                "(durum IN ('TeslimEdildi', 'Basarisiz') AND " +
                "kapanis_zamani IS NOT NULL))), " +
                "CONSTRAINT fk_teslimat_isletme FOREIGN KEY (isletme_id) " +
                "REFERENCES tup.isletme(id), " +
                "CONSTRAINT fk_teslimat_siparis FOREIGN KEY (isletme_id, siparis_id) " +
                "REFERENCES tup.siparis (isletme_id, id))",

                "CREATE UNIQUE INDEX IF NOT EXISTS ux_teslimat_isletme_id " +
                "ON tup.teslimat (isletme_id, id)",

                // Siparis basina tek teslimat — teslimat:{siparisId}
                // turetilmis idempotency anahtarinin DB tarafi;
                // duplicate courier kayitlari tekil teslimat altinda
                // reconcile edilir (SOT-DEL-002).
                "CREATE UNIQUE INDEX IF NOT EXISTS ux_teslimat_siparis " +
                "ON tup.teslimat (isletme_id, siparis_id)",

                "CREATE INDEX IF NOT EXISTS ix_teslimat_isletme_id " +
                "ON tup.teslimat (isletme_id)",

                "CREATE INDEX IF NOT EXISTS ix_teslimat_gorev " +
                "ON tup.teslimat (isletme_id, gorev_id)",

                // Kayit koruma: teslimat silinemez; kimlik/siparis/
                // gorev/olusturma degismez; kapali gecis haritasi
                // domaindeki haritayla bire bir (cift katman).
                "CREATE OR REPLACE FUNCTION tup.teslimat_kilit_engelle() " +
                "RETURNS trigger LANGUAGE plpgsql AS $$ " +
                "BEGIN " +
                "IF TG_OP = 'DELETE' THEN " +
                "RAISE EXCEPTION 'teslimat kaydi silinemez (kayit korunur)'; " +
                "END IF; " +
                "IF OLD.durum IN ('TeslimEdildi', 'Basarisiz') THEN " +
                "RAISE EXCEPTION 'terminal durumdaki teslimat degistirilemez'; " +
                "END IF; " +
                "IF NEW.id IS DISTINCT FROM OLD.id OR " +
                "NEW.isletme_id IS DISTINCT FROM OLD.isletme_id OR " +
                "NEW.siparis_id IS DISTINCT FROM OLD.siparis_id OR " +
                "NEW.gorev_id IS DISTINCT FROM OLD.gorev_id OR " +
                "NEW.olusturma_zamani IS DISTINCT FROM OLD.olusturma_zamani THEN " +
                "RAISE EXCEPTION 'teslimat kayit alanlari degistirilemez'; " +
                "END IF; " +
                "IF NEW.durum IS DISTINCT FROM OLD.durum AND NOT (" +
                "(OLD.durum = 'Planlandi' AND NEW.durum = 'Yuklendi') OR " +
                "(OLD.durum = 'Yuklendi' AND NEW.durum = 'Yolda') OR " +
                "(OLD.durum = 'Yolda' AND NEW.durum IN ('TeslimEdildi', 'Basarisiz'))) THEN " +
                "RAISE EXCEPTION 'gecersiz teslimat durum gecisi'; " +
                "END IF; " +
                "RETURN NEW; " +
                "END $$",
                "DROP TRIGGER IF EXISTS trg_teslimat_kilit ON tup.teslimat",
                "CREATE TRIGGER trg_teslimat_kilit BEFORE UPDATE OR DELETE " +
                "ON tup.teslimat FOR EACH ROW " +
                "EXECUTE FUNCTION tup.teslimat_kilit_engelle()",
            ]),

        // TBP-134 / sozlesme 2.3: teslimat denemesi — teslimat
        // aggregate'inin alt kaydi. Teslimat basina ayni anda en fazla
        // bir Acik|Yolda denemesi (ux_deneme_teslimat_aktif); Basarisiz
        // deneme terminal kalir, retry yeni sira ile acilir.
        new TenantMigrationAdimi(
            TeslimatDenemesiSurumu,
            [
                "CREATE TABLE IF NOT EXISTS tup.teslimat_denemesi (" +
                "id uuid CONSTRAINT pk_deneme PRIMARY KEY, " +
                "isletme_id uuid NOT NULL, " +
                "teslimat_id uuid NOT NULL, " +
                "sira int NOT NULL, " +
                "durum varchar(12) NOT NULL, " +
                "olusturma_zamani timestamptz NOT NULL, " +
                "guncelleme_zamani timestamptz NOT NULL, " +
                "kapanis_zamani timestamptz, " +
                "neden_kodu varchar(32), " +
                "not_metni varchar(500), " +
                "CONSTRAINT ck_deneme_id_v7 CHECK (uuid_extract_version(id) = 7), " +
                "CONSTRAINT ck_deneme_sira CHECK (sira >= 1), " +
                "CONSTRAINT ck_deneme_durum " +
                "CHECK (durum IN ('Acik', 'Yolda', 'TeslimEdildi', 'Basarisiz', " +
                "'IptalEdildi')), " +
                "CONSTRAINT ck_deneme_zamanlar CHECK (" +
                "guncelleme_zamani >= olusturma_zamani AND " +
                "(kapanis_zamani IS NULL OR kapanis_zamani >= olusturma_zamani) AND " +
                "((durum IN ('Acik', 'Yolda') AND kapanis_zamani IS NULL) OR " +
                "(durum IN ('TeslimEdildi', 'Basarisiz', 'IptalEdildi') AND " +
                "kapanis_zamani IS NOT NULL))), " +
                "CONSTRAINT fk_deneme_isletme FOREIGN KEY (isletme_id) " +
                "REFERENCES tup.isletme(id), " +
                "CONSTRAINT fk_deneme_teslimat FOREIGN KEY (isletme_id, teslimat_id) " +
                "REFERENCES tup.teslimat (isletme_id, id))",

                "CREATE UNIQUE INDEX IF NOT EXISTS ux_deneme_isletme_id " +
                "ON tup.teslimat_denemesi (isletme_id, id)",

                "CREATE UNIQUE INDEX IF NOT EXISTS ux_deneme_teslimat_sira " +
                "ON tup.teslimat_denemesi (isletme_id, teslimat_id, sira)",

                // Tek aktif deneme — Acik|Yolda durumunda ayni teslimat
                // icin ikinci deneme acilamaz (sozlesme 2.3).
                "CREATE UNIQUE INDEX IF NOT EXISTS ux_deneme_teslimat_aktif " +
                "ON tup.teslimat_denemesi (isletme_id, teslimat_id) " +
                "WHERE durum IN ('Acik', 'Yolda')",

                "CREATE INDEX IF NOT EXISTS ix_deneme_teslimat " +
                "ON tup.teslimat_denemesi (isletme_id, teslimat_id)",

                // Kayit koruma: deneme silinemez; kimlik/teslimat/sira/
                // olusturma degismez; kapali gecis haritasi domaindeki
                // haritayla bire bir (cift katman).
                "CREATE OR REPLACE FUNCTION tup.deneme_kilit_engelle() " +
                "RETURNS trigger LANGUAGE plpgsql AS $$ " +
                "BEGIN " +
                "IF TG_OP = 'DELETE' THEN " +
                "RAISE EXCEPTION 'teslimat denemesi silinemez (kayit korunur)'; " +
                "END IF; " +
                "IF OLD.durum IN ('TeslimEdildi', 'Basarisiz', 'IptalEdildi') THEN " +
                "RAISE EXCEPTION 'terminal durumdaki deneme degistirilemez'; " +
                "END IF; " +
                "IF NEW.id IS DISTINCT FROM OLD.id OR " +
                "NEW.isletme_id IS DISTINCT FROM OLD.isletme_id OR " +
                "NEW.teslimat_id IS DISTINCT FROM OLD.teslimat_id OR " +
                "NEW.sira IS DISTINCT FROM OLD.sira OR " +
                "NEW.olusturma_zamani IS DISTINCT FROM OLD.olusturma_zamani THEN " +
                "RAISE EXCEPTION 'deneme kayit alanlari degistirilemez'; " +
                "END IF; " +
                "IF NEW.durum IS DISTINCT FROM OLD.durum AND NOT (" +
                "(OLD.durum = 'Acik' AND NEW.durum IN ('Yolda', 'IptalEdildi')) OR " +
                "(OLD.durum = 'Yolda' AND NEW.durum IN " +
                "('TeslimEdildi', 'Basarisiz', 'IptalEdildi'))) THEN " +
                "RAISE EXCEPTION 'gecersiz deneme durum gecisi'; " +
                "END IF; " +
                "RETURN NEW; " +
                "END $$",
                "DROP TRIGGER IF EXISTS trg_deneme_kilit ON tup.teslimat_denemesi",
                "CREATE TRIGGER trg_deneme_kilit BEFORE UPDATE OR DELETE " +
                "ON tup.teslimat_denemesi FOR EACH ROW " +
                "EXECUTE FUNCTION tup.deneme_kilit_engelle()",
            ]),

        // TBP-135 / sozlesme 2.4 adim 5: teslim kaniti — musteriden
        // alinan bos tup adedi denemeye islenir (MusteridenBosAlim
        // hareketlerinin toplami). Mevcut satirlar NULL kalir.
        // Kilit fonksiyonu genisletilir: kanit yalniz TeslimEdildi
        // denemeye yazilabilir; yazilmis kanit terminal-kilit
        // korumasinin bir parcasidir (reversal inventory'de
        // TersKayit'tir, deneme satiri mutate edilmez).
        new TenantMigrationAdimi(
            TeslimatDenemesiKanitSurumu,
            [
                "ALTER TABLE tup.teslimat_denemesi " +
                "ADD COLUMN IF NOT EXISTS alinan_bos_adet int, " +
                "ADD CONSTRAINT ck_deneme_alinan_bos " +
                "CHECK (alinan_bos_adet IS NULL OR alinan_bos_adet >= 0)",
                "CREATE OR REPLACE FUNCTION tup.deneme_kilit_engelle() " +
                "RETURNS trigger LANGUAGE plpgsql AS $$ " +
                "BEGIN " +
                "IF TG_OP = 'DELETE' THEN " +
                "RAISE EXCEPTION 'teslimat denemesi silinemez (kayit korunur)'; " +
                "END IF; " +
                "IF OLD.durum IN ('TeslimEdildi', 'Basarisiz', 'IptalEdildi') THEN " +
                "RAISE EXCEPTION 'terminal durumdaki deneme degistirilemez'; " +
                "END IF; " +
                "IF NEW.id IS DISTINCT FROM OLD.id OR " +
                "NEW.isletme_id IS DISTINCT FROM OLD.isletme_id OR " +
                "NEW.teslimat_id IS DISTINCT FROM OLD.teslimat_id OR " +
                "NEW.sira IS DISTINCT FROM OLD.sira OR " +
                "NEW.olusturma_zamani IS DISTINCT FROM OLD.olusturma_zamani THEN " +
                "RAISE EXCEPTION 'deneme kayit alanlari degistirilemez'; " +
                "END IF; " +
                "IF NEW.alinan_bos_adet IS NOT NULL AND " +
                "NEW.durum <> 'TeslimEdildi' THEN " +
                "RAISE EXCEPTION 'alinan bos kaniti yalniz TeslimEdildi " +
                "denemeye yazilir'; " +
                "END IF; " +
                "IF NEW.durum IS DISTINCT FROM OLD.durum AND NOT (" +
                "(OLD.durum = 'Acik' AND NEW.durum IN ('Yolda', 'IptalEdildi')) OR " +
                "(OLD.durum = 'Yolda' AND NEW.durum IN " +
                "('TeslimEdildi', 'Basarisiz', 'IptalEdildi'))) THEN " +
                "RAISE EXCEPTION 'gecersiz deneme durum gecisi'; " +
                "END IF; " +
                "RETURN NEW; " +
                "END $$",
            ]),

        // TBP-137 / sozlesme 2.3: basarisizlik neden kodu — kapali
        // kume CHECK ile zorlanir; kilit fonksiyonu genisletilir:
        // Basarisiz deneme neden kodsuz olamaz ve neden kodu yalniz
        // Basarisiz denemeye yazilabilir (kanit guard'i emsali).
        new TenantMigrationAdimi(
            TeslimatDenemesiNedenSurumu,
            [
                "ALTER TABLE tup.teslimat_denemesi " +
                "ADD CONSTRAINT ck_deneme_neden " +
                "CHECK (neden_kodu IS NULL OR neden_kodu IN " +
                "('MUSTERI_YOK', 'ADRES_HATALI', 'ODEME_REDDI', 'DIGER'))",
                "CREATE OR REPLACE FUNCTION tup.deneme_kilit_engelle() " +
                "RETURNS trigger LANGUAGE plpgsql AS $$ " +
                "BEGIN " +
                "IF TG_OP = 'DELETE' THEN " +
                "RAISE EXCEPTION 'teslimat denemesi silinemez (kayit korunur)'; " +
                "END IF; " +
                "IF OLD.durum IN ('TeslimEdildi', 'Basarisiz', 'IptalEdildi') THEN " +
                "RAISE EXCEPTION 'terminal durumdaki deneme degistirilemez'; " +
                "END IF; " +
                "IF NEW.id IS DISTINCT FROM OLD.id OR " +
                "NEW.isletme_id IS DISTINCT FROM OLD.isletme_id OR " +
                "NEW.teslimat_id IS DISTINCT FROM OLD.teslimat_id OR " +
                "NEW.sira IS DISTINCT FROM OLD.sira OR " +
                "NEW.olusturma_zamani IS DISTINCT FROM OLD.olusturma_zamani THEN " +
                "RAISE EXCEPTION 'deneme kayit alanlari degistirilemez'; " +
                "END IF; " +
                "IF NEW.alinan_bos_adet IS NOT NULL AND " +
                "NEW.durum <> 'TeslimEdildi' THEN " +
                "RAISE EXCEPTION 'alinan bos kaniti yalniz TeslimEdildi " +
                "denemeye yazilir'; " +
                "END IF; " +
                "IF NEW.neden_kodu IS NOT NULL AND " +
                "NEW.durum <> 'Basarisiz' THEN " +
                "RAISE EXCEPTION 'neden kodu yalniz Basarisiz denemeye yazilir'; " +
                "END IF; " +
                "IF NEW.durum = 'Basarisiz' AND NEW.neden_kodu IS NULL THEN " +
                "RAISE EXCEPTION 'basarisiz deneme neden kodu gerektirir'; " +
                "END IF; " +
                "IF NEW.durum IS DISTINCT FROM OLD.durum AND NOT (" +
                "(OLD.durum = 'Acik' AND NEW.durum IN ('Yolda', 'IptalEdildi')) OR " +
                "(OLD.durum = 'Yolda' AND NEW.durum IN " +
                "('TeslimEdildi', 'Basarisiz', 'IptalEdildi'))) THEN " +
                "RAISE EXCEPTION 'gecersiz deneme durum gecisi'; " +
                "END IF; " +
                "RETURN NEW; " +
                "END $$",
            ]),

        // TBP-137 / sozlesme 2.3 + 3: gorev iptali sonrasi yeniden-
        // dispatch'te teslimatin gorev_id'si yeni goreve baglanir —
        // gorev_id kayit-alani korumasindan cikarilir (terminal
        // teslimat guard'i ust satirda degisimi zaten engeller;
        // terminal-disinda rebind domain gorev kuralina baglidir).
        new TenantMigrationAdimi(
            TeslimatGorevBaglantiSurumu,
            [
                "CREATE OR REPLACE FUNCTION tup.teslimat_kilit_engelle() " +
                "RETURNS trigger LANGUAGE plpgsql AS $$ " +
                "BEGIN " +
                "IF TG_OP = 'DELETE' THEN " +
                "RAISE EXCEPTION 'teslimat kaydi silinemez (kayit korunur)'; " +
                "END IF; " +
                "IF OLD.durum IN ('TeslimEdildi', 'Basarisiz') THEN " +
                "RAISE EXCEPTION 'terminal durumdaki teslimat degistirilemez'; " +
                "END IF; " +
                "IF NEW.id IS DISTINCT FROM OLD.id OR " +
                "NEW.isletme_id IS DISTINCT FROM OLD.isletme_id OR " +
                "NEW.siparis_id IS DISTINCT FROM OLD.siparis_id OR " +
                "NEW.olusturma_zamani IS DISTINCT FROM OLD.olusturma_zamani THEN " +
                "RAISE EXCEPTION 'teslimat kayit alanlari degistirilemez'; " +
                "END IF; " +
                "IF NEW.durum IS DISTINCT FROM OLD.durum AND NOT (" +
                "(OLD.durum = 'Planlandi' AND NEW.durum = 'Yuklendi') OR " +
                "(OLD.durum = 'Yuklendi' AND NEW.durum = 'Yolda') OR " +
                "(OLD.durum = 'Yolda' AND NEW.durum IN ('TeslimEdildi', 'Basarisiz'))) THEN " +
                "RAISE EXCEPTION 'gecersiz teslimat durum gecisi'; " +
                "END IF; " +
                "RETURN NEW; " +
                "END $$",
            ]),

        // TBP-138 / sozlesme 2.5: arac-iade kapanis kaydi — tur
        // donusunde kapanis yapildiginin write-once kaydi. Durum
        // kumesinden bagimsizdir: gorev iptaliyle acik kalan teslimat
        // da iade kapanisi alir. Kilit fonksiyonu genisletilir:
        // terminal teslimatta diger tum alanlar ayni kalmak sartiyla
        // yalniz iade_kapanis_zamani NULL->deger gecisi serbest;
        // yazilmis kapanis degistirilemez.
        new TenantMigrationAdimi(
            TeslimatIadeKapanisSurumu,
            [
                "ALTER TABLE tup.teslimat " +
                "ADD COLUMN IF NOT EXISTS iade_kapanis_zamani timestamptz",
                "CREATE OR REPLACE FUNCTION tup.teslimat_kilit_engelle() " +
                "RETURNS trigger LANGUAGE plpgsql AS $$ " +
                "BEGIN " +
                "IF TG_OP = 'DELETE' THEN " +
                "RAISE EXCEPTION 'teslimat kaydi silinemez (kayit korunur)'; " +
                "END IF; " +
                "IF NEW.iade_kapanis_zamani IS DISTINCT FROM OLD.iade_kapanis_zamani " +
                "AND OLD.iade_kapanis_zamani IS NOT NULL THEN " +
                "RAISE EXCEPTION 'iade kapanisi degistirilemez'; " +
                "END IF; " +
                "IF OLD.durum IN ('TeslimEdildi', 'Basarisiz') THEN " +
                "IF NOT (" +
                "OLD.iade_kapanis_zamani IS NULL AND " +
                "NEW.iade_kapanis_zamani IS NOT NULL AND " +
                "NEW.id IS NOT DISTINCT FROM OLD.id AND " +
                "NEW.isletme_id IS NOT DISTINCT FROM OLD.isletme_id AND " +
                "NEW.siparis_id IS NOT DISTINCT FROM OLD.siparis_id AND " +
                "NEW.gorev_id IS NOT DISTINCT FROM OLD.gorev_id AND " +
                "NEW.durum IS NOT DISTINCT FROM OLD.durum AND " +
                "NEW.olusturma_zamani IS NOT DISTINCT FROM OLD.olusturma_zamani AND " +
                "NEW.kapanis_zamani IS NOT DISTINCT FROM OLD.kapanis_zamani" +
                ") THEN " +
                "RAISE EXCEPTION 'terminal durumdaki teslimat degistirilemez'; " +
                "END IF; " +
                "END IF; " +
                "IF NEW.id IS DISTINCT FROM OLD.id OR " +
                "NEW.isletme_id IS DISTINCT FROM OLD.isletme_id OR " +
                "NEW.siparis_id IS DISTINCT FROM OLD.siparis_id OR " +
                "NEW.olusturma_zamani IS DISTINCT FROM OLD.olusturma_zamani THEN " +
                "RAISE EXCEPTION 'teslimat kayit alanlari degistirilemez'; " +
                "END IF; " +
                "IF NEW.durum IS DISTINCT FROM OLD.durum AND NOT (" +
                "(OLD.durum = 'Planlandi' AND NEW.durum = 'Yuklendi') OR " +
                "(OLD.durum = 'Yuklendi' AND NEW.durum = 'Yolda') OR " +
                "(OLD.durum = 'Yolda' AND NEW.durum IN " +
                "('TeslimEdildi', 'Basarisiz'))) THEN " +
                "RAISE EXCEPTION 'gecersiz teslimat durum gecisi'; " +
                "END IF; " +
                "RETURN NEW; " +
                "END $$",
            ]),

        // TBP-184 / SOT-REP-001: gunluk teslimat projection'i
        // (Sales rapor_satis_gun kalibi). Yalniz ekler: mevcut kolon ve
        // satirlara dokunmaz.
        new TenantMigrationAdimi(
            RaporTeslimatSurumu,
            [
                // Tek tablo hem teslimat hem deneme kapanislarini tasir: yalniz
                // basarisiz denemesi olan gun de rapora satir olarak girer.
                "CREATE TABLE IF NOT EXISTS tup.rapor_teslimat_gun ( " +
                "isletme_id uuid NOT NULL, " +
                "is_gunu date NOT NULL, " +
                "teslim_edilen_adet integer NOT NULL, " +
                "basarisiz_adet integer NOT NULL, " +
                "alinan_bos_toplam integer NOT NULL, " +
                "musteri_yok_adet integer NOT NULL, " +
                "adres_hatali_adet integer NOT NULL, " +
                "odeme_reddi_adet integer NOT NULL, " +
                "diger_adet integer NOT NULL, " +
                "guncelleme_zamani timestamptz NOT NULL, " +
                "CONSTRAINT pk_rapor_teslimat_gun PRIMARY KEY (isletme_id, is_gunu), " +
                "CONSTRAINT ck_rtg_adetler CHECK (teslim_edilen_adet >= 0 AND " +
                "basarisiz_adet >= 0 AND alinan_bos_toplam >= 0 AND " +
                "musteri_yok_adet >= 0 AND adres_hatali_adet >= 0 AND " +
                "odeme_reddi_adet >= 0 AND diger_adet >= 0), " +
                "CONSTRAINT fk_rtg_isletme FOREIGN KEY (isletme_id) " +
                "REFERENCES tup.isletme (id))",

                // Gun araligiyla okuyan beklenen-satir fonksiyonu ve kurye
                // raporu tum gecmisi taramasin.
                "CREATE INDEX IF NOT EXISTS ix_teslimat_kapanis " +
                "ON tup.teslimat (isletme_id, kapanis_zamani) " +
                "WHERE kapanis_zamani IS NOT NULL",

                "CREATE INDEX IF NOT EXISTS ix_deneme_kapanis " +
                "ON tup.teslimat_denemesi (isletme_id, kapanis_zamani) " +
                "WHERE kapanis_zamani IS NOT NULL",

                // Besleme: kapanis_zamani'nin ilk yazildigi satir gecisi sayilir.
                // Iade kapanisi terminal teslimati yeniden gunceller; OLD
                // denetimi onun ikinci kez sayilmasini engeller.
                "CREATE OR REPLACE FUNCTION tup.rapor_teslimat_gun_uygula() " +
                "RETURNS trigger LANGUAGE plpgsql AS $$ " +
                "DECLARE v_olay text; v_bos integer := 0; " +
                "BEGIN " +
                "IF NEW.kapanis_zamani IS NULL THEN RETURN NULL; END IF; " +
                "IF TG_OP = 'UPDATE' THEN " +
                "IF OLD.kapanis_zamani IS NOT NULL THEN RETURN NULL; END IF; " +
                "END IF; " +
                "IF TG_TABLE_NAME = 'teslimat' THEN " +
                "v_olay := NEW.durum; " +
                "ELSIF NEW.durum = 'IptalEdildi' THEN " +
                "RETURN NULL; " +
                "ELSE " +
                "v_olay := NEW.neden_kodu; " +
                "v_bos := COALESCE(NEW.alinan_bos_adet, 0); " +
                "END IF; " +
                "INSERT INTO tup.rapor_teslimat_gun AS r " +
                "(isletme_id, is_gunu, teslim_edilen_adet, basarisiz_adet, alinan_bos_toplam, musteri_yok_adet, adres_hatali_adet, odeme_reddi_adet, diger_adet, guncelleme_zamani) " +
                "VALUES (NEW.isletme_id, " +
                "(NEW.kapanis_zamani AT TIME ZONE 'Europe/Istanbul')::date, " +
                "CASE WHEN v_olay = 'TeslimEdildi' THEN 1 ELSE 0 END, " +
                "CASE WHEN v_olay = 'Basarisiz' THEN 1 ELSE 0 END, " +
                "v_bos, " +
                "CASE WHEN v_olay = 'MUSTERI_YOK' THEN 1 ELSE 0 END, " +
                "CASE WHEN v_olay = 'ADRES_HATALI' THEN 1 ELSE 0 END, " +
                "CASE WHEN v_olay = 'ODEME_REDDI' THEN 1 ELSE 0 END, " +
                "CASE WHEN v_olay = 'DIGER' THEN 1 ELSE 0 END, " +
                "NEW.kapanis_zamani) " +
                "ON CONFLICT (isletme_id, is_gunu) DO UPDATE SET " +
                "teslim_edilen_adet = r.teslim_edilen_adet + EXCLUDED.teslim_edilen_adet, " +
                "basarisiz_adet = r.basarisiz_adet + EXCLUDED.basarisiz_adet, " +
                "alinan_bos_toplam = r.alinan_bos_toplam + EXCLUDED.alinan_bos_toplam, " +
                "musteri_yok_adet = r.musteri_yok_adet + EXCLUDED.musteri_yok_adet, " +
                "adres_hatali_adet = r.adres_hatali_adet + EXCLUDED.adres_hatali_adet, " +
                "odeme_reddi_adet = r.odeme_reddi_adet + EXCLUDED.odeme_reddi_adet, " +
                "diger_adet = r.diger_adet + EXCLUDED.diger_adet, " +
                "guncelleme_zamani = GREATEST(r.guncelleme_zamani, EXCLUDED.guncelleme_zamani); " +
                "RETURN NULL; " +
                "END $$",

                "DROP TRIGGER IF EXISTS trg_rtg_teslimat ON tup.teslimat",

                "CREATE TRIGGER trg_rtg_teslimat AFTER INSERT OR UPDATE " +
                "ON tup.teslimat FOR EACH ROW " +
                "EXECUTE FUNCTION tup.rapor_teslimat_gun_uygula()",

                "DROP TRIGGER IF EXISTS trg_rtg_deneme ON tup.teslimat_denemesi",

                "CREATE TRIGGER trg_rtg_deneme AFTER INSERT OR UPDATE " +
                "ON tup.teslimat_denemesi FOR EACH ROW " +
                "EXECUTE FUNCTION tup.rapor_teslimat_gun_uygula()",

                // Kaynak kayitlardan beklenen satirlar; rebuild, uyum ve
                // dogrudan-yazim guard'i ayni hesabi kullanir. Sinirsiz okuma
                // '-infinity'/'infinity' gunleriyle yapilir.
                "CREATE OR REPLACE FUNCTION tup.rapor_teslimat_gun_beklenen( " +
                "p_isletme_id uuid, p_ilk date, p_son date) " +
                "RETURNS TABLE (is_gunu date, teslim_edilen_adet integer, basarisiz_adet integer, alinan_bos_toplam integer, musteri_yok_adet integer, adres_hatali_adet integer, odeme_reddi_adet integer, diger_adet integer, " +
                "guncelleme_zamani timestamptz) " +
                "LANGUAGE sql STABLE AS $$ " +
                "SELECT (o.zaman AT TIME ZONE 'Europe/Istanbul')::date, " +
                "(count(*) FILTER (WHERE o.olay = 'TeslimEdildi'))::int, " +
                "(count(*) FILTER (WHERE o.olay = 'Basarisiz'))::int, " +
                "sum(o.bos)::int, " +
                "(count(*) FILTER (WHERE o.olay = 'MUSTERI_YOK'))::int, " +
                "(count(*) FILTER (WHERE o.olay = 'ADRES_HATALI'))::int, " +
                "(count(*) FILTER (WHERE o.olay = 'ODEME_REDDI'))::int, " +
                "(count(*) FILTER (WHERE o.olay = 'DIGER'))::int, " +
                "max(o.zaman) " +
                "FROM ( " +
                "SELECT t.kapanis_zamani AS zaman, t.durum AS olay, 0 AS bos " +
                "FROM tup.teslimat t " +
                "WHERE t.isletme_id = p_isletme_id AND " +
                "t.kapanis_zamani >= (p_ilk::timestamp AT TIME ZONE 'Europe/Istanbul') AND " +
                "t.kapanis_zamani < ((p_son + 1)::timestamp AT TIME ZONE 'Europe/Istanbul') " +
                "UNION ALL " +
                "SELECT d.kapanis_zamani, d.neden_kodu, COALESCE(d.alinan_bos_adet, 0) " +
                "FROM tup.teslimat_denemesi d " +
                "WHERE d.isletme_id = p_isletme_id AND " +
                "d.durum IN ('TeslimEdildi', 'Basarisiz') AND " +
                "d.kapanis_zamani >= (p_ilk::timestamp AT TIME ZONE 'Europe/Istanbul') AND " +
                "d.kapanis_zamani < ((p_son + 1)::timestamp AT TIME ZONE 'Europe/Istanbul')) o " +
                "GROUP BY 1 $$",

                // Kilit projection'dadir: kapanis yazan her tx trigger'la bu
                // tabloya da yazar, kilit alininca yarim kapanis kalmaz.
                "CREATE OR REPLACE FUNCTION tup.rapor_teslimat_gun_rebuild(p_isletme_id uuid) " +
                "RETURNS void LANGUAGE plpgsql AS $$ " +
                "BEGIN " +
                "LOCK TABLE tup.rapor_teslimat_gun IN SHARE ROW EXCLUSIVE MODE; " +
                "DELETE FROM tup.rapor_teslimat_gun r " +
                "WHERE r.isletme_id = p_isletme_id AND NOT EXISTS ( " +
                "SELECT 1 FROM tup.rapor_teslimat_gun_beklenen( " +
                "r.isletme_id, r.is_gunu, r.is_gunu)); " +
                "INSERT INTO tup.rapor_teslimat_gun " +
                "(isletme_id, is_gunu, teslim_edilen_adet, basarisiz_adet, alinan_bos_toplam, musteri_yok_adet, adres_hatali_adet, odeme_reddi_adet, diger_adet, guncelleme_zamani) " +
                "SELECT p_isletme_id, e.* " +
                "FROM tup.rapor_teslimat_gun_beklenen(p_isletme_id, '-infinity', 'infinity') e " +
                "ON CONFLICT (isletme_id, is_gunu) DO UPDATE SET " +
                "teslim_edilen_adet = EXCLUDED.teslim_edilen_adet, " +
                "basarisiz_adet = EXCLUDED.basarisiz_adet, " +
                "alinan_bos_toplam = EXCLUDED.alinan_bos_toplam, " +
                "musteri_yok_adet = EXCLUDED.musteri_yok_adet, " +
                "adres_hatali_adet = EXCLUDED.adres_hatali_adet, " +
                "odeme_reddi_adet = EXCLUDED.odeme_reddi_adet, " +
                "diger_adet = EXCLUDED.diger_adet, " +
                "guncelleme_zamani = EXCLUDED.guncelleme_zamani; " +
                "END $$",

                // Trigger disindan yalniz beklenen satirin aynisi yazilabilir
                // (rebuild'in urettigi); silme ancak gunun kaynagi yoksa gecer.
                "CREATE OR REPLACE FUNCTION tup.rapor_teslimat_gun_dogrudan_engelle() " +
                "RETURNS trigger LANGUAGE plpgsql AS $$ " +
                "BEGIN " +
                "IF TG_OP = 'DELETE' THEN " +
                "IF NOT EXISTS (SELECT 1 FROM tup.rapor_teslimat_gun_beklenen( " +
                "OLD.isletme_id, OLD.is_gunu, OLD.is_gunu)) THEN RETURN OLD; END IF; " +
                "ELSIF TG_OP = 'INSERT' OR (NEW.isletme_id = OLD.isletme_id AND " +
                "NEW.is_gunu = OLD.is_gunu) THEN " +
                "IF EXISTS (SELECT 1 FROM tup.rapor_teslimat_gun_beklenen( " +
                "NEW.isletme_id, NEW.is_gunu, NEW.is_gunu) e " +
                "WHERE ROW(e.*) IS NOT DISTINCT FROM ROW(NEW.is_gunu, " +
                "NEW.teslim_edilen_adet, NEW.basarisiz_adet, NEW.alinan_bos_toplam, " +
                "NEW.musteri_yok_adet, NEW.adres_hatali_adet, NEW.odeme_reddi_adet, NEW.diger_adet, " +
                "NEW.guncelleme_zamani)) THEN RETURN NEW; END IF; " +
                "END IF; " +
                "RAISE EXCEPTION 'rapor_teslimat_gun yalniz teslimat kapanislariyla yazilir'; " +
                "END $$",

                "DROP TRIGGER IF EXISTS trg_rtg_dogrudan ON tup.rapor_teslimat_gun",

                "CREATE TRIGGER trg_rtg_dogrudan BEFORE INSERT OR UPDATE OR DELETE " +
                "ON tup.rapor_teslimat_gun FOR EACH ROW WHEN (pg_trigger_depth() = 0) " +
                "EXECUTE FUNCTION tup.rapor_teslimat_gun_dogrudan_engelle()",

                "DROP TRIGGER IF EXISTS trg_rtg_truncate ON tup.rapor_teslimat_gun",

                "CREATE TRIGGER trg_rtg_truncate BEFORE TRUNCATE " +
                "ON tup.rapor_teslimat_gun FOR EACH STATEMENT EXECUTE FUNCTION tup.append_only_engelle()",

                "CREATE TABLE IF NOT EXISTS tup.rapor_teslimat_uyum ( " +
                "id uuid NOT NULL, " +
                "isletme_id uuid NOT NULL, " +
                "drift_var boolean NOT NULL, " +
                "kalem_sayisi integer NOT NULL, " +
                "onarildi boolean NOT NULL, " +
                "detay varchar(4000) NOT NULL, " +
                "calisma_zamani timestamptz NOT NULL, " +
                "CONSTRAINT pk_rapor_teslimat_uyum PRIMARY KEY (id), " +
                "CONSTRAINT ck_rtu_drift CHECK (kalem_sayisi >= 0 AND " +
                "drift_var = (kalem_sayisi > 0)), " +
                "CONSTRAINT ck_rtu_onarim CHECK (onarildi = false OR drift_var), " +
                "CONSTRAINT fk_rtu_isletme FOREIGN KEY (isletme_id) " +
                "REFERENCES tup.isletme (id))",

                "CREATE INDEX IF NOT EXISTS ix_rapor_teslimat_uyum_isletme " +
                "ON tup.rapor_teslimat_uyum (isletme_id, calisma_zamani)",

                "DROP TRIGGER IF EXISTS trg_rtu_append_only ON tup.rapor_teslimat_uyum",

                "CREATE TRIGGER trg_rtu_append_only BEFORE UPDATE OR DELETE " +
                "ON tup.rapor_teslimat_uyum FOR EACH ROW EXECUTE FUNCTION tup.append_only_engelle()",

                "DROP TRIGGER IF EXISTS trg_rtu_truncate ON tup.rapor_teslimat_uyum",

                "CREATE TRIGGER trg_rtu_truncate BEFORE TRUNCATE " +
                "ON tup.rapor_teslimat_uyum FOR EACH STATEMENT EXECUTE FUNCTION tup.append_only_engelle()",

                // Trigger'lar yalniz sonraki kapanislari besler; mevcut
                // tenant'larin gecmisi burada toplanir.
                "SELECT tup.rapor_teslimat_gun_rebuild(i.id) FROM tup.isletme i",
            ]),
        // TBP-185: transactional outbox. Kaynak state ile ayni
        // transaction'da yazilir; yalniz ADR-014 ortak metadata'sini tasir.
        new TenantMigrationAdimi(
            TeslimatOlaySurumu,
            [
                "CREATE TABLE IF NOT EXISTS tup.teslimat_olay (" +
                "message_id uuid CONSTRAINT pk_teslimat_olay PRIMARY KEY, " +
                "isletme_id uuid NOT NULL, " +
                "olay_adi varchar(80) NOT NULL, " +
                "schema_revision integer NOT NULL, " +
                "correlation_id varchar(100) NOT NULL, " +
                "causation_id varchar(100) NOT NULL, " +
                "kaynak_id uuid NOT NULL, " +
                "kaynak_version integer NOT NULL, " +
                "olustugu_zaman timestamptz NOT NULL, " +
                "CONSTRAINT ck_teslimat_olay_id_v7 CHECK (uuid_extract_version(message_id) = 7), " +
                "CONSTRAINT ck_teslimat_olay_surum CHECK (schema_revision >= 1 AND kaynak_version >= 1), " +
                "CONSTRAINT fk_teslimat_olay_isletme FOREIGN KEY (isletme_id) " +
                "REFERENCES tup.isletme (id), " +
                "CONSTRAINT ux_teslimat_olay_kaynak " +
                "UNIQUE (isletme_id, olay_adi, kaynak_id, kaynak_version))",

                "DROP TRIGGER IF EXISTS trg_teslimat_olay_append_only ON tup.teslimat_olay",

                "CREATE TRIGGER trg_teslimat_olay_append_only BEFORE UPDATE OR DELETE " +
                "ON tup.teslimat_olay FOR EACH ROW EXECUTE FUNCTION tup.append_only_engelle()",

                "DROP TRIGGER IF EXISTS trg_teslimat_olay_truncate ON tup.teslimat_olay",

                "CREATE TRIGGER trg_teslimat_olay_truncate BEFORE TRUNCATE " +
                "ON tup.teslimat_olay FOR EACH STATEMENT EXECUTE FUNCTION tup.append_only_engelle()",
            ]),
    ];
}
