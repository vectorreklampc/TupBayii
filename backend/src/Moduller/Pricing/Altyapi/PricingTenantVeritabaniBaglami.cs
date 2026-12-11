using Microsoft.EntityFrameworkCore;
using TupBayiProje.Moduller.Pricing.Domain;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Pricing.Altyapi;

// SOT-PRI-001 tenant DB baglami (TBP-99). DogrulanmisTenantBaglami zorunludur —
// istemci beyani baglanti secimine girmez (ADR-015, INV-TEN-003). Tum tablolar
// tup semasindadir. urun ve musteri referanslari Tenant Operations ve
// Customers'in tablolarina fiziksel FK tasir; Pricing onlari yalniz okur.
public sealed class PricingTenantVeritabaniBaglami : DbContext
{
    public const string Sema = "tup";

    public PricingTenantVeritabaniBaglami(
        DbContextOptions<PricingTenantVeritabaniBaglami> secenekler,
        DogrulanmisTenantBaglami tenantBaglami)
        : base(secenekler)
    {
        TenantBaglami = tenantBaglami ?? throw new ArgumentNullException(nameof(tenantBaglami));
    }

    public DogrulanmisTenantBaglami TenantBaglami { get; }

    public DbSet<UrunFiyatKaydi> UrunFiyatKayitlari => Set<UrunFiyatKaydi>();

    public DbSet<MusteriOzelFiyatKaydi> MusteriOzelFiyatKayitlari => Set<MusteriOzelFiyatKaydi>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Sema);

        modelBuilder.Entity<UrunFiyatKaydi>(varlik =>
        {
            varlik.ToTable("urun_fiyat_kaydi", tablo =>
            {
                tablo.HasCheckConstraint("ck_fiyat_id_v7", "uuid_extract_version(id) = 7");
                tablo.HasCheckConstraint("ck_fiyat_tutar", "tutar > 0");
            });
            varlik.HasKey(kayit => kayit.Id).HasName("pk_urun_fiyat_kaydi");

            varlik.Property(kayit => kayit.Id).HasColumnName("id");
            varlik.Property(kayit => kayit.IsletmeId).HasColumnName("isletme_id");
            varlik.Property(kayit => kayit.UrunId).HasColumnName("urun_id");
            varlik.Property(kayit => kayit.Tutar).HasColumnName("tutar").HasColumnType("numeric(19,4)");
            varlik.Property(kayit => kayit.KayitZamani).HasColumnName("kayit_zamani");

            varlik.HasIndex(kayit => new { kayit.IsletmeId, kayit.UrunId, kayit.KayitZamani })
                .IsDescending(false, false, true)
                .HasDatabaseName("ix_fiyat_urun_zaman");
            // fk_fiyat_urun yalniz DDL'de: modul sinirini asmamak icin EF
            // tarafinda Tenant Operations entity'sine iliski kurulmaz.
        });

        modelBuilder.Entity<MusteriOzelFiyatKaydi>(varlik =>
        {
            varlik.ToTable("musteri_ozel_fiyat_kaydi", tablo =>
            {
                tablo.HasCheckConstraint("ck_ozel_fiyat_id_v7", "uuid_extract_version(id) = 7");
                tablo.HasCheckConstraint("ck_ozel_fiyat_tutar", "tutar > 0");
            });
            varlik.HasKey(kayit => kayit.Id).HasName("pk_musteri_ozel_fiyat_kaydi");

            varlik.Property(kayit => kayit.Id).HasColumnName("id");
            varlik.Property(kayit => kayit.IsletmeId).HasColumnName("isletme_id");
            varlik.Property(kayit => kayit.MusteriId).HasColumnName("musteri_id");
            varlik.Property(kayit => kayit.UrunId).HasColumnName("urun_id");
            varlik.Property(kayit => kayit.Tutar).HasColumnName("tutar").HasColumnType("numeric(19,4)");
            varlik.Property(kayit => kayit.KayitZamani).HasColumnName("kayit_zamani");

            varlik.HasIndex(kayit => new { kayit.IsletmeId, kayit.MusteriId, kayit.UrunId, kayit.KayitZamani })
                .IsDescending(false, false, false, true)
                .HasDatabaseName("ix_ozel_fiyat_zaman");
            // fk_ozel_musteri ve fk_ozel_urun yalniz DDL'de: modul sinirini
            // asmamak icin EF tarafinda baska modul entity'sine iliski
            // kurulmaz.
        });
    }
}
