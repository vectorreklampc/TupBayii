using Microsoft.EntityFrameworkCore;
using TupBayiProje.Moduller.Inventory.Domain;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Inventory.Altyapi;

// SOT-INV-001 tenant DB baglami (TBP-108). DogrulanmisTenantBaglami
// zorunludur — istemci beyani baglanti secimine girmez (ADR-015,
// INV-TEN-003). Tum tablolar tup semasindadir. depo/musteri referanslari
// sahip modul tablolarina fiziksel FK tasir; Inventory yalniz okur.
public sealed class InventoryTenantVeritabaniBaglami : DbContext
{
    public const string Sema = "tup";

    public InventoryTenantVeritabaniBaglami(
        DbContextOptions<InventoryTenantVeritabaniBaglami> secenekler,
        DogrulanmisTenantBaglami tenantBaglami)
        : base(secenekler)
    {
        TenantBaglami = tenantBaglami ?? throw new ArgumentNullException(nameof(tenantBaglami));
    }

    public DogrulanmisTenantBaglami TenantBaglami { get; }

    public DbSet<StokLokasyon> StokLokasyonlar => Set<StokLokasyon>();

    public DbSet<StokHareket> StokHareketler => Set<StokHareket>();

    public DbSet<StokBakiye> StokBakiyeler => Set<StokBakiye>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Sema);

        modelBuilder.Entity<StokLokasyon>(varlik =>
        {
            varlik.ToTable("stok_lokasyon", tablo =>
            {
                tablo.HasCheckConstraint("ck_lokasyon_id_v7", "uuid_extract_version(id) = 7");
                tablo.HasCheckConstraint(
                    "ck_lokasyon_turu",
                    "turu IN ('Depo', 'Arac', 'Musteri')");
                tablo.HasCheckConstraint(
                    "ck_lokasyon_tek_hedef",
                    "(turu = 'Depo' AND depo_id IS NOT NULL AND arac_id IS NULL AND musteri_id IS NULL) OR " +
                    "(turu = 'Arac' AND arac_id IS NOT NULL AND depo_id IS NULL AND musteri_id IS NULL) OR " +
                    "(turu = 'Musteri' AND musteri_id IS NOT NULL AND depo_id IS NULL AND arac_id IS NULL)");
                tablo.HasCheckConstraint(
                    "ck_lokasyon_pasif",
                    "pasiflestirme_zamani IS NULL OR pasiflestirme_zamani >= olusturma_zamani");
            });
            varlik.HasKey(lokasyon => lokasyon.Id).HasName("pk_stok_lokasyon");
            varlik.Property(lokasyon => lokasyon.Id).HasColumnName("id").ValueGeneratedNever();
            varlik.Property(lokasyon => lokasyon.IsletmeId).HasColumnName("isletme_id");
            varlik.Property(lokasyon => lokasyon.Turu)
                .HasColumnName("turu")
                .HasMaxLength(10)
                .HasConversion<string>();
            varlik.Property(lokasyon => lokasyon.DepoId).HasColumnName("depo_id");
            varlik.Property(lokasyon => lokasyon.AracId).HasColumnName("arac_id");
            varlik.Property(lokasyon => lokasyon.MusteriId).HasColumnName("musteri_id");
            varlik.Property(lokasyon => lokasyon.OlusturmaZamani).HasColumnName("olusturma_zamani");
            varlik.Property(lokasyon => lokasyon.GuncellemeZamani).HasColumnName("guncelleme_zamani");
            varlik.Property(lokasyon => lokasyon.PasiflestirmeZamani).HasColumnName("pasiflestirme_zamani");
            varlik.HasIndex(lokasyon => lokasyon.IsletmeId).HasDatabaseName("ix_stok_lokasyon_isletme_id");
            // ux_lokasyon_*_aktif kismi indekslerdir; EF tarafinda filtresiz
            // eslenemez, yalniz DDL'de kurulur. fk_lokasyon_depo ve
            // fk_lokasyon_musteri yalniz DDL'de: modul sinirini asmamak icin
            // EF tarafinda sahip modul entity'lerine iliski kurulmaz.
        });

        modelBuilder.Entity<StokHareket>(varlik =>
        {
            varlik.ToTable("stok_hareket", tablo =>
            {
                tablo.HasCheckConstraint("ck_hareket_id_v7", "uuid_extract_version(id) = 7");
                tablo.HasCheckConstraint(
                    "ck_hareket_turu",
                    $"char_length(btrim(hareket_turu, E' \t\n\r\f\v')) BETWEEN 1 AND {StokHareket.HareketTuruAzamiUzunlugu}");
                tablo.HasCheckConstraint("ck_hareket_miktar", "miktar > 0");
                tablo.HasCheckConstraint(
                    "ck_hareket_yon",
                    "kaynak_lokasyon_id IS NOT NULL OR hedef_lokasyon_id IS NOT NULL");
                tablo.HasCheckConstraint(
                    "ck_hareket_kaynak_durum",
                    "(kaynak_lokasyon_id IS NULL) = (kaynak_durumu IS NULL) AND " +
                    "(kaynak_durumu IS NULL OR kaynak_durumu IN ('Dolu', 'Bos'))");
                tablo.HasCheckConstraint(
                    "ck_hareket_hedef_durum",
                    "(hedef_lokasyon_id IS NULL) = (hedef_durumu IS NULL) AND " +
                    "(hedef_durumu IS NULL OR hedef_durumu IN ('Dolu', 'Bos'))");
                tablo.HasCheckConstraint(
                    "ck_hareket_iki_uclu",
                    "hareket_turu NOT IN ('DepodanAraca', 'AractanDepoya', " +
                    "'AractanMusteriyeTeslim', 'MusteridenBosAlim') OR " +
                    "(kaynak_lokasyon_id IS NOT NULL AND hedef_lokasyon_id IS NOT NULL)");
                tablo.HasCheckConstraint(
                    "ck_hareket_transfer_durum",
                    "hareket_turu NOT IN ('DepodanAraca', 'AractanDepoya') OR " +
                    "kaynak_durumu = hedef_durumu");
            });
            varlik.HasKey(hareket => hareket.Id).HasName("pk_stok_hareket");
            varlik.Property(hareket => hareket.Id).HasColumnName("id").ValueGeneratedNever();
            varlik.Property(hareket => hareket.IsletmeId).HasColumnName("isletme_id");
            varlik.Property(hareket => hareket.TupTuruId).HasColumnName("tup_turu_id");
            varlik.Property(hareket => hareket.HareketTuru)
                .HasColumnName("hareket_turu")
                .HasMaxLength(StokHareket.HareketTuruAzamiUzunlugu);
            varlik.Property(hareket => hareket.KaynakLokasyonId).HasColumnName("kaynak_lokasyon_id");
            varlik.Property(hareket => hareket.KaynakDurumu)
                .HasColumnName("kaynak_durumu")
                .HasMaxLength(10)
                .HasConversion<string>();
            varlik.Property(hareket => hareket.HedefLokasyonId).HasColumnName("hedef_lokasyon_id");
            varlik.Property(hareket => hareket.HedefDurumu)
                .HasColumnName("hedef_durumu")
                .HasMaxLength(10)
                .HasConversion<string>();
            varlik.Property(hareket => hareket.Miktar).HasColumnName("miktar");
            varlik.Property(hareket => hareket.HareketAnahtari)
                .HasColumnName("hareket_anahtari")
                .HasMaxLength(StokHareket.HareketAnahtariAzamiUzunlugu);
            varlik.Property(hareket => hareket.TersKayitId).HasColumnName("ters_kayit_id");
            varlik.Property(hareket => hareket.OlusturmaZamani).HasColumnName("olusturma_zamani");
            varlik.HasIndex(hareket => hareket.IsletmeId).HasDatabaseName("ix_hareket_isletme_id");
            // ux_hareket_anahtar, ux_hareket_ters_tek, append-only trigger
            // ve bilesik FK'ler yalniz DDL'de kurulur.
        });

        modelBuilder.Entity<StokBakiye>(varlik =>
        {
            varlik.ToTable("stok_bakiye", tablo =>
            {
                tablo.HasCheckConstraint("ck_bakiye_durum", "stok_durumu IN ('Dolu', 'Bos')");
                tablo.HasCheckConstraint("ck_bakiye_miktar", "miktar >= 0");
            });
            varlik.HasKey(bakiye => new
            {
                bakiye.IsletmeId,
                bakiye.LokasyonId,
                bakiye.TupTuruId,
                bakiye.StokDurumu,
            }).HasName("pk_stok_bakiye");
            varlik.Property(bakiye => bakiye.IsletmeId).HasColumnName("isletme_id");
            varlik.Property(bakiye => bakiye.LokasyonId).HasColumnName("lokasyon_id");
            varlik.Property(bakiye => bakiye.TupTuruId).HasColumnName("tup_turu_id");
            varlik.Property(bakiye => bakiye.StokDurumu)
                .HasColumnName("stok_durumu")
                .HasMaxLength(10)
                .HasConversion<string>();
            varlik.Property(bakiye => bakiye.Miktar).HasColumnName("miktar");
            varlik.Property(bakiye => bakiye.GuncellemeZamani).HasColumnName("guncelleme_zamani");
            // Projection salt-okunurdur; trigger'li yazi kanali EF
            // iliskisiyle modellenmez.
        });
    }
}
