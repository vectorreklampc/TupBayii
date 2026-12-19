using Microsoft.EntityFrameworkCore;
using TupBayiProje.Moduller.Fleet.Domain;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Fleet.Altyapi;

// SOT-FLT-001 tenant DB baglami (TBP-132). DogrulanmisTenantBaglami
// zorunludur — istemci beyani baglanti secimine girmez (ADR-015,
// INV-TEN-003). Tum tablolar tup semasindadir.
public sealed class FleetTenantVeritabaniBaglami : DbContext
{
    public const string Sema = "tup";

    public FleetTenantVeritabaniBaglami(
        DbContextOptions<FleetTenantVeritabaniBaglami> secenekler,
        DogrulanmisTenantBaglami tenantBaglami)
        : base(secenekler)
    {
        TenantBaglami = tenantBaglami ?? throw new ArgumentNullException(nameof(tenantBaglami));
    }

    public DogrulanmisTenantBaglami TenantBaglami { get; }

    public DbSet<Arac> Araclar => Set<Arac>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Sema);

        modelBuilder.Entity<Arac>(varlik =>
        {
            varlik.ToTable("arac", tablo =>
            {
                tablo.HasCheckConstraint("ck_arac_id_v7", "uuid_extract_version(id) = 7");
                tablo.HasCheckConstraint(
                    "ck_arac_plaka",
                    $"char_length(btrim(plaka, E' \t\n\r\f\v')) " +
                    $"BETWEEN 1 AND {Arac.PlakaAzamiUzunlugu}");
                tablo.HasCheckConstraint("ck_arac_kapasite", "kapasite_kg > 0");
                tablo.HasCheckConstraint(
                    "ck_arac_zamanlar",
                    "guncelleme_zamani >= olusturma_zamani");
                tablo.HasCheckConstraint(
                    "ck_arac_pasif",
                    "pasiflestirme_zamani IS NULL OR " +
                    "pasiflestirme_zamani >= olusturma_zamani");
            });
            varlik.HasKey(arac => arac.Id).HasName("pk_arac");
            varlik.Property(arac => arac.Id).HasColumnName("id").ValueGeneratedNever();
            varlik.Property(arac => arac.IsletmeId).HasColumnName("isletme_id");
            varlik.Property(arac => arac.Plaka)
                .HasColumnName("plaka")
                .HasMaxLength(Arac.PlakaAzamiUzunlugu)
                .IsRequired();
            varlik.Property(arac => arac.KapasiteKg)
                .HasColumnName("kapasite_kg")
                .HasColumnType("numeric(9,2)");
            varlik.Property(arac => arac.OlusturmaZamani).HasColumnName("olusturma_zamani");
            varlik.Property(arac => arac.GuncellemeZamani).HasColumnName("guncelleme_zamani");
            varlik.Property(arac => arac.PasiflestirmeZamani).HasColumnName("pasiflestirme_zamani");
        });
    }
}
