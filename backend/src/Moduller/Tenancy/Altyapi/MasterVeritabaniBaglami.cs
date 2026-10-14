using Microsoft.EntityFrameworkCore;
using TupBayiProje.Moduller.Tenancy.Domain;

namespace TupBayiProje.Moduller.Tenancy.Altyapi;

// Master DB baglami. Kapsam docs/mimari/Master-DB-Sema-Sozlesmesi.md whitelist'iyle sinirlidir;
// TBP-59 yalniz Tenant ve TenantVeritabani'ni esler; TBP-60 TenantVeritabani'na baglanti metadata'si ekler. Tum tablolar ve migration gecmisi master semasindadir.
public sealed class MasterVeritabaniBaglami : DbContext
{
    public const string Sema = "master";

    public MasterVeritabaniBaglami(DbContextOptions<MasterVeritabaniBaglami> secenekler)
        : base(secenekler)
    {
    }

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) =>
        optionsBuilder.UseNpgsql(npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", Sema));

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Sema);

        modelBuilder.Entity<Tenant>(varlik =>
        {
            varlik.ToTable("tenant");
            varlik.HasKey(tenant => tenant.Id).HasName("pk_tenant");
            varlik.Property(tenant => tenant.Id).HasColumnName("id").ValueGeneratedNever();
        });

        modelBuilder.Entity<TenantVeritabani>(varlik =>
        {
            // TBP-60: metadata degismezleri DB'de zorlanir. Bos metadata NULL'dir ve kisitlari gecer; butunluk kisiti
            // kismi doluluk birakmaz. Kimlik adlari ASCII kucuk harf PostgreSQL identifier'idir; secret referansi
            // yalniz satirin kendi tenant'ina isaret eder.
            varlik.ToTable("tenant_veritabani", tablo =>
            {
                tablo.HasCheckConstraint(
                    "ck_tenant_veritabani_metadata_butunlugu",
                    "num_nulls(sunucu, port, veritabani_adi, kullanici_adi, secret_referansi) IN (0, 5)");
                tablo.HasCheckConstraint(
                    "ck_tenant_veritabani_sunucu",
                    "sunucu !~ '^[[:space:]]*$' AND sunucu !~ '[[:cntrl:]]'");
                tablo.HasCheckConstraint("ck_tenant_veritabani_port", "port >= 1 AND port <= 65535");
                tablo.HasCheckConstraint("ck_tenant_veritabani_veritabani_adi", "veritabani_adi ~ '^[a-z_][a-z0-9_]*$'");
                tablo.HasCheckConstraint("ck_tenant_veritabani_kullanici_adi", "kullanici_adi ~ '^[a-z_][a-z0-9_]*$'");
                tablo.HasCheckConstraint(
                    "ck_tenant_veritabani_secret_referansi",
                    "secret_referansi = 'tenants/' || tenant_id::text || '/db'");
            });
            varlik.HasKey(veritabani => veritabani.Id).HasName("pk_tenant_veritabani");
            varlik.Property(veritabani => veritabani.Id).HasColumnName("id").ValueGeneratedNever();
            varlik.Property(veritabani => veritabani.TenantId).HasColumnName("tenant_id");
            varlik.Property(veritabani => veritabani.Sunucu).HasColumnName("sunucu").HasMaxLength(253);
            varlik.Property(veritabani => veritabani.Port).HasColumnName("port");
            varlik.Property(veritabani => veritabani.VeritabaniAdi).HasColumnName("veritabani_adi").HasMaxLength(63);
            varlik.Property(veritabani => veritabani.KullaniciAdi).HasColumnName("kullanici_adi").HasMaxLength(63);
            varlik.Property(veritabani => veritabani.SecretReferansi).HasColumnName("secret_referansi").HasMaxLength(128);
            varlik.HasIndex(veritabani => veritabani.TenantId)
                .IsUnique()
                .HasDatabaseName("ix_tenant_veritabani_tenant_id");
            // Iki tenant ayni fiziksel hedefi paylasamaz; bos metadata NULL oldugundan cakismaz.
            varlik.HasIndex(veritabani => new { veritabani.Sunucu, veritabani.Port, veritabani.VeritabaniAdi })
                .IsUnique()
                .HasDatabaseName("ix_tenant_veritabani_sunucu_port_veritabani_adi");
            varlik.HasOne<Tenant>()
                .WithOne()
                .HasForeignKey<TenantVeritabani>(veritabani => veritabani.TenantId)
                .HasConstraintName("fk_tenant_veritabani_tenant")
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}
