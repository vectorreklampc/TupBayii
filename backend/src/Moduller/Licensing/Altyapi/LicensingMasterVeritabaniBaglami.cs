using Microsoft.EntityFrameworkCore;
using TupBayiProje.Moduller.Licensing.Domain;

namespace TupBayiProje.Moduller.Licensing.Altyapi;

// SOT-LIC-001 / SOT-DEV-001 Master DB baglami (TBP-166 sozlesmesi §2). Kapsam
// docs/mimari/Master-DB-Sema-Sozlesmesi.md whitelist'indeki abonelik, lisans ve
// cihaz ile sinirlidir; migration gecmisi Licensing'e ayridir. Cross-module
// referanslar (tenant_id, abonelik baglantisi Billing tarafinda) FK tanimaz —
// moduller arasi baglantilar plain Guid'dir (Identity emsali).
public sealed class LicensingMasterVeritabaniBaglami : DbContext
{
    public const string Sema = "master";
    public const string GecmisTablosu = "__LicensingEFMigrationsHistory";

    private static readonly string AbonelikDurumKumesi =
        string.Join(", ", Enum.GetNames<AbonelikDurumu>().Select(ad => $"'{ad}'"));

    private static readonly string LisansDurumKumesi =
        string.Join(", ", Enum.GetNames<LisansDurumu>().Select(ad => $"'{ad}'"));

    private static readonly string CihazDurumKumesi =
        string.Join(", ", Enum.GetNames<CihazDurumu>().Select(ad => $"'{ad}'"));

    public LicensingMasterVeritabaniBaglami(DbContextOptions<LicensingMasterVeritabaniBaglami> secenekler)
        : base(secenekler)
    {
    }

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) =>
        optionsBuilder.UseNpgsql(npgsql => npgsql.MigrationsHistoryTable(GecmisTablosu, Sema));

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Sema);

        modelBuilder.Entity<Abonelik>(varlik =>
        {
            // SM-SUB-001: durum kolonu kapali kume zorlar; plan parametreleri pozitif sinirlidir.
            varlik.ToTable("abonelik", tablo =>
            {
                tablo.HasCheckConstraint(
                    "ck_abonelik_durum",
                    $"durum IN ({AbonelikDurumKumesi})");
                tablo.HasCheckConstraint(
                    "ck_abonelik_plan",
                    "donem_suresi_gun > 0 AND cihaz_limiti > 0 AND trial_suresi_gun >= 0 AND grace_suresi_gun >= 0");
            });
            varlik.HasKey(abonelik => abonelik.Id).HasName("pk_abonelik");
            varlik.Property(abonelik => abonelik.Id).HasColumnName("id").ValueGeneratedNever();
            varlik.Property(abonelik => abonelik.TenantId).HasColumnName("tenant_id");
            varlik.Property(abonelik => abonelik.Durum)
                .HasColumnName("durum")
                .HasConversion<string>()
                .HasMaxLength(32);
            varlik.Property(abonelik => abonelik.TrialSuresiGun).HasColumnName("trial_suresi_gun");
            varlik.Property(abonelik => abonelik.DonemSuresiGun).HasColumnName("donem_suresi_gun");
            varlik.Property(abonelik => abonelik.GraceSuresiGun).HasColumnName("grace_suresi_gun");
            varlik.Property(abonelik => abonelik.CihazLimiti).HasColumnName("cihaz_limiti");
            varlik.Property(abonelik => abonelik.TrialBitisZamani).HasColumnName("trial_bitis_zamani");
            varlik.Property(abonelik => abonelik.DonemBitisZamani).HasColumnName("donem_bitis_zamani");
            varlik.Property(abonelik => abonelik.GraceBitisZamani).HasColumnName("grace_bitis_zamani");
            varlik.Property(abonelik => abonelik.SonOdemeNiyetiId).HasColumnName("son_odeme_niyeti_id");
            varlik.Property(abonelik => abonelik.OlusturmaZamani).HasColumnName("olusturma_zamani");
            varlik.Property(abonelik => abonelik.GuncellemeZamani).HasColumnName("guncelleme_zamani");
            varlik.HasIndex(abonelik => abonelik.TenantId).HasDatabaseName("ix_abonelik_tenant_id");
            varlik.HasIndex(abonelik => abonelik.Durum).HasDatabaseName("ix_abonelik_durum");
            varlik.Property<uint>("xmin").HasColumnName("xmin").IsRowVersion();
        });

        modelBuilder.Entity<Lisans>(varlik =>
        {
            varlik.ToTable("lisans", tablo =>
            {
                tablo.HasCheckConstraint(
                    "ck_lisans_durum",
                    $"durum IN ({LisansDurumKumesi})");
            });
            varlik.HasKey(lisans => lisans.Id).HasName("pk_lisans");
            varlik.Property(lisans => lisans.Id).HasColumnName("id").ValueGeneratedNever();
            varlik.Property(lisans => lisans.AbonelikId).HasColumnName("abonelik_id");
            varlik.Property(lisans => lisans.TenantId).HasColumnName("tenant_id");
            varlik.Property(lisans => lisans.Durum)
                .HasColumnName("durum")
                .HasConversion<string>()
                .HasMaxLength(32);
            varlik.Property(lisans => lisans.OlusturmaZamani).HasColumnName("olusturma_zamani");
            varlik.Property(lisans => lisans.GuncellemeZamani).HasColumnName("guncelleme_zamani");
            varlik.HasIndex(lisans => lisans.AbonelikId)
                .IsUnique()
                .HasDatabaseName("ux_lisans_abonelik_id");
            // Cihazin composite FK hedefi — (tenant_id, id) alternate key.
            varlik.HasAlternateKey(lisans => new { lisans.TenantId, lisans.Id })
                .HasName("ak_lisans_tenant_id");
            varlik.HasIndex(lisans => lisans.Durum).HasDatabaseName("ix_lisans_durum");
            varlik.HasOne<Abonelik>()
                .WithMany()
                .HasForeignKey(lisans => lisans.AbonelikId)
                .HasConstraintName("fk_lisans_abonelik")
                .OnDelete(DeleteBehavior.Restrict);
            varlik.Property<uint>("xmin").HasColumnName("xmin").IsRowVersion();
        });

        modelBuilder.Entity<Cihaz>(varlik =>
        {
            varlik.ToTable("cihaz", tablo =>
            {
                tablo.HasCheckConstraint(
                    "ck_cihaz_durum",
                    $"durum IN ({CihazDurumKumesi})");
                tablo.HasCheckConstraint(
                    "ck_cihaz_aktivasyon",
                    "aktivasyon_zamani IS NULL OR aktivasyon_zamani >= olusturma_zamani");
                tablo.HasCheckConstraint(
                    "ck_cihaz_geri_alma",
                    "geri_alma_zamani IS NULL OR geri_alma_zamani >= olusturma_zamani");
            });
            varlik.HasKey(cihaz => cihaz.Id).HasName("pk_cihaz");
            varlik.Property(cihaz => cihaz.Id).HasColumnName("id").ValueGeneratedNever();
            varlik.Property(cihaz => cihaz.TenantId).HasColumnName("tenant_id");
            varlik.Property(cihaz => cihaz.LisansId).HasColumnName("lisans_id");
            varlik.Property(cihaz => cihaz.Ad).HasColumnName("ad").HasMaxLength(Cihaz.MaksimumAdUzunlugu);
            varlik.Property(cihaz => cihaz.Durum)
                .HasColumnName("durum")
                .HasConversion<string>()
                .HasMaxLength(32);
            varlik.Property(cihaz => cihaz.AktivasyonZamani).HasColumnName("aktivasyon_zamani");
            varlik.Property(cihaz => cihaz.GeriAlmaZamani).HasColumnName("geri_alma_zamani");
            varlik.Property(cihaz => cihaz.OlusturmaZamani).HasColumnName("olusturma_zamani");
            varlik.Property(cihaz => cihaz.GuncellemeZamani).HasColumnName("guncelleme_zamani");
            // FK indeksi (tenant_id, lisans_id) — tenant_id'yi tek basina da kapsar.
            varlik.HasIndex(cihaz => new { cihaz.TenantId, cihaz.LisansId })
                .HasDatabaseName("ix_cihaz_tenant_id_lisans_id");
            varlik.HasIndex(cihaz => cihaz.Durum).HasDatabaseName("ix_cihaz_durum");
            varlik.HasIndex(cihaz => cihaz.LisansId).HasDatabaseName("ix_cihaz_lisans_id");
            // Composite FK: cihaz ancak ayni tenant'in lisansina baglanabilir;
            // cross-tenant lisans eslesmesi DB'de imkansizdir.
            varlik.HasOne<Lisans>()
                .WithMany()
                .HasForeignKey(cihaz => new { cihaz.TenantId, cihaz.LisansId })
                .HasPrincipalKey(lisans => new { lisans.TenantId, lisans.Id })
                .HasConstraintName("fk_cihaz_lisans")
                .OnDelete(DeleteBehavior.Restrict);
            varlik.Property<uint>("xmin").HasColumnName("xmin").IsRowVersion();
        });
    }
}
