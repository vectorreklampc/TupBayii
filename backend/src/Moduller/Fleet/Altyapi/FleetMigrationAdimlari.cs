using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Fleet.Altyapi;

// TBP-132 / SOT-FLT-001: Fleet modulunun tenant DB DDL adimlari.
// arac fiziksel kayit + kapasite profili; gorev/atama durumu Fleet
// tablosunda tutulmaz (Orders sahipligi — teslimat_gorev).
public static class FleetMigrationAdimlari
{
    public const string AracSemaSurumu = "20261223100000_AracSema";

    public static IReadOnlyList<TenantMigrationAdimi> Adimlar { get; } =
    [
        new TenantMigrationAdimi(
            AracSemaSurumu,
            [
                "CREATE TABLE IF NOT EXISTS tup.arac (" +
                "id uuid CONSTRAINT pk_arac PRIMARY KEY, " +
                "isletme_id uuid NOT NULL, " +
                "plaka varchar(16) NOT NULL, " +
                "kapasite_kg numeric(9,2) NOT NULL, " +
                "olusturma_zamani timestamptz NOT NULL, " +
                "guncelleme_zamani timestamptz NOT NULL, " +
                "pasiflestirme_zamani timestamptz, " +
                "CONSTRAINT ck_arac_id_v7 CHECK (uuid_extract_version(id) = 7), " +
                "CONSTRAINT ck_arac_plaka " +
                "CHECK (char_length(btrim(plaka, E' \t\n\r\f\v')) BETWEEN 1 AND 16), " +
                "CONSTRAINT ck_arac_kapasite CHECK (kapasite_kg > 0), " +
                "CONSTRAINT ck_arac_zamanlar CHECK (guncelleme_zamani >= olusturma_zamani), " +
                "CONSTRAINT ck_arac_pasif " +
                "CHECK (pasiflestirme_zamani IS NULL OR pasiflestirme_zamani >= olusturma_zamani), " +
                "CONSTRAINT fk_arac_isletme FOREIGN KEY (isletme_id) " +
                "REFERENCES tup.isletme(id), " +
                // Bilesik FK hedefi: teslimat_gorev/stok_lokasyon arac
                // referanslari ancak ayni isletmenin aracina baglanabilir.
                "CONSTRAINT ux_arac_isletme_id UNIQUE (isletme_id, id))",

                // Ayni isletmede ayni plaka tek aktif arac; pasif sonrasi
                // yeniden acilabilir.
                "CREATE UNIQUE INDEX IF NOT EXISTS ux_arac_isletme_plaka_aktif " +
                "ON tup.arac (isletme_id, plaka) WHERE pasiflestirme_zamani IS NULL",
            ]),
    ];
}
