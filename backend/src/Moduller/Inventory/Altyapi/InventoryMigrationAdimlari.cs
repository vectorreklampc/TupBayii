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
    ];
}
