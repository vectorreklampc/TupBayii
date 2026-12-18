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
    }
}
