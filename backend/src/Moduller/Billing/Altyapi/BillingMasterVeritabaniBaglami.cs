using Microsoft.EntityFrameworkCore;
using TupBayiProje.Moduller.Billing.Domain;

namespace TupBayiProje.Moduller.Billing.Altyapi;

// SOT-BIL-001 Master DB baglami (TBP-166 sozlesmesi §2.4, §5). Kapsam
// docs/mimari/Master-DB-Sema-Sozlesmesi.md whitelist'indeki odeme_niyeti,
// odeme_denemesi ve odeme_saglayici_olayi ile sinirlidir; migration gecmisi
// Billing'e ayridir. abonelik_id moduller arasi plain Guid'dir — Billing
// Licensing modeline FK tanimaz.
public sealed class BillingMasterVeritabaniBaglami : DbContext
{
    public const string Sema = "master";
    public const string GecmisTablosu = "__BillingEFMigrationsHistory";

    private static readonly string NiyetiDurumKumesi =
        string.Join(", ", Enum.GetNames<OdemeNiyetiDurumu>().Select(ad => $"'{ad}'"));

    private static readonly string OlayIslemeDurumKumesi =
        string.Join(", ", Enum.GetNames<OdemeOlayIslemeDurumu>().Select(ad => $"'{ad}'"));

    private static readonly string OlaySonucKumesi =
        string.Join(", ", Enum.GetNames<OdemeOlaySonucu>().Select(ad => $"'{ad}'"));

    public BillingMasterVeritabaniBaglami(DbContextOptions<BillingMasterVeritabaniBaglami> secenekler)
        : base(secenekler)
    {
    }

    public DbSet<OdemeNiyeti> OdemeNiyetleri => Set<OdemeNiyeti>();

    public DbSet<OdemeDenemesi> OdemeDenemeleri => Set<OdemeDenemesi>();

    public DbSet<OdemeSaglayiciOlayi> OdemeSaglayiciOlaylari => Set<OdemeSaglayiciOlayi>();

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) =>
        optionsBuilder.UseNpgsql(npgsql => npgsql.MigrationsHistoryTable(GecmisTablosu, Sema));

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Sema);

        modelBuilder.Entity<OdemeNiyeti>(varlik =>
        {
            varlik.ToTable("odeme_niyeti", tablo =>
            {
                tablo.HasCheckConstraint(
                    "ck_odeme_niyeti_durum",
                    $"durum IN ({NiyetiDurumKumesi})");
                tablo.HasCheckConstraint("ck_odeme_niyeti_tutar", "tutar > 0");
                tablo.HasCheckConstraint(
                    "ck_odeme_niyeti_para_birimi",
                    "para_birimi ~ '^[A-Z]{3}$'");
            });
            varlik.HasKey(niyet => niyet.Id).HasName("pk_odeme_niyeti");
            varlik.Property(niyet => niyet.Id).HasColumnName("id").ValueGeneratedNever();
            varlik.Property(niyet => niyet.AbonelikId).HasColumnName("abonelik_id");
            varlik.Property(niyet => niyet.Tutar).HasColumnName("tutar").HasPrecision(19, 4);
            varlik.Property(niyet => niyet.ParaBirimi).HasColumnName("para_birimi").HasMaxLength(3);
            varlik.Property(niyet => niyet.IdempotencyKey)
                .HasColumnName("idempotency_key")
                .HasMaxLength(OdemeNiyeti.MaksimumIdempotencyKeyUzunlugu);
            varlik.Property(niyet => niyet.Durum)
                .HasColumnName("durum")
                .HasConversion<string>()
                .HasMaxLength(32);
            varlik.Property(niyet => niyet.DenemeSayisi).HasColumnName("deneme_sayisi");
            varlik.Property(niyet => niyet.OlusturmaZamani).HasColumnName("olusturma_zamani");
            varlik.Property(niyet => niyet.GuncellemeZamani).HasColumnName("guncelleme_zamani");
            // Atomik claim (TBP-166 §5.4 kalibi): ayni intent anahtari ikinci niyet uretemez.
            varlik.HasIndex(niyet => niyet.IdempotencyKey)
                .IsUnique()
                .HasDatabaseName("ux_odeme_niyeti_idempotency_key");
            varlik.HasIndex(niyet => niyet.AbonelikId).HasDatabaseName("ix_odeme_niyeti_abonelik_id");
            varlik.HasIndex(niyet => niyet.Durum).HasDatabaseName("ix_odeme_niyeti_durum");
            varlik.Property<uint>("xmin").HasColumnName("xmin").IsRowVersion();
        });

        modelBuilder.Entity<OdemeDenemesi>(varlik =>
        {
            varlik.ToTable("odeme_denemesi", tablo =>
            {
                tablo.HasCheckConstraint(
                    "ck_odeme_denemesi_sonuc",
                    "sonuc_zamani IS NULL OR sonuc_zamani >= baslangic_zamani");
            });
            varlik.HasKey(deneme => deneme.Id).HasName("pk_odeme_denemesi");
            varlik.Property(deneme => deneme.Id).HasColumnName("id").ValueGeneratedNever();
            varlik.Property(deneme => deneme.OdemeNiyetiId).HasColumnName("odeme_niyeti_id");
            varlik.Property(deneme => deneme.SaglayiciDenemeId)
                .HasColumnName("saglayici_deneme_id")
                .HasMaxLength(OdemeDenemesi.MaksimumSaglayiciReferansUzunlugu);
            varlik.Property(deneme => deneme.BaslangicZamani).HasColumnName("baslangic_zamani");
            varlik.Property(deneme => deneme.SonucZamani).HasColumnName("sonuc_zamani");
            varlik.Property(deneme => deneme.SonucKodu)
                .HasColumnName("sonuc_kodu")
                .HasMaxLength(OdemeDenemesi.MaksimumSonucKoduUzunlugu);
            varlik.HasIndex(deneme => deneme.OdemeNiyetiId).HasDatabaseName("ix_odeme_denemesi_niyet_id");
            // TBP-169: webhook inbox'u provider deneme referansiyla niyet
            // eslemesini buradan kurar.
            varlik.HasIndex(deneme => deneme.SaglayiciDenemeId)
                .HasDatabaseName("ix_odeme_denemesi_saglayici_deneme_id");
            varlik.HasOne<OdemeNiyeti>()
                .WithMany()
                .HasForeignKey(deneme => deneme.OdemeNiyetiId)
                .HasConstraintName("fk_odeme_denemesi_niyet")
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<OdemeSaglayiciOlayi>(varlik =>
        {
            // Append-only (TBP-166 §5): olay icerigi (dedup anahtari, tip, zamani,
            // sonuc) degismezdir; isleme_durumu Bekliyor -> Islendi tek yonlu tuketim
            // isaretidir — guncelleme yalniz OdemeNiyeti gecisinin kanit tuketimidir.
            varlik.ToTable("odeme_saglayici_olayi", tablo =>
            {
                tablo.HasCheckConstraint(
                    "ck_odeme_saglayici_olayi_isleme",
                    $"isleme_durumu IN ({OlayIslemeDurumKumesi})");
                tablo.HasCheckConstraint(
                    "ck_odeme_saglayici_olayi_sonuc",
                    $"sonuc IN ({OlaySonucKumesi})");
            });
            varlik.HasKey(olay => olay.Id).HasName("pk_odeme_saglayici_olayi");
            varlik.Property(olay => olay.Id).HasColumnName("id").ValueGeneratedNever();
            varlik.Property(olay => olay.OdemeNiyetiId).HasColumnName("odeme_niyeti_id");

            // Payload'daki dogrulanmamis niyet beyani — FK degil; dedup-binding
            // icin degismez referanstir.
            varlik.Property(olay => olay.NiyetBeyani).HasColumnName("niyet_beyani");
            varlik.Property(olay => olay.SaglayiciOlayId)
                .HasColumnName("saglayici_olay_id")
                .HasMaxLength(OdemeSaglayiciOlayi.MaksimumOlayIdUzunlugu);
            varlik.Property(olay => olay.OlayTipi)
                .HasColumnName("olay_tipi")
                .HasMaxLength(OdemeSaglayiciOlayi.MaksimumOlayTipiUzunlugu);
            varlik.Property(olay => olay.SaglayiciOlayZamani).HasColumnName("saglayici_olay_zamani");
            varlik.Property(olay => olay.IslemeDurumu)
                .HasColumnName("isleme_durumu")
                .HasConversion<string>()
                .HasMaxLength(32);
            varlik.Property(olay => olay.Sonuc)
                .HasColumnName("sonuc")
                .HasConversion<string>()
                .HasMaxLength(32);
            varlik.Property(olay => olay.SaglayiciDenemeId)
                .HasColumnName("saglayici_deneme_id")
                .HasMaxLength(OdemeDenemesi.MaksimumSaglayiciReferansUzunlugu);
            varlik.Property(olay => olay.AlinmaZamani).HasColumnName("alinma_zamani");
            // INV-PAY-002 dedup: ayni provider olay kimligi ikinci kez yazilamaz.
            varlik.HasIndex(olay => olay.SaglayiciOlayId)
                .IsUnique()
                .HasDatabaseName("ux_odeme_saglayici_olayi_olay_id");
            varlik.HasIndex(olay => olay.OdemeNiyetiId).HasDatabaseName("ix_odeme_saglayici_olayi_niyet_id");
            varlik.HasOne<OdemeNiyeti>()
                .WithMany()
                .HasForeignKey(olay => olay.OdemeNiyetiId)
                .HasConstraintName("fk_odeme_saglayici_olayi_niyet")
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}
