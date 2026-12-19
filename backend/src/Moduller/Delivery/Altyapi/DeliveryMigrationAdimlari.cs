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
    ];
}
