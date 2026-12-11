using Microsoft.EntityFrameworkCore;
using TupBayiProje.Moduller.Cylinders.Domain;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Cylinders.Altyapi;

// SOT-CYL-001 tenant DB baglami (TBP-107). DogrulanmisTenantBaglami
// zorunludur — istemci beyani baglanti secimine girmez (ADR-015,
// INV-TEN-003). Tum tablolar tup semasindadir. isletme referansi Tenant
// Operations'in tablosuna fiziksel FK tasir; Cylinders yalniz okur.
public sealed class CylindersTenantVeritabaniBaglami : DbContext
{
    public const string Sema = "tup";

    public CylindersTenantVeritabaniBaglami(
        DbContextOptions<CylindersTenantVeritabaniBaglami> secenekler,
        DogrulanmisTenantBaglami tenantBaglami)
        : base(secenekler)
    {
        TenantBaglami = tenantBaglami ?? throw new ArgumentNullException(nameof(tenantBaglami));
    }

    public DogrulanmisTenantBaglami TenantBaglami { get; }

    public DbSet<TupTuru> TupTurleri => Set<TupTuru>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Sema);

        modelBuilder.Entity<TupTuru>(varlik =>
        {
            varlik.ToTable("tup_turu", tablo =>
            {
                tablo.HasCheckConstraint("ck_tup_turu_id_v7", "uuid_extract_version(id) = 7");
                tablo.HasCheckConstraint(
                    "ck_tup_turu_ad",
                    $"char_length(btrim(ad, E' \t\n\r\f\v')) BETWEEN 1 AND {TupTuru.AdAzamiUzunlugu}");
                tablo.HasCheckConstraint(
                    "ck_tup_turu_marka",
                    $"char_length(btrim(marka, E' \t\n\r\f\v')) BETWEEN 1 AND {TupTuru.MarkaAzamiUzunlugu}");
                tablo.HasCheckConstraint("ck_tup_turu_kapasite", "kapasite_kg > 0");
                tablo.HasCheckConstraint(
                    "ck_tup_turu_pasif",
                    "pasiflestirme_zamani IS NULL OR pasiflestirme_zamani >= olusturma_zamani");
            });
            varlik.HasKey(tupTuru => tupTuru.Id).HasName("pk_tup_turu");
            varlik.Property(tupTuru => tupTuru.Id).HasColumnName("id").ValueGeneratedNever();
            varlik.Property(tupTuru => tupTuru.IsletmeId).HasColumnName("isletme_id");
            varlik.Property(tupTuru => tupTuru.Ad).HasColumnName("ad").HasMaxLength(TupTuru.AdAzamiUzunlugu);
            varlik.Property(tupTuru => tupTuru.Marka)
                .HasColumnName("marka")
                .HasMaxLength(TupTuru.MarkaAzamiUzunlugu);
            varlik.Property(tupTuru => tupTuru.KapasiteKg)
                .HasColumnName("kapasite_kg")
                .HasColumnType("numeric(6,2)");
            varlik.Property(tupTuru => tupTuru.OlusturmaZamani).HasColumnName("olusturma_zamani");
            varlik.Property(tupTuru => tupTuru.GuncellemeZamani).HasColumnName("guncelleme_zamani");
            varlik.Property(tupTuru => tupTuru.PasiflestirmeZamani).HasColumnName("pasiflestirme_zamani");
            varlik.HasIndex(tupTuru => tupTuru.IsletmeId).HasDatabaseName("ix_tup_turu_isletme_id");
            // ux_tup_turu_isletme_ad kismi indekstir; EF tarafinda filtresiz
            // eslenemez, yalniz DDL'de kurulur.
            // fk_tup_turu_isletme yalniz DDL'de: modul sinirini asmamak icin
            // EF tarafinda Tenant Operations entity'sine iliski kurulmaz.
        });
    }
}
