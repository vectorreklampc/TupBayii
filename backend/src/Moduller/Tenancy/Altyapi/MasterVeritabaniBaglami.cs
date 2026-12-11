using Microsoft.EntityFrameworkCore;
using TupBayiProje.Moduller.Tenancy.Domain;

namespace TupBayiProje.Moduller.Tenancy.Altyapi;

// Master DB baglami. Kapsam docs/mimari/Master-DB-Sema-Sozlesmesi.md whitelist'iyle sinirlidir;
// TBP-59 yalniz Tenant ve TenantVeritabani'ni esler; TBP-60 TenantVeritabani'na baglanti metadata'si ekler;
// TBP-61 TenantProvisioningIsi durum makinesini ekler. Tum tablolar ve migration gecmisi master semasindadir.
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

        modelBuilder.Entity<TenantProvisioningIsi>(varlik =>
        {
            // TBP-61 / SM-TEN-001: durum kolonu kapali kume zorlar (check kisiti); gecersiz enum adi DB'de de tutunamaz.
            // tenant_id tekil anahtari ayni tenant icin ikinci is acilmasini atomik olarak engeller
            // (check-then-act yerine unique claim). xmin optimistic concurrency tasir.
            varlik.ToTable("tenant_provisioning_isi", tablo =>
            {
                tablo.HasCheckConstraint(
                    "ck_tenant_provisioning_isi_durum",
                    "durum IN ('Kuyrukta', 'Calisiyor', 'Hatali', 'Tamamlandi', 'Basarisiz', 'IptalEdildi')");
                tablo.HasCheckConstraint("ck_tenant_provisioning_isi_deneme_sayisi", "deneme_sayisi >= 0");
                tablo.HasCheckConstraint(
                    "ck_tenant_provisioning_isi_son_hata_kodu",
                    "son_hata_kodu IS NULL OR length(btrim(son_hata_kodu)) > 0");
            });
            varlik.HasKey(isi => isi.Id).HasName("pk_tenant_provisioning_isi");
            varlik.Property(isi => isi.Id).HasColumnName("id").ValueGeneratedNever();
            varlik.Property(isi => isi.TenantId).HasColumnName("tenant_id");
            varlik.Property(isi => isi.Durum)
                .HasColumnName("durum")
                .HasConversion<string>()
                .HasMaxLength(16);
            varlik.Property(isi => isi.DenemeSayisi).HasColumnName("deneme_sayisi");
            varlik.Property(isi => isi.SonHataKodu).HasColumnName("son_hata_kodu").HasMaxLength(128);
            varlik.Property(isi => isi.OlusturmaZamani).HasColumnName("olusturma_zamani");
            varlik.Property(isi => isi.GuncellemeZamani).HasColumnName("guncelleme_zamani");
            varlik.Property<uint>("xmin").HasColumnName("xmin").IsRowVersion();
            varlik.HasIndex(isi => isi.TenantId)
                .IsUnique()
                .HasDatabaseName("ix_tenant_provisioning_isi_tenant_id");
            varlik.HasIndex(isi => isi.Durum).HasDatabaseName("ix_tenant_provisioning_isi_durum");
            varlik.HasOne<Tenant>()
                .WithMany()
                .HasForeignKey(isi => isi.TenantId)
                .HasConstraintName("fk_tenant_provisioning_isi_tenant")
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<TenantMigrationSurumu>(varlik =>
        {
            // TBP-66 / ADR-016: tenant basina tek registry satiri (unique tenant_id atomik claim);
            // surum_id kapali degildir ama bos olamaz ve kolon siniri DB'de de zorlanir.
            // tenant_id'ye gore is sorgusu ve surum'e gore batch sorgusu icin iki indeks.
            varlik.ToTable("tenant_migration_surumu", tablo =>
            {
                tablo.HasCheckConstraint(
                    "ck_tenant_migration_surumu_surum_id",
                    "surum_id ~ '^[0-9]{14}_[A-Za-z][A-Za-z0-9_]*$'");
            });
            varlik.HasKey(surum => surum.Id).HasName("pk_tenant_migration_surumu");
            varlik.Property(surum => surum.Id).HasColumnName("id").ValueGeneratedNever();
            varlik.Property(surum => surum.TenantId).HasColumnName("tenant_id");
            varlik.Property(surum => surum.SurumId).HasColumnName("surum_id").HasMaxLength(128);
            varlik.Property(surum => surum.OlusturmaZamani).HasColumnName("olusturma_zamani");
            varlik.Property(surum => surum.GuncellemeZamani).HasColumnName("guncelleme_zamani");
            varlik.Property<uint>("xmin").HasColumnName("xmin").IsRowVersion();
            varlik.HasIndex(surum => surum.TenantId)
                .IsUnique()
                .HasDatabaseName("ix_tenant_migration_surumu_tenant_id");
            varlik.HasIndex(surum => surum.SurumId).HasDatabaseName("ix_tenant_migration_surumu_surum_id");
            varlik.HasOne<Tenant>()
                .WithMany()
                .HasForeignKey(surum => surum.TenantId)
                .HasConstraintName("fk_tenant_migration_surumu_tenant")
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<TenantMigrationIsi>(varlik =>
        {
            // TBP-67 / ADR-016: (tenant_id, hedef_surum_id) unique atomik kuyruk kaydi;
            // kismi unique indeks tenant basina en fazla bir canli is garanti eder
            // (ayni tenant'a paralel migration kosamaz). Kapali durum kumesi ve kanonik
            // hedef surum bicimi DB'de check kisitlariyla zorlanir.
            varlik.ToTable("tenant_migration_isi", tablo =>
            {
                tablo.HasCheckConstraint(
                    "ck_tenant_migration_isi_durum",
                    "durum in ('Kuyrukta','Calisiyor','Hatali','Tamamlandi','Basarisiz','IptalEdildi')");
                tablo.HasCheckConstraint(
                    "ck_tenant_migration_isi_deneme_sayisi",
                    "deneme_sayisi >= 0");
                tablo.HasCheckConstraint(
                    "ck_tenant_migration_isi_son_hata_kodu",
                    "son_hata_kodu is null or length(btrim(son_hata_kodu)) > 0");
                tablo.HasCheckConstraint(
                    "ck_tenant_migration_isi_hedef_surum_id",
                    "hedef_surum_id ~ '^[0-9]{14}_[A-Za-z][A-Za-z0-9_]*$'");
            });
            varlik.HasKey(isi => isi.Id).HasName("pk_tenant_migration_isi");
            varlik.Property(isi => isi.Id).HasColumnName("id").ValueGeneratedNever();
            varlik.Property(isi => isi.TenantId).HasColumnName("tenant_id");
            varlik.Property(isi => isi.HedefSurumId).HasColumnName("hedef_surum_id").HasMaxLength(128);
            varlik.Property(isi => isi.Durum)
                .HasColumnName("durum")
                .HasConversion<string>()
                .HasMaxLength(16);
            varlik.Property(isi => isi.DenemeSayisi).HasColumnName("deneme_sayisi");
            varlik.Property(isi => isi.SonHataKodu).HasColumnName("son_hata_kodu").HasMaxLength(128);
            varlik.Property(isi => isi.OlusturmaZamani).HasColumnName("olusturma_zamani");
            varlik.Property(isi => isi.GuncellemeZamani).HasColumnName("guncelleme_zamani");
            varlik.Property<uint>("xmin").HasColumnName("xmin").IsRowVersion();
            varlik.HasIndex(isi => new { isi.TenantId, isi.HedefSurumId })
                .IsUnique()
                .HasDatabaseName("ix_tenant_migration_isi_tenant_hedef");
            // Kuyruk cekimi durum+olusturma zamani siralidir; canli tek is tenant'a kisitlidir.
            varlik.HasIndex(isi => new { isi.Durum, isi.OlusturmaZamani })
                .HasDatabaseName("ix_tenant_migration_isi_kuyruk");
            varlik.HasIndex(isi => isi.TenantId)
                .IsUnique()
                .HasDatabaseName("ix_tenant_migration_isi_tenant_canli")
                .HasFilter("durum in ('Kuyrukta','Calisiyor','Hatali')");
            varlik.HasOne<Tenant>()
                .WithMany()
                .HasForeignKey(isi => isi.TenantId)
                .HasConstraintName("fk_tenant_migration_isi_tenant")
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}
