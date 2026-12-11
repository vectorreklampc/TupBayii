using Microsoft.EntityFrameworkCore;
using TupBayiProje.Moduller.Identity.Domain;

namespace TupBayiProje.Moduller.Identity.Altyapi;

// SOT-IDN-001 Master DB baglami (TBP-249 yorum 11167). Kapsam docs/mimari/Master-DB-Sema-Sozlesmesi.md
// whitelist'indeki Kullanici ve KullaniciOturumu ile sinirlidir; migration gecmisi Identity'ye ayridir.
public sealed class IdentityMasterVeritabaniBaglami : DbContext
{
    public const string Sema = "master";
    public const string GecmisTablosu = "__IdentityEFMigrationsHistory";

    public IdentityMasterVeritabaniBaglami(DbContextOptions<IdentityMasterVeritabaniBaglami> secenekler)
        : base(secenekler)
    {
    }

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) =>
        optionsBuilder.UseNpgsql(npgsql => npgsql.MigrationsHistoryTable(GecmisTablosu, Sema));

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Sema);

        modelBuilder.Entity<Kullanici>(varlik =>
        {
            varlik.ToTable("kullanici", tablo =>
            {
                tablo.HasCheckConstraint("ck_kullanici_kullanici_adi", "kullanici_adi ~ '^[a-z0-9._-]{3,64}$'");
                tablo.HasCheckConstraint(
                    "ck_kullanici_parola_ozeti",
                    @"parola_ozeti ~ '^pbkdf2-sha512\$[0-9]+\$[A-Za-z0-9+/=]+\$[A-Za-z0-9+/=]+$'");
                tablo.HasCheckConstraint(
                    "ck_kullanici_basarisiz_giris_sayisi",
                    $"basarisiz_giris_sayisi BETWEEN 0 AND {Kullanici.AzamiBasarisizGiris}");
            });
            varlik.HasKey(kullanici => kullanici.Id).HasName("pk_kullanici");
            varlik.Property(kullanici => kullanici.Id).HasColumnName("id").ValueGeneratedNever();
            varlik.Property(kullanici => kullanici.TenantId).HasColumnName("tenant_id");
            varlik.Property(kullanici => kullanici.KullaniciAdi)
                .HasColumnName("kullanici_adi")
                .HasMaxLength(Kullanici.KullaniciAdiAzamiUzunlugu);
            varlik.Property(kullanici => kullanici.ParolaOzeti)
                .HasColumnName("parola_ozeti")
                .HasMaxLength(256);
            varlik.Property(kullanici => kullanici.BasarisizGirisSayisi).HasColumnName("basarisiz_giris_sayisi");
            varlik.Property(kullanici => kullanici.GirisKilidiBitisZamani).HasColumnName("giris_kilidi_bitis_zamani");
            varlik.Property(kullanici => kullanici.PasiflestirmeZamani).HasColumnName("pasiflestirme_zamani");
            varlik.HasIndex(kullanici => kullanici.KullaniciAdi)
                .IsUnique()
                .HasDatabaseName("ux_kullanici_kullanici_adi");
            varlik.HasIndex(kullanici => kullanici.TenantId).HasDatabaseName("ix_kullanici_tenant_id");
        });

        modelBuilder.Entity<KullaniciOturumu>(varlik =>
        {
            varlik.ToTable("kullanici_oturumu", tablo =>
            {
                tablo.HasCheckConstraint(
                    "ck_kullanici_oturumu_belirtec_ozeti",
                    $"octet_length(belirtec_ozeti) = {KullaniciOturumu.BelirtecOzetiUzunlugu}");
                tablo.HasCheckConstraint("ck_kullanici_oturumu_sure", "sona_erme_zamani > baslangic_zamani");
                tablo.HasCheckConstraint(
                    "ck_kullanici_oturumu_iptal",
                    "iptal_zamani IS NULL OR iptal_zamani >= baslangic_zamani");
            });
            varlik.HasKey(oturum => oturum.Id).HasName("pk_kullanici_oturumu");
            varlik.Property(oturum => oturum.Id).HasColumnName("id").ValueGeneratedNever();
            varlik.Property(oturum => oturum.KullaniciId).HasColumnName("kullanici_id");
            varlik.Property(oturum => oturum.BelirtecOzeti).HasColumnName("belirtec_ozeti");
            varlik.Property(oturum => oturum.BaslangicZamani).HasColumnName("baslangic_zamani");
            varlik.Property(oturum => oturum.SonaErmeZamani).HasColumnName("sona_erme_zamani");
            varlik.Property(oturum => oturum.IptalZamani).HasColumnName("iptal_zamani");
            varlik.HasIndex(oturum => oturum.BelirtecOzeti)
                .IsUnique()
                .HasDatabaseName("ux_kullanici_oturumu_belirtec_ozeti");
            varlik.HasIndex(oturum => oturum.KullaniciId).HasDatabaseName("ix_kullanici_oturumu_kullanici_id");
            varlik.HasOne<Kullanici>()
                .WithMany()
                .HasForeignKey(oturum => oturum.KullaniciId)
                .HasConstraintName("fk_kullanici_oturumu_kullanici")
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<SaaSOperatoru>(varlik =>
        {
            varlik.ToTable("saas_operatoru", tablo =>
            {
                tablo.HasCheckConstraint("ck_saas_operatoru_kullanici_adi", "kullanici_adi ~ '^[a-z0-9._-]{3,64}$'");
                tablo.HasCheckConstraint(
                    "ck_saas_operatoru_parola_ozeti",
                    @"parola_ozeti ~ '^pbkdf2-sha512\$[0-9]+\$[A-Za-z0-9+/=]+\$[A-Za-z0-9+/=]+$'");
                tablo.HasCheckConstraint(
                    "ck_saas_operatoru_basarisiz_giris_sayisi",
                    $"basarisiz_giris_sayisi BETWEEN 0 AND {SaaSOperatoru.AzamiBasarisizGiris}");
            });
            varlik.HasKey(op => op.Id).HasName("pk_saas_operatoru");
            varlik.Property(op => op.Id).HasColumnName("id").ValueGeneratedNever();
            varlik.Property(op => op.KullaniciAdi)
                .HasColumnName("kullanici_adi")
                .HasMaxLength(SaaSOperatoru.KullaniciAdiAzamiUzunlugu);
            varlik.Property(op => op.ParolaOzeti)
                .HasColumnName("parola_ozeti")
                .HasMaxLength(256);
            varlik.Property(op => op.BasarisizGirisSayisi).HasColumnName("basarisiz_giris_sayisi");
            varlik.Property(op => op.GirisKilidiBitisZamani).HasColumnName("giris_kilidi_bitis_zamani");
            varlik.Property(op => op.PasiflestirmeZamani).HasColumnName("pasiflestirme_zamani");
            varlik.HasIndex(op => op.KullaniciAdi)
                .IsUnique()
                .HasDatabaseName("ux_saas_operatoru_kullanici_adi");
        });

        modelBuilder.Entity<SaaSOperatoruOturumu>(varlik =>
        {
            varlik.ToTable("saas_operatoru_oturumu", tablo =>
            {
                tablo.HasCheckConstraint(
                    "ck_saas_operatoru_oturumu_belirtec_ozeti",
                    $"octet_length(belirtec_ozeti) = {SaaSOperatoruOturumu.BelirtecOzetiUzunlugu}");
                tablo.HasCheckConstraint("ck_saas_operatoru_oturumu_sure", "sona_erme_zamani > baslangic_zamani");
                tablo.HasCheckConstraint(
                    "ck_saas_operatoru_oturumu_iptal",
                    "iptal_zamani IS NULL OR iptal_zamani >= baslangic_zamani");
            });
            varlik.HasKey(oturum => oturum.Id).HasName("pk_saas_operatoru_oturumu");
            varlik.Property(oturum => oturum.Id).HasColumnName("id").ValueGeneratedNever();
            varlik.Property(oturum => oturum.OperatorId).HasColumnName("operator_id");
            varlik.Property(oturum => oturum.BelirtecOzeti).HasColumnName("belirtec_ozeti");
            varlik.Property(oturum => oturum.BaslangicZamani).HasColumnName("baslangic_zamani");
            varlik.Property(oturum => oturum.SonaErmeZamani).HasColumnName("sona_erme_zamani");
            varlik.Property(oturum => oturum.IptalZamani).HasColumnName("iptal_zamani");
            varlik.HasIndex(oturum => oturum.BelirtecOzeti)
                .IsUnique()
                .HasDatabaseName("ux_saas_operatoru_oturumu_belirtec_ozeti");
            varlik.HasIndex(oturum => oturum.OperatorId).HasDatabaseName("ix_saas_operatoru_oturumu_operator_id");
            varlik.HasOne<SaaSOperatoru>()
                .WithMany()
                .HasForeignKey(oturum => oturum.OperatorId)
                .HasConstraintName("fk_saas_operatoru_oturumu_operator")
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}
