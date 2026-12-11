using Microsoft.EntityFrameworkCore;
using TupBayiProje.Moduller.Customers.Domain;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Customers.Altyapi;

// SOT-CUS-001 tenant DB baglami (TBP-96). DogrulanmisTenantBaglami zorunludur —
// istemci beyani baglanti secimine girmez (ADR-015, INV-TEN-003). Tum tablolar
// tup semasindadir. isletme referansi Tenant Operations'in tablosuna fiziksel
// FK tasir; Customers yalniz okur, isletme kaydina yazamaz.
public sealed class CustomersTenantVeritabaniBaglami : DbContext
{
    public const string Sema = "tup";

    public CustomersTenantVeritabaniBaglami(
        DbContextOptions<CustomersTenantVeritabaniBaglami> secenekler,
        DogrulanmisTenantBaglami tenantBaglami)
        : base(secenekler)
    {
        TenantBaglami = tenantBaglami ?? throw new ArgumentNullException(nameof(tenantBaglami));
    }

    public DogrulanmisTenantBaglami TenantBaglami { get; }

    public DbSet<Musteri> Musteriler => Set<Musteri>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Sema);

        modelBuilder.Entity<Musteri>(varlik =>
        {
            varlik.ToTable("musteri", tablo =>
            {
                tablo.HasCheckConstraint("ck_musteri_id_v7", "uuid_extract_version(id) = 7");
                tablo.HasCheckConstraint(
                    "ck_musteri_ad",
                    $"char_length(btrim(ad, E' \t\n\r\f\v')) BETWEEN 1 AND {Musteri.AdAzamiUzunlugu}");
                tablo.HasCheckConstraint("ck_musteri_turu", "turu IN ('Bireysel', 'Ticari')");
                tablo.HasCheckConstraint(
                    "ck_musteri_pasif",
                    "pasiflestirme_zamani IS NULL OR pasiflestirme_zamani >= olusturma_zamani");
            });
            varlik.HasKey(musteri => musteri.Id).HasName("pk_musteri");
            varlik.Property(musteri => musteri.Id).HasColumnName("id").ValueGeneratedNever();
            varlik.Property(musteri => musteri.IsletmeId).HasColumnName("isletme_id");
            varlik.Property(musteri => musteri.Turu)
                .HasColumnName("turu")
                .HasConversion<string>()
                .HasMaxLength(16);
            varlik.Property(musteri => musteri.Ad).HasColumnName("ad").HasMaxLength(Musteri.AdAzamiUzunlugu);
            varlik.Property(musteri => musteri.Telefon)
                .HasColumnName("telefon")
                .HasMaxLength(Musteri.TelefonAzamiUzunlugu);
            varlik.Property(musteri => musteri.VergiNumarasi)
                .HasColumnName("vergi_numarasi")
                .HasMaxLength(Musteri.VergiNumarasiAzamiUzunlugu);
            varlik.Property(musteri => musteri.OlusturmaZamani).HasColumnName("olusturma_zamani");
            varlik.Property(musteri => musteri.GuncellemeZamani).HasColumnName("guncelleme_zamani");
            varlik.Property(musteri => musteri.PasiflestirmeZamani).HasColumnName("pasiflestirme_zamani");
            varlik.HasIndex(musteri => musteri.IsletmeId).HasDatabaseName("ix_musteri_isletme_id");
            varlik.HasIndex(musteri => musteri.Telefon).HasDatabaseName("ix_musteri_telefon");
            // fk_musteri_isletme yalniz DDL'de: modul sinirini asmamak icin EF
            // tarafinda Tenant Operations entity'sine iliski kurulmaz.
        });
    }
}
