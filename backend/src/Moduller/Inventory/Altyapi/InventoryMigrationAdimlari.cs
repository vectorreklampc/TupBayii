using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Inventory.Altyapi;

// TBP-108 / ADR-016: Inventory'nin tup semasi DDL adimlari — diger modul
// kataloglariyla ayni kalip; SqlTenantMigrationUygulayici forward-only ve
// idempotent uygular. depo ve musteri referanslari ayni tenant DB icindeki
// sahip modul tablolarina bilesik FK tasir (moduller arasi tablo FK'si tek
// fiziksel DB'de izinlidir; sahiplik kurali yalniz yazma yetkisini sinirlar).
public static class InventoryMigrationAdimlari
{
    public const string StokLokasyonSurumu = "20261218090000_StokLokasyonSema";

    public const string StokHareketSurumu = "20261218100000_StokHareketSema";

    public const string StokSayimSurumu = "20261218110000_StokSayimSema";

    public const string StokHareketTekTarafSurumu = "20261218190000_StokHareketTekTaraf";

    public const string StokKilitSirasiSurumu = "20261218200000_StokBakiyeKilitSirasi";

    public const string StokUyumSurumu = "20261219100000_StokUyumSema";

    public const string MusteriLokasyonBackfillSurumu = "20261231130000_MusteriLokasyonBackfill";

    public static readonly IReadOnlyList<TenantMigrationAdimi> Adimlar =
    [
        // TBP-108 / SOT-INV-001 / INV-STK-003: kapali lokasyon kumesi —
        // Depo (tup.depo'ya bilesik FK), Arac (Fleet kimligi, fiziksel FK
        // yok — Fleet modulu sonraki faz), Musteri (tup.musteri'ye
        // bilesik FK). Her fiziksel hedefin tek aktif lokasyon kaydi
        // kismi unique indekslerle zorlanir.
        new TenantMigrationAdimi(
            StokLokasyonSurumu,
            [
                "CREATE TABLE IF NOT EXISTS tup.stok_lokasyon (" +
                "id uuid CONSTRAINT pk_stok_lokasyon PRIMARY KEY, " +
                "isletme_id uuid NOT NULL, " +
                "turu varchar(10) NOT NULL, " +
                "depo_id uuid, " +
                "arac_id uuid, " +
                "musteri_id uuid, " +
                "olusturma_zamani timestamptz NOT NULL, " +
                "guncelleme_zamani timestamptz NOT NULL, " +
                "pasiflestirme_zamani timestamptz, " +
                "CONSTRAINT ck_lokasyon_id_v7 CHECK (uuid_extract_version(id) = 7), " +
                "CONSTRAINT ck_lokasyon_turu CHECK (turu IN ('Depo', 'Arac', 'Musteri')), " +
                "CONSTRAINT ck_lokasyon_tek_hedef CHECK (" +
                "(turu = 'Depo' AND depo_id IS NOT NULL AND arac_id IS NULL AND musteri_id IS NULL) OR " +
                "(turu = 'Arac' AND arac_id IS NOT NULL AND depo_id IS NULL AND musteri_id IS NULL) OR " +
                "(turu = 'Musteri' AND musteri_id IS NOT NULL AND depo_id IS NULL AND arac_id IS NULL)), " +
                "CONSTRAINT ck_lokasyon_pasif " +
                "CHECK (pasiflestirme_zamani IS NULL OR pasiflestirme_zamani >= olusturma_zamani), " +
                "CONSTRAINT fk_lokasyon_isletme FOREIGN KEY (isletme_id) REFERENCES tup.isletme(id), " +
                "CONSTRAINT fk_lokasyon_depo FOREIGN KEY (isletme_id, depo_id) " +
                "REFERENCES tup.depo (isletme_id, id), " +
                "CONSTRAINT fk_lokasyon_musteri FOREIGN KEY (isletme_id, musteri_id) " +
                "REFERENCES tup.musteri (isletme_id, id))",

                "CREATE INDEX IF NOT EXISTS ix_stok_lokasyon_isletme_id " +
                "ON tup.stok_lokasyon (isletme_id)",

                // Her fiziksel hedefin ayni anda tek aktif lokasyon kaydi
                // olur; pasiflestirilen kayit hedefi serbest birakir.
                "CREATE UNIQUE INDEX IF NOT EXISTS ux_lokasyon_depo_aktif " +
                "ON tup.stok_lokasyon (depo_id) " +
                "WHERE depo_id IS NOT NULL AND pasiflestirme_zamani IS NULL",

                "CREATE UNIQUE INDEX IF NOT EXISTS ux_lokasyon_arac_aktif " +
                "ON tup.stok_lokasyon (arac_id) " +
                "WHERE arac_id IS NOT NULL AND pasiflestirme_zamani IS NULL",

                "CREATE UNIQUE INDEX IF NOT EXISTS ux_lokasyon_musteri_aktif " +
                "ON tup.stok_lokasyon (musteri_id) " +
                "WHERE musteri_id IS NOT NULL AND pasiflestirme_zamani IS NULL",
            ]),

        // TBP-109 / SOT-INV-002..003 / INV-STK-001..005: hareket defteri ve
        // stok projection'i. Defter append-only'dir; projection yalniz
        // hareket trigger'i uzerinden yazilir (dogrudan yazim
        // pg_trigger_depth()=0 kosuluyla engellenir). Bilesik FK'ler kayit
        // ve hedefleri ayni isletmeye baglar.
        new TenantMigrationAdimi(
            StokHareketSurumu,
            [
                // Hareket kayitlari lokasyonu (isletme_id, id) bilesik
                // anahtariyla referanslar (kendi modul tablomuz).
                "CREATE UNIQUE INDEX IF NOT EXISTS ux_lokasyon_isletme_id " +
                "ON tup.stok_lokasyon (isletme_id, id)",

                "CREATE TABLE IF NOT EXISTS tup.stok_hareket (" +
                "id uuid CONSTRAINT pk_stok_hareket PRIMARY KEY, " +
                "isletme_id uuid NOT NULL, " +
                "tup_turu_id uuid NOT NULL, " +
                "hareket_turu varchar(40) NOT NULL, " +
                "kaynak_lokasyon_id uuid, " +
                "kaynak_durumu varchar(10), " +
                "hedef_lokasyon_id uuid, " +
                "hedef_durumu varchar(10), " +
                "miktar integer NOT NULL, " +
                "hareket_anahtari varchar(64) NOT NULL, " +
                "ters_kayit_id uuid, " +
                "olusturma_zamani timestamptz NOT NULL, " +
                "CONSTRAINT ck_hareket_id_v7 CHECK (uuid_extract_version(id) = 7), " +
                "CONSTRAINT ck_hareket_turu " +
                "CHECK (char_length(btrim(hareket_turu, E' \\t\\n\\r\\f\\v')) BETWEEN 1 AND 40), " +
                "CONSTRAINT ck_hareket_miktar CHECK (miktar > 0), " +
                "CONSTRAINT ck_hareket_yon " +
                "CHECK (kaynak_lokasyon_id IS NOT NULL OR hedef_lokasyon_id IS NOT NULL), " +
                // Kaynak durumu ancak kaynak lokasyonuyla birlikte gelir;
                // deger kapali kumedendir (INV-STK-002).
                "CONSTRAINT ck_hareket_kaynak_durum CHECK (" +
                "(kaynak_lokasyon_id IS NULL) = (kaynak_durumu IS NULL) AND " +
                "(kaynak_durumu IS NULL OR kaynak_durumu IN ('Dolu', 'Bos'))), " +
                "CONSTRAINT ck_hareket_hedef_durum CHECK (" +
                "(hedef_lokasyon_id IS NULL) = (hedef_durumu IS NULL) AND " +
                "(hedef_durumu IS NULL OR hedef_durumu IN ('Dolu', 'Bos'))), " +
                // Iki-uclu turlerin (transfer + musteri teslim/alim) iki
                // lokasyonu da dolu olmak zorundadir; tek tarafli yazim
                // tulerin sessizce kaybolmasina yol acar (INV-STK-001).
                "CONSTRAINT ck_hareket_iki_uclu CHECK (" +
                "hareket_turu NOT IN ('DepodanAraca', 'AractanDepoya', " +
                "'AractanMusteriyeTeslim', 'MusteridenBosAlim') OR " +
                "(kaynak_lokasyon_id IS NOT NULL AND hedef_lokasyon_id IS NOT NULL)), " +
                // Transfer hareketlerinde ayni tupler tasidigindan iki
                // tarafin durumu aynidir (SOT-CYL-001 tur sozlugu).
                "CONSTRAINT ck_hareket_transfer_durum CHECK (" +
                "hareket_turu NOT IN ('DepodanAraca', 'AractanDepoya') OR " +
                "kaynak_durumu = hedef_durumu), " +
                "CONSTRAINT fk_hareket_isletme FOREIGN KEY (isletme_id) REFERENCES tup.isletme(id), " +
                "CONSTRAINT fk_hareket_tup_turu FOREIGN KEY (isletme_id, tup_turu_id) " +
                "REFERENCES tup.tup_turu (isletme_id, id), " +
                "CONSTRAINT fk_hareket_kaynak FOREIGN KEY (isletme_id, kaynak_lokasyon_id) " +
                "REFERENCES tup.stok_lokasyon (isletme_id, id), " +
                "CONSTRAINT fk_hareket_hedef FOREIGN KEY (isletme_id, hedef_lokasyon_id) " +
                "REFERENCES tup.stok_lokasyon (isletme_id, id), " +
                "CONSTRAINT fk_hareket_ters FOREIGN KEY (ters_kayit_id) " +
                "REFERENCES tup.stok_hareket (id))",

                "CREATE INDEX IF NOT EXISTS ix_hareket_isletme_id " +
                "ON tup.stok_hareket (isletme_id)",

                "CREATE INDEX IF NOT EXISTS ix_hareket_kaynak " +
                "ON tup.stok_hareket (kaynak_lokasyon_id) WHERE kaynak_lokasyon_id IS NOT NULL",

                "CREATE INDEX IF NOT EXISTS ix_hareket_hedef " +
                "ON tup.stok_hareket (hedef_lokasyon_id) WHERE hedef_lokasyon_id IS NOT NULL",

                // INV-FIN/INV-STK-005: hareket anahtari intent'ten gelir;
                // ayni isletmede ayni anahtar tek kayit uretir (atomik
                // unique claim — check-then-act yok).
                "CREATE UNIQUE INDEX IF NOT EXISTS ux_hareket_anahtar " +
                "ON tup.stok_hareket (isletme_id, hareket_anahtari)",

                // INV-STK-004: bir hareketin tek bagli ters kaydi olur.
                "CREATE UNIQUE INDEX IF NOT EXISTS ux_hareket_ters_tek " +
                "ON tup.stok_hareket (ters_kayit_id) WHERE ters_kayit_id IS NOT NULL",

                // INV-STK-001/004: defter append-only'dir (Pricing'in
                // append_only_engelle fonksiyonu bu surumden once kurulur).
                "DROP TRIGGER IF EXISTS trg_hareket_append_only ON tup.stok_hareket",
                "CREATE TRIGGER trg_hareket_append_only BEFORE UPDATE OR DELETE " +
                "ON tup.stok_hareket FOR EACH ROW EXECUTE FUNCTION tup.append_only_engelle()",
                "DROP TRIGGER IF EXISTS trg_hareket_truncate ON tup.stok_hareket",
                "CREATE TRIGGER trg_hareket_truncate BEFORE TRUNCATE " +
                "ON tup.stok_hareket FOR EACH STATEMENT EXECUTE FUNCTION tup.append_only_engelle()",

                // SOT-INV-003: projection (lokasyon, tup turu, durum) bazinda
                // net miktar; ledger'dan uretilir, authoritative degildir.
                "CREATE TABLE IF NOT EXISTS tup.stok_bakiye (" +
                "isletme_id uuid NOT NULL, " +
                "lokasyon_id uuid NOT NULL, " +
                "tup_turu_id uuid NOT NULL, " +
                "stok_durumu varchar(10) NOT NULL, " +
                "miktar integer NOT NULL, " +
                "guncelleme_zamani timestamptz NOT NULL, " +
                "CONSTRAINT pk_stok_bakiye " +
                "PRIMARY KEY (isletme_id, lokasyon_id, tup_turu_id, stok_durumu), " +
                "CONSTRAINT ck_bakiye_durum CHECK (stok_durumu IN ('Dolu', 'Bos')), " +
                "CONSTRAINT ck_bakiye_miktar CHECK (miktar >= 0), " +
                "CONSTRAINT fk_bakiye_lokasyon FOREIGN KEY (isletme_id, lokasyon_id) " +
                "REFERENCES tup.stok_lokasyon (isletme_id, id), " +
                "CONSTRAINT fk_bakiye_tup_turu FOREIGN KEY (isletme_id, tup_turu_id) " +
                "REFERENCES tup.tup_turu (isletme_id, id))",

                // Projection defterle ayni transaction'da guncellenir:
                // kaynak lokasyondan miktar duser, hedef lokasyona eklenir.
                // Kaynak taraf UPDATE-first calisir: INSERT..ON CONFLICT'te
                // CHECK kisiti conflict tespitinden once degerlendirilir,
                // eksi aday satir arbiter index'e ulasmadan reddedilir.
                // Mevcut olmayan bakiyeden dusum NOT FOUND daliyla yine
                // eksi insert'e duser ve ck_bakiye_miktar ile reddedilir.
                "CREATE OR REPLACE FUNCTION tup.stok_bakiye_uygula() RETURNS trigger " +
                "LANGUAGE plpgsql AS $$ BEGIN " +
                "IF NEW.kaynak_lokasyon_id IS NOT NULL THEN " +
                "UPDATE tup.stok_bakiye " +
                "SET miktar = miktar - NEW.miktar, " +
                "guncelleme_zamani = NEW.olusturma_zamani " +
                "WHERE isletme_id = NEW.isletme_id " +
                "AND lokasyon_id = NEW.kaynak_lokasyon_id " +
                "AND tup_turu_id = NEW.tup_turu_id " +
                "AND stok_durumu = NEW.kaynak_durumu; " +
                "IF NOT FOUND THEN " +
                "INSERT INTO tup.stok_bakiye " +
                "(isletme_id, lokasyon_id, tup_turu_id, stok_durumu, miktar, guncelleme_zamani) " +
                "VALUES (NEW.isletme_id, NEW.kaynak_lokasyon_id, NEW.tup_turu_id, " +
                "NEW.kaynak_durumu, -NEW.miktar, NEW.olusturma_zamani); " +
                "END IF; " +
                "END IF; " +
                "IF NEW.hedef_lokasyon_id IS NOT NULL THEN " +
                "INSERT INTO tup.stok_bakiye " +
                "(isletme_id, lokasyon_id, tup_turu_id, stok_durumu, miktar, guncelleme_zamani) " +
                "VALUES (NEW.isletme_id, NEW.hedef_lokasyon_id, NEW.tup_turu_id, " +
                "NEW.hedef_durumu, NEW.miktar, NEW.olusturma_zamani) " +
                "ON CONFLICT (isletme_id, lokasyon_id, tup_turu_id, stok_durumu) " +
                "DO UPDATE SET miktar = tup.stok_bakiye.miktar + NEW.miktar, " +
                "guncelleme_zamani = NEW.olusturma_zamani; " +
                "END IF; " +
                "RETURN NEW; " +
                "END $$",

                "DROP TRIGGER IF EXISTS trg_hareket_bakiye ON tup.stok_hareket",
                "CREATE TRIGGER trg_hareket_bakiye AFTER INSERT " +
                "ON tup.stok_hareket FOR EACH ROW EXECUTE FUNCTION tup.stok_bakiye_uygula()",

                // Projection'a dogrudan yazim yasaktir (SOT-INV-003):
                // ledger disi bakiye set etme BLOCKED. pg_trigger_depth()
                // = 0 kosulu yalniz dogrudan yazimlari yakalar; hareket
                // trigger'inin (derinlik >= 1) yazimlari serbesttir.
                "CREATE OR REPLACE FUNCTION tup.stok_bakiye_dogrudan_yazim_engelle() " +
                "RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN " +
                "RAISE EXCEPTION 'stok_bakiye yalniz hareket defteri uzerinden yazilir'; " +
                "END $$",
                "DROP TRIGGER IF EXISTS trg_bakiye_dogrudan ON tup.stok_bakiye",
                "CREATE TRIGGER trg_bakiye_dogrudan BEFORE INSERT OR UPDATE OR DELETE " +
                "ON tup.stok_bakiye FOR EACH ROW WHEN (pg_trigger_depth() = 0) " +
                "EXECUTE FUNCTION tup.stok_bakiye_dogrudan_yazim_engelle()",
                "DROP TRIGGER IF EXISTS trg_bakiye_truncate ON tup.stok_bakiye",
                "CREATE TRIGGER trg_bakiye_truncate BEFORE TRUNCATE " +
                "ON tup.stok_bakiye FOR EACH STATEMENT " +
                "EXECUTE FUNCTION tup.stok_bakiye_dogrudan_yazim_engelle()",
            ]),

        // TBP-110 / SOT-INV-004: sayim tutanagi ve sayim kalemleri.
        // Stok dogrudan degistirilmez; farklar onay sonrasi
        // SayimFarkDuzeltme hareketleriyle deftere yazilir. Tutanak
        // terminal durumlarda degisime kapali ve silinemez; kalem
        // satirlari sayim Acik'tan ciktiktan sonra dondurulur.
        new TenantMigrationAdimi(
            StokSayimSurumu,
            [
                "CREATE TABLE IF NOT EXISTS tup.stok_sayim (" +
                "id uuid CONSTRAINT pk_stok_sayim PRIMARY KEY, " +
                "isletme_id uuid NOT NULL, " +
                "lokasyon_id uuid NOT NULL, " +
                "durum varchar(12) NOT NULL, " +
                "gerekce varchar(200), " +
                "olusturma_zamani timestamptz NOT NULL, " +
                "gonderme_zamani timestamptz, " +
                "onay_zamani timestamptz, " +
                "uygulama_zamani timestamptz, " +
                "iptal_zamani timestamptz, " +
                "CONSTRAINT ck_sayim_id_v7 CHECK (uuid_extract_version(id) = 7), " +
                "CONSTRAINT ck_sayim_durum CHECK (" +
                "durum IN ('Acik', 'OnayBekliyor', 'Onaylandi', 'Uygulandi', 'Iptal')), " +
                "CONSTRAINT ck_sayim_gerekce CHECK (gerekce IS NULL OR " +
                "char_length(btrim(gerekce, E' \\t\\n\\r\\f\\v')) BETWEEN 1 AND 200), " +
                // Durum ile zaman damgalari tutarli kalir ve onay/uygulama
                // sirasi bozulamaz (kapali gecis kumesi domain'de; bu
                // kisit yazici bypass'ina karsi derinlemesine savunmadir).
                "CONSTRAINT ck_sayim_zamanlar CHECK (" +
                "(durum <> 'Acik' OR (gonderme_zamani IS NULL AND onay_zamani IS NULL " +
                "AND uygulama_zamani IS NULL AND iptal_zamani IS NULL)) AND " +
                "(durum <> 'OnayBekliyor' OR (gonderme_zamani IS NOT NULL AND " +
                "onay_zamani IS NULL AND uygulama_zamani IS NULL AND iptal_zamani IS NULL)) AND " +
                "(durum <> 'Onaylandi' OR (gonderme_zamani IS NOT NULL AND " +
                "onay_zamani IS NOT NULL AND uygulama_zamani IS NULL AND iptal_zamani IS NULL)) AND " +
                "(durum <> 'Uygulandi' OR (gonderme_zamani IS NOT NULL AND " +
                "uygulama_zamani IS NOT NULL AND iptal_zamani IS NULL)) AND " +
                "(durum <> 'Iptal' OR (iptal_zamani IS NOT NULL AND uygulama_zamani IS NULL)) AND " +
                "(gonderme_zamani IS NULL OR gonderme_zamani >= olusturma_zamani) AND " +
                "(onay_zamani IS NULL OR gonderme_zamani IS NULL OR " +
                "onay_zamani >= gonderme_zamani) AND " +
                "(uygulama_zamani IS NULL OR gonderme_zamani IS NULL OR " +
                "uygulama_zamani >= gonderme_zamani) AND " +
                "(iptal_zamani IS NULL OR iptal_zamani >= olusturma_zamani)), " +
                "CONSTRAINT fk_sayim_isletme FOREIGN KEY (isletme_id) " +
                "REFERENCES tup.isletme(id), " +
                "CONSTRAINT fk_sayim_lokasyon FOREIGN KEY (isletme_id, lokasyon_id) " +
                "REFERENCES tup.stok_lokasyon (isletme_id, id))",

                // Kalem satiri (isletme_id, sayim_id) bilesik anahtariyla
                // tutanaga baglanir — isletme uyumu DB'de de zorlanir.
                "CREATE UNIQUE INDEX IF NOT EXISTS ux_sayim_isletme_id " +
                "ON tup.stok_sayim (isletme_id, id)",

                "CREATE INDEX IF NOT EXISTS ix_sayim_lokasyon " +
                "ON tup.stok_sayim (lokasyon_id)",

                "CREATE TABLE IF NOT EXISTS tup.stok_sayim_kalemi (" +
                "sayim_id uuid NOT NULL, " +
                "isletme_id uuid NOT NULL, " +
                "tup_turu_id uuid NOT NULL, " +
                "stok_durumu varchar(10) NOT NULL, " +
                "sayilan_miktar integer NOT NULL, " +
                "sistem_miktari integer NOT NULL, " +
                "fark integer NOT NULL, " +
                "CONSTRAINT pk_sayim_kalemi " +
                "PRIMARY KEY (sayim_id, tup_turu_id, stok_durumu), " +
                "CONSTRAINT ck_kalem_durum CHECK (stok_durumu IN ('Dolu', 'Bos')), " +
                "CONSTRAINT ck_kalem_sayilan CHECK (sayilan_miktar >= 0), " +
                "CONSTRAINT ck_kalem_sistem CHECK (sistem_miktari >= 0), " +
                "CONSTRAINT ck_kalem_fark " +
                "CHECK (fark = sayilan_miktar - sistem_miktari), " +
                "CONSTRAINT fk_kalem_isletme FOREIGN KEY (isletme_id) " +
                "REFERENCES tup.isletme(id), " +
                "CONSTRAINT fk_kalem_sayim FOREIGN KEY (isletme_id, sayim_id) " +
                "REFERENCES tup.stok_sayim (isletme_id, id), " +
                "CONSTRAINT fk_kalem_tup_turu FOREIGN KEY (isletme_id, tup_turu_id) " +
                "REFERENCES tup.tup_turu (isletme_id, id))",

                // Tutanak silinemez; Uygulandi/Iptal durumlari degisime
                // kapalidir (audit butunlugu).
                "CREATE OR REPLACE FUNCTION tup.stok_sayim_kilit_engelle() " +
                "RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN " +
                "IF TG_OP = 'DELETE' THEN " +
                "RAISE EXCEPTION 'stok_sayim kaydi silinemez (tutanak korunur)'; " +
                "END IF; " +
                "IF OLD.durum IN ('Uygulandi', 'Iptal') THEN " +
                "RAISE EXCEPTION 'terminal durumdaki sayim degistirilemez'; " +
                "END IF; " +
                "RETURN NEW; " +
                "END $$",
                "DROP TRIGGER IF EXISTS trg_sayim_kilit ON tup.stok_sayim",
                "CREATE TRIGGER trg_sayim_kilit BEFORE UPDATE OR DELETE " +
                "ON tup.stok_sayim FOR EACH ROW " +
                "EXECUTE FUNCTION tup.stok_sayim_kilit_engelle()",

                // Kalem satirlari yalniz sayim Acik'tayken eklenebilir veya
                // degistirilebilir; gonderim sonrasi satirlar karar
                // kaydidir ve dondurulur.
                // FOR SHARE satir kilidi durum okumasini eszamanli sayim
                // UPDATE'iyle serilestirir — kalem yazimi sayim
                // gecisinin commit'ini bekler ve yeni durumu gorur
                // (yaris kosulunda Acik gorulup onaya sunulan icerigin
                // sonradan degismesi engellenir).
                "CREATE OR REPLACE FUNCTION tup.stok_sayim_kalem_kilit_engelle() " +
                "RETURNS trigger LANGUAGE plpgsql AS $$ " +
                "DECLARE ust_sayim_id uuid; ust_durum varchar(12); " +
                "BEGIN " +
                "ust_sayim_id := CASE WHEN TG_OP = 'DELETE' THEN OLD.sayim_id " +
                "ELSE NEW.sayim_id END; " +
                "SELECT durum INTO ust_durum FROM tup.stok_sayim " +
                "WHERE id = ust_sayim_id FOR SHARE; " +
                "IF ust_durum IS DISTINCT FROM 'Acik' THEN " +
                "RAISE EXCEPTION 'sayim kalemleri yalniz Acik durumdayken degistirilebilir'; " +
                "END IF; " +
                "IF TG_OP = 'DELETE' THEN RETURN OLD; END IF; " +
                "RETURN NEW; " +
                "END $$",
                "DROP TRIGGER IF EXISTS trg_kalem_kilit ON tup.stok_sayim_kalemi",
                "CREATE TRIGGER trg_kalem_kilit BEFORE INSERT OR UPDATE OR DELETE " +
                "ON tup.stok_sayim_kalemi FOR EACH ROW " +
                "EXECUTE FUNCTION tup.stok_sayim_kalem_kilit_engelle()",
            ]),

        // TBP-113 / SOT-INV-002: tek-tarafli turlerin yon disiplininin
        // DB savunmasi. ck_hareket_iki_uclu iki-uclu turlerde eksik ucu
        // engelliyor; bu adim tersini zorlar — tedarik turlerinde
        // fazladan taraf ve sayim duzeltmesinde iki-tarafli (transfer
        // gorunumlu) kayit yazilamaz. Tur bazli zorunlu durum da
        // kisitlanir (kabul hedefi Dolu, iade kaynagi Bos).
        new TenantMigrationAdimi(
            StokHareketTekTarafSurumu,
            [
                "ALTER TABLE tup.stok_hareket " +
                "DROP CONSTRAINT IF EXISTS ck_hareket_tek_uclu",
                "ALTER TABLE tup.stok_hareket ADD CONSTRAINT ck_hareket_tek_uclu CHECK (" +
                "(hareket_turu <> 'TedariktenDoluKabul' OR " +
                "(kaynak_lokasyon_id IS NULL AND hedef_lokasyon_id IS NOT NULL)) AND " +
                "(hareket_turu <> 'TedarikciyeBosIade' OR " +
                "(hedef_lokasyon_id IS NULL AND kaynak_lokasyon_id IS NOT NULL)) AND " +
                "(hareket_turu <> 'SayimFarkDuzeltme' OR " +
                "(kaynak_lokasyon_id IS NULL) <> (hedef_lokasyon_id IS NULL)))",

                "ALTER TABLE tup.stok_hareket " +
                "DROP CONSTRAINT IF EXISTS ck_hareket_tedarik_durum",
                "ALTER TABLE tup.stok_hareket ADD CONSTRAINT ck_hareket_tedarik_durum CHECK (" +
                "(hareket_turu <> 'TedariktenDoluKabul' OR hedef_durumu = 'Dolu') AND " +
                "(hareket_turu <> 'TedarikciyeBosIade' OR kaynak_durumu = 'Bos'))",
            ]),

        // TBP-114 / INV-STK-005: deterministik kilit sirasi. Sabit
        // "kaynak once" sirasi kutuplu transferlerde (A->B ve B->A
        // eszamanli) circular wait — deadlock uretir; Postgres 40P01 ile
        // guvenli cozer ama koruma yarisa birakilmaz. Iki taraf bakiye
        // anahtarinin lexicographic sirasina gore islenir: her
        // transaction ayni sirada satir kilidi aldigi icin circular
        // wait imkansizdir. Hedef taraf da UPDATE-first'e cevrildi —
        // NOT FOUND'da INSERT..ON CONFLICT eszamanli insert'i yakalayip
        // update yoluna doner (race-safe).
        new TenantMigrationAdimi(
            StokKilitSirasiSurumu,
            [
                // Kaynak taraf: UPDATE-first; NOT FOUND'da eksi aday
                // satir ck_bakiye_miktar'a takilir (INSERT..ON CONFLICT'te
                // CHECK arbiter index'ten once degerlendirildigi icin
                // ON CONFLICT burada kullanilmaz).
                "CREATE OR REPLACE FUNCTION tup.stok_bakiye_dus(" +
                "p_isletme_id uuid, p_lokasyon_id uuid, p_tup_turu_id uuid, " +
                "p_durum varchar, p_miktar integer, p_zaman timestamptz) " +
                "RETURNS void LANGUAGE plpgsql AS $$ BEGIN " +
                "UPDATE tup.stok_bakiye " +
                "SET miktar = miktar - p_miktar, guncelleme_zamani = p_zaman " +
                "WHERE isletme_id = p_isletme_id AND lokasyon_id = p_lokasyon_id " +
                "AND tup_turu_id = p_tup_turu_id AND stok_durumu = p_durum; " +
                "IF NOT FOUND THEN " +
                "INSERT INTO tup.stok_bakiye " +
                "(isletme_id, lokasyon_id, tup_turu_id, stok_durumu, miktar, guncelleme_zamani) " +
                "VALUES (p_isletme_id, p_lokasyon_id, p_tup_turu_id, p_durum, " +
                "-p_miktar, p_zaman); " +
                "END IF; END $$",

                // Hedef taraf: UPDATE-first + NOT FOUND'da
                // INSERT..ON CONFLICT — satir yoksa eszamanli insert'i
                // yakalar ve update yoluna doner.
                "CREATE OR REPLACE FUNCTION tup.stok_bakiye_ekle(" +
                "p_isletme_id uuid, p_lokasyon_id uuid, p_tup_turu_id uuid, " +
                "p_durum varchar, p_miktar integer, p_zaman timestamptz) " +
                "RETURNS void LANGUAGE plpgsql AS $$ BEGIN " +
                "UPDATE tup.stok_bakiye " +
                "SET miktar = miktar + p_miktar, guncelleme_zamani = p_zaman " +
                "WHERE isletme_id = p_isletme_id AND lokasyon_id = p_lokasyon_id " +
                "AND tup_turu_id = p_tup_turu_id AND stok_durumu = p_durum; " +
                "IF NOT FOUND THEN " +
                "INSERT INTO tup.stok_bakiye " +
                "(isletme_id, lokasyon_id, tup_turu_id, stok_durumu, miktar, guncelleme_zamani) " +
                "VALUES (p_isletme_id, p_lokasyon_id, p_tup_turu_id, p_durum, " +
                "p_miktar, p_zaman) " +
                "ON CONFLICT (isletme_id, lokasyon_id, tup_turu_id, stok_durumu) " +
                "DO UPDATE SET miktar = tup.stok_bakiye.miktar + p_miktar, " +
                "guncelleme_zamani = p_zaman; " +
                "END IF; END $$",

                // Siralama: iki-tarafli hareketlerde kucuk
                // (lokasyon_id, durum) anahtari once islenir. Kaynak ve
                // hedef ayni anahtara denk gelemez (yon kurallari).
                "CREATE OR REPLACE FUNCTION tup.stok_bakiye_uygula() RETURNS trigger " +
                "LANGUAGE plpgsql AS $$ BEGIN " +
                "IF NEW.kaynak_lokasyon_id IS NOT NULL AND NEW.hedef_lokasyon_id IS NOT NULL AND " +
                "(NEW.hedef_lokasyon_id, NEW.hedef_durumu) < " +
                "(NEW.kaynak_lokasyon_id, NEW.kaynak_durumu) THEN " +
                "PERFORM tup.stok_bakiye_ekle(NEW.isletme_id, NEW.hedef_lokasyon_id, " +
                "NEW.tup_turu_id, NEW.hedef_durumu, NEW.miktar, NEW.olusturma_zamani); " +
                "PERFORM tup.stok_bakiye_dus(NEW.isletme_id, NEW.kaynak_lokasyon_id, " +
                "NEW.tup_turu_id, NEW.kaynak_durumu, NEW.miktar, NEW.olusturma_zamani); " +
                "ELSE " +
                "IF NEW.kaynak_lokasyon_id IS NOT NULL THEN " +
                "PERFORM tup.stok_bakiye_dus(NEW.isletme_id, NEW.kaynak_lokasyon_id, " +
                "NEW.tup_turu_id, NEW.kaynak_durumu, NEW.miktar, NEW.olusturma_zamani); " +
                "END IF; " +
                "IF NEW.hedef_lokasyon_id IS NOT NULL THEN " +
                "PERFORM tup.stok_bakiye_ekle(NEW.isletme_id, NEW.hedef_lokasyon_id, " +
                "NEW.tup_turu_id, NEW.hedef_durumu, NEW.miktar, NEW.olusturma_zamani); " +
                "END IF; " +
                "END IF; " +
                "RETURN NEW; END $$",
            ]),

        // TBP-115 / SOT-INV-003 / ADR-005: reconciliation ve rebuild
        // sahiplik contract'i. stok_uyum her calismanin gorunur kaydini
        // tutar (append-only); stok_bakiye_rebuild projection'i
        // ledger'dan deterministik yeniden uretir — ayni ledger ayni
        // projection'i verir (guncelleme_zamani ledger'daki son katki
        // hareketinden gelir, now() kullanilmaz). Rebuild'in dogrudan
        // yazimi trg_bakiye_dogrudan'in deger denetiminden gecer —
        // bypass edilebilir flag yoktur; yalniz ledger'la tutarli
        // satir yazilabilir, drift kaynagi kalmaz.
        new TenantMigrationAdimi(
            StokUyumSurumu,
            [
                // Reconciliation calisma kaydi: gorunur cikti, append-only.
                "CREATE TABLE IF NOT EXISTS tup.stok_uyum (" +
                "id uuid NOT NULL, " +
                "isletme_id uuid NOT NULL, " +
                "drift_var boolean NOT NULL, " +
                "kalem_sayisi integer NOT NULL, " +
                "onarildi boolean NOT NULL, " +
                "detay varchar(4000) NOT NULL, " +
                "calisma_zamani timestamptz NOT NULL, " +
                "CONSTRAINT pk_stok_uyum PRIMARY KEY (id), " +
                "CONSTRAINT ck_uyum_kalem CHECK (kalem_sayisi >= 0), " +
                "CONSTRAINT ck_uyum_drift_tutarli CHECK (drift_var = (kalem_sayisi > 0)), " +
                "CONSTRAINT ck_uyum_onarim CHECK (onarildi = false OR drift_var), " +
                "CONSTRAINT fk_uyum_isletme FOREIGN KEY (isletme_id) " +
                "REFERENCES tup.isletme (id))",
                "CREATE INDEX IF NOT EXISTS ix_uyum_isletme " +
                "ON tup.stok_uyum (isletme_id, calisma_zamani)",

                // Append-only: tutanak korunur.
                "DROP TRIGGER IF EXISTS trg_uyum_append_only ON tup.stok_uyum",
                "CREATE TRIGGER trg_uyum_append_only BEFORE UPDATE OR DELETE " +
                "ON tup.stok_uyum FOR EACH ROW EXECUTE FUNCTION tup.append_only_engelle()",
                "DROP TRIGGER IF EXISTS trg_uyum_truncate ON tup.stok_uyum",
                "CREATE TRIGGER trg_uyum_truncate BEFORE TRUNCATE " +
                "ON tup.stok_uyum FOR EACH STATEMENT EXECUTE FUNCTION tup.append_only_engelle()",

                // Dogrudan yazim kapisi flag degil deger denetimidir:
                // derinlik 0'da ancak ledger agregatiyla birebir ayni
                // (miktar, guncelleme_zamani) yazimi gecer — drift
                // uretebilecek her yazim reddedilir, rebuild'in
                // urettigi satirlar tanim geregi tutarlidir. UPDATE'te
                // anahtar kolonlar degisemez (anahtar tasiymasi eski
                // kovayi sessizce dusururdu). DELETE ancak ledger
                // neti 0 olan kovada serbesttir.
                "CREATE OR REPLACE FUNCTION tup.stok_bakiye_dogrudan_yazim_engelle() " +
                "RETURNS trigger LANGUAGE plpgsql AS $$ " +
                "DECLARE v_net integer; v_zaman timestamptz; BEGIN " +
                "IF TG_OP = 'DELETE' THEN " +
                "SELECT COALESCE(sum(d.delta), 0) INTO v_net FROM ( " +
                "SELECT -h.miktar AS delta FROM tup.stok_hareket h " +
                "WHERE h.isletme_id = OLD.isletme_id AND h.kaynak_lokasyon_id = OLD.lokasyon_id " +
                "AND h.tup_turu_id = OLD.tup_turu_id AND h.kaynak_durumu = OLD.stok_durumu " +
                "UNION ALL " +
                "SELECT h.miktar FROM tup.stok_hareket h " +
                "WHERE h.isletme_id = OLD.isletme_id AND h.hedef_lokasyon_id = OLD.lokasyon_id " +
                "AND h.tup_turu_id = OLD.tup_turu_id AND h.hedef_durumu = OLD.stok_durumu) d; " +
                "IF v_net = 0 THEN RETURN OLD; END IF; " +
                "ELSIF TG_OP IN ('INSERT', 'UPDATE') THEN " +
                "IF TG_OP = 'INSERT' OR ( " +
                "NEW.isletme_id IS NOT DISTINCT FROM OLD.isletme_id AND " +
                "NEW.lokasyon_id IS NOT DISTINCT FROM OLD.lokasyon_id AND " +
                "NEW.tup_turu_id IS NOT DISTINCT FROM OLD.tup_turu_id AND " +
                "NEW.stok_durumu IS NOT DISTINCT FROM OLD.stok_durumu) THEN " +
                "SELECT COALESCE(sum(d.delta), 0), max(d.zaman) INTO v_net, v_zaman FROM ( " +
                "SELECT -h.miktar AS delta, h.olusturma_zamani AS zaman FROM tup.stok_hareket h " +
                "WHERE h.isletme_id = NEW.isletme_id AND h.kaynak_lokasyon_id = NEW.lokasyon_id " +
                "AND h.tup_turu_id = NEW.tup_turu_id AND h.kaynak_durumu = NEW.stok_durumu " +
                "UNION ALL " +
                "SELECT h.miktar, h.olusturma_zamani FROM tup.stok_hareket h " +
                "WHERE h.isletme_id = NEW.isletme_id AND h.hedef_lokasyon_id = NEW.lokasyon_id " +
                "AND h.tup_turu_id = NEW.tup_turu_id AND h.hedef_durumu = NEW.stok_durumu) d; " +
                "IF v_net IS NOT DISTINCT FROM NEW.miktar AND " +
                "v_zaman IS NOT DISTINCT FROM NEW.guncelleme_zamani THEN " +
                "RETURN NEW; END IF; " +
                "END IF; " +
                "END IF; " +
                "RAISE EXCEPTION 'stok_bakiye yalniz hareket defteri uzerinden yazilir'; " +
                "END $$",
                "DROP TRIGGER IF EXISTS trg_bakiye_dogrudan ON tup.stok_bakiye",
                "CREATE TRIGGER trg_bakiye_dogrudan BEFORE INSERT OR UPDATE OR DELETE " +
                "ON tup.stok_bakiye FOR EACH ROW WHEN (pg_trigger_depth() = 0) " +
                "EXECUTE FUNCTION tup.stok_bakiye_dogrudan_yazim_engelle()",

                // Projection'i ledger'dan rebuild eder: ledger'da izi
                // olmayan bakiye satirlari silinir, net degerler set
                // edilir. Deterministik: ayni ledger ayni sonucu verir.
                // SHARE ROW EXCLUSIVE kilit ledger'i dondurur — hareket
                // INSERT'i (ROW EXCLUSIVE) calisma boyunca bekler;
                // READ COMMITTED'da DELETE ile INSERT farkli snapshot
                // goremez, eszamanli uyum calismalari serilesir.
                "CREATE OR REPLACE FUNCTION tup.stok_bakiye_rebuild(p_isletme_id uuid) " +
                "RETURNS void LANGUAGE plpgsql AS $$ " +
                "BEGIN " +
                "LOCK TABLE tup.stok_hareket IN SHARE ROW EXCLUSIVE MODE; " +
                "DELETE FROM tup.stok_bakiye b " +
                "WHERE b.isletme_id = p_isletme_id AND NOT EXISTS ( " +
                "SELECT 1 FROM ( " +
                "SELECT h.lokasyon_id, h.tup_turu_id, h.stok_durumu " +
                "FROM ( " +
                "SELECT kaynak_lokasyon_id AS lokasyon_id, tup_turu_id, " +
                "kaynak_durumu AS stok_durumu " +
                "FROM tup.stok_hareket " +
                "WHERE isletme_id = p_isletme_id AND kaynak_lokasyon_id IS NOT NULL " +
                "UNION ALL " +
                "SELECT hedef_lokasyon_id, tup_turu_id, hedef_durumu " +
                "FROM tup.stok_hareket " +
                "WHERE isletme_id = p_isletme_id AND hedef_lokasyon_id IS NOT NULL " +
                ") h GROUP BY h.lokasyon_id, h.tup_turu_id, h.stok_durumu " +
                ") n WHERE n.lokasyon_id = b.lokasyon_id " +
                "AND n.tup_turu_id = b.tup_turu_id AND n.stok_durumu = b.stok_durumu); " +
                "INSERT INTO tup.stok_bakiye " +
                "(isletme_id, lokasyon_id, tup_turu_id, stok_durumu, miktar, guncelleme_zamani) " +
                "SELECT p_isletme_id, n.lokasyon_id, n.tup_turu_id, n.stok_durumu, " +
                "n.miktar, n.son_zaman FROM ( " +
                "SELECT h.lokasyon_id, h.tup_turu_id, h.stok_durumu, " +
                "sum(h.delta) AS miktar, max(h.zaman) AS son_zaman FROM ( " +
                "SELECT kaynak_lokasyon_id AS lokasyon_id, tup_turu_id, " +
                "kaynak_durumu AS stok_durumu, -miktar AS delta, olusturma_zamani AS zaman " +
                "FROM tup.stok_hareket " +
                "WHERE isletme_id = p_isletme_id AND kaynak_lokasyon_id IS NOT NULL " +
                "UNION ALL " +
                "SELECT hedef_lokasyon_id, tup_turu_id, hedef_durumu, miktar, olusturma_zamani " +
                "FROM tup.stok_hareket " +
                "WHERE isletme_id = p_isletme_id AND hedef_lokasyon_id IS NOT NULL " +
                ") h GROUP BY h.lokasyon_id, h.tup_turu_id, h.stok_durumu " +
                ") n " +
                "ON CONFLICT (isletme_id, lokasyon_id, tup_turu_id, stok_durumu) " +
                "DO UPDATE SET miktar = EXCLUDED.miktar, " +
                "guncelleme_zamani = EXCLUDED.guncelleme_zamani; " +
                "END $$",
            ]),

        // TBP-96 duzeltme / Tenant-ana-verisi plani Paket A: bu adimdan
        // once eklenmis aktif musterilere sahip Inventory tablosunda tek
        // aktif lokasyon acilir. Pasif musterilere ve zaten lokasyonu
        // olanlara dokunulmaz; ikinci kosu kayit sayisini degistirmez
        // (NOT EXISTS + ux_lokasyon_musteri_aktif). Sema degismez;
        // fk_lokasyon_musteri bilesik FK'si musteri'nin aktif olmasini
        // sart kosmaz, o yuzden filtre WHERE'de durur. uuidv7()
        // ck_lokasyon_id_v7 kisitini karsilar.
        new TenantMigrationAdimi(
            MusteriLokasyonBackfillSurumu,
            [
                "INSERT INTO tup.stok_lokasyon (" +
                "id, isletme_id, turu, musteri_id, olusturma_zamani, guncelleme_zamani) " +
                "SELECT uuidv7(), m.isletme_id, 'Musteri', m.id, now(), now() " +
                "FROM tup.musteri m " +
                "WHERE m.pasiflestirme_zamani IS NULL AND NOT EXISTS (" +
                "SELECT 1 FROM tup.stok_lokasyon l " +
                "WHERE l.musteri_id = m.id AND l.pasiflestirme_zamani IS NULL)",
            ]),
    ];
}
