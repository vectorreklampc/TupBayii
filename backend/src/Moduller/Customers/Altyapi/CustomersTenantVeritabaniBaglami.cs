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

    public DbSet<MusteriAdresi> MusteriAdresleri => Set<MusteriAdresi>();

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
                // TBP-98: kanonik telefon bicimi yalniz rakam (10-15).
                tablo.HasCheckConstraint(
                    "ck_musteri_telefon_format",
                    "telefon IS NULL OR telefon ~ '^[0-9]{10,15}$'");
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
            // TBP-102: contract version alani; UPDATE/DELETE kosulunda
            // eski versiyon beklentisi zorlanir (optimistic concurrency).
            varlik.Property(musteri => musteri.Versiyon)
                .HasColumnName("versiyon")
                .IsConcurrencyToken();
            varlik.HasIndex(musteri => musteri.IsletmeId).HasDatabaseName("ix_musteri_isletme_id");
            varlik.HasIndex(musteri => musteri.Telefon).HasDatabaseName("ix_musteri_telefon");
            // Bilesik anahtar: adres kayitlari musteriyi (isletme_id, id) ile
            // referanslar; ux_musteri_isletme_id DDL'de de kurulur.
            varlik.HasAlternateKey(musteri => new { musteri.IsletmeId, musteri.Id })
                .HasName("ux_musteri_isletme_id");
            // ux_musteri_isletme_telefon kismi indekstir (TBP-98 duplicate
            // policy); EF tarafinda filtresiz eslenemez, yalniz DDL'de kurulur.
            // fk_musteri_isletme yalniz DDL'de: modul sinirini asmamak icin EF
            // tarafinda Tenant Operations entity'sine iliski kurulmaz.
        });

        modelBuilder.Entity<MusteriAdresi>(varlik =>
        {
            varlik.ToTable("musteri_adresi", tablo =>
            {
                tablo.HasCheckConstraint("ck_adres_id_v7", "uuid_extract_version(id) = 7");
                tablo.HasCheckConstraint(
                    "ck_adres_baslik",
                    $"char_length(btrim(baslik, E' \t\n\r\f\v')) BETWEEN 1 AND {MusteriAdresi.BaslikAzamiUzunlugu}");
                tablo.HasCheckConstraint(
                    "ck_adres_satiri",
                    $"char_length(btrim(adres_satiri, E' \t\n\r\f\v')) BETWEEN 1 AND {MusteriAdresi.AdresSatiriAzamiUzunlugu}");
                tablo.HasCheckConstraint(
                    "ck_adres_pasif",
                    "pasiflestirme_zamani IS NULL OR pasiflestirme_zamani >= olusturma_zamani");
            });
            varlik.HasKey(adres => adres.Id).HasName("pk_musteri_adresi");
            varlik.Property(adres => adres.Id).HasColumnName("id").ValueGeneratedNever();
            varlik.Property(adres => adres.IsletmeId).HasColumnName("isletme_id");
            varlik.Property(adres => adres.MusteriId).HasColumnName("musteri_id");
            varlik.Property(adres => adres.Baslik)
                .HasColumnName("baslik")
                .HasMaxLength(MusteriAdresi.BaslikAzamiUzunlugu);
            varlik.Property(adres => adres.Mahalle)
                .HasColumnName("mahalle")
                .HasMaxLength(MusteriAdresi.MahalleAzamiUzunlugu);
            varlik.Property(adres => adres.AdresSatiri)
                .HasColumnName("adres_satiri")
                .HasMaxLength(MusteriAdresi.AdresSatiriAzamiUzunlugu);
            varlik.Property(adres => adres.Ilce)
                .HasColumnName("ilce")
                .HasMaxLength(MusteriAdresi.IlceAzamiUzunlugu);
            varlik.Property(adres => adres.Il)
                .HasColumnName("il")
                .HasMaxLength(MusteriAdresi.IlAzamiUzunlugu);
            varlik.Property(adres => adres.TeslimatNotu)
                .HasColumnName("teslimat_notu")
                .HasMaxLength(MusteriAdresi.TeslimatNotuAzamiUzunlugu);
            varlik.Property(adres => adres.BirincilMi).HasColumnName("birincil_mi");
            varlik.Property(adres => adres.OlusturmaZamani).HasColumnName("olusturma_zamani");
            varlik.Property(adres => adres.GuncellemeZamani).HasColumnName("guncelleme_zamani");
            varlik.Property(adres => adres.PasiflestirmeZamani).HasColumnName("pasiflestirme_zamani");
            varlik.HasIndex(adres => adres.MusteriId).HasDatabaseName("ix_adres_musteri_id");
            // Bilesik FK: adres ancak ayni isletmeye ait bir musteriye
            // baglanabilir (depo->sube kalibi).
            varlik.HasOne<Musteri>()
                .WithMany()
                .HasForeignKey(adres => new { adres.IsletmeId, adres.MusteriId })
                .HasPrincipalKey(musteri => new { musteri.IsletmeId, musteri.Id })
                .HasConstraintName("fk_adres_musteri")
                .OnDelete(DeleteBehavior.Restrict);
            // ux_adres_musteri_birincil kismi indekstir; EF tarafinda
            // filtresiz eslenemez, yalniz DDL'de kurulur.
        });
    }
}
