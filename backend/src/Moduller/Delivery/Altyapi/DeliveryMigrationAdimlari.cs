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
    ];
}
