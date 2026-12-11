using Microsoft.EntityFrameworkCore;
using TupBayiProje.Moduller.Accounting.Domain;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Accounting.Altyapi;

// SOT-ACC-001 tenant DB baglami (TBP-100). DogrulanmisTenantBaglami zorunludur —
// istemci beyani baglanti secimine girmez (ADR-015, INV-TEN-003). Tum tablolar
// tup semasindadir. musteri referansi Customers'in tablosuna fiziksel FK tasir;
// Accounting onu yalniz okur.
public sealed class AccountingTenantVeritabaniBaglami : DbContext
{
    public const string Sema = "tup";

    public AccountingTenantVeritabaniBaglami(
        DbContextOptions<AccountingTenantVeritabaniBaglami> secenekler,
        DogrulanmisTenantBaglami tenantBaglami)
        : base(secenekler)
    {
        TenantBaglami = tenantBaglami ?? throw new ArgumentNullException(nameof(tenantBaglami));
    }

    public DogrulanmisTenantBaglami TenantBaglami { get; }

    public DbSet<CariHareket> CariHareketler => Set<CariHareket>();

    public DbSet<MusteriKrediSarti> MusteriKrediSartlari => Set<MusteriKrediSarti>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Sema);

        modelBuilder.Entity<CariHareket>(varlik =>
        {
            varlik.ToTable("cari_hareket", tablo =>
            {
                tablo.HasCheckConstraint("ck_cari_id_v7", "uuid_extract_version(id) = 7");
                tablo.HasCheckConstraint("ck_cari_turu", "turu IN ('Borc', 'Alacak')");
                tablo.HasCheckConstraint("ck_cari_tutar", "tutar > 0");
            });
            varlik.HasKey(kayit => kayit.Id).HasName("pk_cari_hareket");

            varlik.Property(kayit => kayit.Id).HasColumnName("id");
            varlik.Property(kayit => kayit.IsletmeId).HasColumnName("isletme_id");
            varlik.Property(kayit => kayit.MusteriId).HasColumnName("musteri_id");
            varlik.Property(kayit => kayit.Turu)
                .HasColumnName("turu")
                .HasConversion<string>()
                .HasMaxLength(8);
            varlik.Property(kayit => kayit.Tutar).HasColumnName("tutar").HasColumnType("numeric(19,4)");
            varlik.Property(kayit => kayit.BelgeNo)
                .HasColumnName("belge_no")
                .HasMaxLength(CariHareket.BelgeNoAzamiUzunlugu);
            varlik.Property(kayit => kayit.Aciklama)
                .HasColumnName("aciklama")
                .HasMaxLength(CariHareket.AciklamaAzamiUzunlugu);
            varlik.Property(kayit => kayit.IdempotencyAnahtari)
                .HasColumnName("idempotency_key")
                .HasMaxLength(CariHareket.IdempotencyAnahtariAzamiUzunlugu)
                .IsRequired();
            varlik.Property(kayit => kayit.TersKayitId).HasColumnName("ters_kayit_id");
            varlik.Property(kayit => kayit.VadeTarihi).HasColumnName("vade_tarihi");
            varlik.Property(kayit => kayit.KayitZamani).HasColumnName("kayit_zamani");

            varlik.Ignore(kayit => kayit.TersKayitMi);
            varlik.HasIndex(kayit => new { kayit.IsletmeId, kayit.MusteriId, kayit.KayitZamani })
                .HasDatabaseName("ix_cari_musteri_zaman");
            // ux_cari_idempotency, ux_cari_isletme_id, ux_cari_ters_tek,
            // fk_cari_musteri ve fk_cari_ters yalniz DDL'de: modul sinirini
            // asmamak icin EF tarafinda baska modul entity'sine iliski
            // kurulmaz; append-only kurali trigger'larla zorlanir.
        });

        modelBuilder.Entity<MusteriKrediSarti>(varlik =>
        {
            varlik.ToTable("musteri_kredi_sarti", tablo =>
            {
                tablo.HasCheckConstraint("ck_kredi_limit", "kredi_limiti IS NULL OR kredi_limiti >= 0");
                tablo.HasCheckConstraint("ck_kredi_vade", "vade_gunu IS NULL OR (vade_gunu >= 0 AND vade_gunu <= 3650)");
            });
            varlik.HasKey(sart => new { sart.IsletmeId, sart.MusteriId }).HasName("pk_musteri_kredi_sarti");

            varlik.Property(sart => sart.IsletmeId).HasColumnName("isletme_id");
            varlik.Property(sart => sart.MusteriId).HasColumnName("musteri_id");
            varlik.Property(sart => sart.KrediLimiti).HasColumnName("kredi_limiti").HasColumnType("numeric(19,4)");
            varlik.Property(sart => sart.VadeGunu).HasColumnName("vade_gunu");
            varlik.Property(sart => sart.OlusturmaZamani).HasColumnName("olusturma_zamani");
            varlik.Property(sart => sart.GuncellemeZamani).HasColumnName("guncelleme_zamani");

            // fk_kredi_musteri bilesik FK'si yalniz DDL'de (modul sinirini
            // asmamak icin EF iliskisi kurulmaz).
        });
    }
}
