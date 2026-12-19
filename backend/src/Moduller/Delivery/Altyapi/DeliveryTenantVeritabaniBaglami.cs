using Microsoft.EntityFrameworkCore;
using TupBayiProje.Moduller.Delivery.Domain;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Delivery.Altyapi;

// SOT-DEL-001 tenant DB baglami (TBP-133). DogrulanmisTenantBaglami
// zorunludur — istemci beyani baglanti secimine girmez (ADR-015,
// INV-TEN-003). Tum tablolar tup semasindadir.
public sealed class DeliveryTenantVeritabaniBaglami : DbContext
{
    public const string Sema = "tup";

    public DeliveryTenantVeritabaniBaglami(
        DbContextOptions<DeliveryTenantVeritabaniBaglami> secenekler,
        DogrulanmisTenantBaglami tenantBaglami)
        : base(secenekler)
    {
        TenantBaglami = tenantBaglami ?? throw new ArgumentNullException(nameof(tenantBaglami));
    }

    public DogrulanmisTenantBaglami TenantBaglami { get; }

    public DbSet<Teslimat> Teslimatlar => Set<Teslimat>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Sema);

        modelBuilder.Entity<Teslimat>(varlik =>
        {
            varlik.ToTable("teslimat", tablo =>
            {
                tablo.HasCheckConstraint(
                    "ck_teslimat_durum",
                    "durum IN ('Planlandi', 'Yuklendi', 'Yolda', 'TeslimEdildi', 'Basarisiz')");
                tablo.HasCheckConstraint(
                    "ck_teslimat_zamanlar",
                    "guncelleme_zamani >= olusturma_zamani AND " +
                    "(kapanis_zamani IS NULL OR kapanis_zamani >= olusturma_zamani) AND " +
                    "((durum IN ('Planlandi', 'Yuklendi', 'Yolda') AND kapanis_zamani IS NULL) OR " +
                    "(durum IN ('TeslimEdildi', 'Basarisiz') AND kapanis_zamani IS NOT NULL))");
            });
            varlik.HasKey(teslimat => teslimat.Id).HasName("pk_teslimat");
            varlik.Property(teslimat => teslimat.Id).HasColumnName("id").ValueGeneratedNever();
            varlik.Property(teslimat => teslimat.IsletmeId).HasColumnName("isletme_id");
            varlik.Property(teslimat => teslimat.SiparisId).HasColumnName("siparis_id");
            varlik.Property(teslimat => teslimat.GorevId).HasColumnName("gorev_id");
            varlik.Property(teslimat => teslimat.Durum)
                .HasColumnName("durum")
                .HasMaxLength(12)
                .HasConversion<string>();
            varlik.Property(teslimat => teslimat.OlusturmaZamani).HasColumnName("olusturma_zamani");
            varlik.Property(teslimat => teslimat.GuncellemeZamani).HasColumnName("guncelleme_zamani");
            varlik.Property(teslimat => teslimat.KapanisZamani).HasColumnName("kapanis_zamani");
            varlik.HasIndex(teslimat => teslimat.IsletmeId).HasDatabaseName("ix_teslimat_isletme_id");
            // ux_teslimat_isletme_id, ux_teslimat_siparis ve kilit/gecis
            // trigger'lari yalniz DDL'de kurulur.
        });
    }
}
