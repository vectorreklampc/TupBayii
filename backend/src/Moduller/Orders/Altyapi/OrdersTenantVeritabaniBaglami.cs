using Microsoft.EntityFrameworkCore;
using TupBayiProje.Moduller.Orders.Domain;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Orders.Altyapi;

// SOT-ORD-001/002 tenant DB baglami (TBP-131). DogrulanmisTenantBaglami
// zorunludur — istemci beyani baglanti secimine girmez (ADR-015,
// INV-TEN-003). Tum tablolar tup semasindadir. musteri/adres/lokasyon/
// urun/tup_turu referanslari sahip modul tablolarina fiziksel FK tasir;
// Orders onlari yalniz okur (salt-okunur snapshot baglari).
public sealed class OrdersTenantVeritabaniBaglami : DbContext
{
    public const string Sema = "tup";

    public OrdersTenantVeritabaniBaglami(
        DbContextOptions<OrdersTenantVeritabaniBaglami> secenekler,
        DogrulanmisTenantBaglami tenantBaglami)
        : base(secenekler)
    {
        TenantBaglami = tenantBaglami ?? throw new ArgumentNullException(nameof(tenantBaglami));
    }

    public DogrulanmisTenantBaglami TenantBaglami { get; }

    public DbSet<Siparis> Siparisler => Set<Siparis>();

    public DbSet<SiparisKalemi> SiparisKalemleri => Set<SiparisKalemi>();

    public DbSet<TeslimatGorevi> TeslimatGorevleri => Set<TeslimatGorevi>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Sema);

        modelBuilder.Entity<Siparis>(varlik =>
        {
            varlik.ToTable("siparis", tablo =>
            {
                tablo.HasCheckConstraint("ck_siparis_id_v7", "uuid_extract_version(id) = 7");
                tablo.HasCheckConstraint(
                    "ck_siparis_durum",
                    "durum IN ('Olusturuldu', 'Atandi', 'Yolda', 'TeslimEdildi', " +
                    "'Basarisiz', 'Iptal')");
                tablo.HasCheckConstraint("ck_siparis_toplam", "tahmini_toplam >= 0");
                tablo.HasCheckConstraint(
                    "ck_siparis_idempotency",
                    $"char_length(btrim(idempotency_key, E' \t\n\r\f\v')) " +
                    $"BETWEEN 1 AND {Siparis.IdempotencyAnahtariAzamiUzunlugu}");
                tablo.HasCheckConstraint(
                    "ck_siparis_zamanlar",
                    "guncelleme_zamani >= olusturma_zamani AND " +
                    "(kapanis_zamani IS NULL OR kapanis_zamani >= olusturma_zamani) AND " +
                    "((durum IN ('Olusturuldu', 'Atandi', 'Yolda') AND kapanis_zamani IS NULL) OR " +
                    "(durum IN ('TeslimEdildi', 'Basarisiz', 'Iptal') AND kapanis_zamani IS NOT NULL))");
            });
            varlik.HasKey(siparis => siparis.Id).HasName("pk_siparis");
            varlik.Property(siparis => siparis.Id).HasColumnName("id").ValueGeneratedNever();
            varlik.Property(siparis => siparis.IsletmeId).HasColumnName("isletme_id");
            varlik.Property(siparis => siparis.MusteriId).HasColumnName("musteri_id");
            varlik.Property(siparis => siparis.MusteriAdresId).HasColumnName("musteri_adres_id");
            varlik.Property(siparis => siparis.MusteriLokasyonId).HasColumnName("musteri_lokasyon_id");
            varlik.Property(siparis => siparis.BelgeNo)
                .HasColumnName("belge_no")
                .HasMaxLength(Siparis.BelgeNoAzamiUzunlugu)
                .IsRequired();
            varlik.Property(siparis => siparis.Durum)
                .HasColumnName("durum")
                .HasMaxLength(12)
                .HasConversion<string>();
            varlik.Property(siparis => siparis.TahminiToplam)
                .HasColumnName("tahmini_toplam")
                .HasColumnType("numeric(19,4)");
            varlik.Property(siparis => siparis.SiparisNotu)
                .HasColumnName("siparis_notu")
                .HasMaxLength(Siparis.SiparisNotuAzamiUzunlugu);
            varlik.Property(siparis => siparis.IdempotencyAnahtari)
                .HasColumnName("idempotency_key")
                .HasMaxLength(Siparis.IdempotencyAnahtariAzamiUzunlugu)
                .IsRequired();
            varlik.Property(siparis => siparis.IstekOzeti)
                .HasColumnName("istek_ozeti")
                .HasMaxLength(Siparis.IstekOzetiAzamiUzunlugu)
                .IsRequired();
            varlik.Property(siparis => siparis.OlusturmaZamani).HasColumnName("olusturma_zamani");
            varlik.Property(siparis => siparis.GuncellemeZamani).HasColumnName("guncelleme_zamani");
            varlik.Property(siparis => siparis.KapanisZamani).HasColumnName("kapanis_zamani");
            varlik.HasIndex(siparis => siparis.IsletmeId).HasDatabaseName("ix_siparis_isletme_id");
            varlik.HasMany(siparis => siparis.Kalemler)
                .WithOne()
                .HasForeignKey(kalem => kalem.SiparisId)
                .OnDelete(DeleteBehavior.Restrict);
            varlik.Navigation(siparis => siparis.Kalemler)
                .UsePropertyAccessMode(PropertyAccessMode.Field);
            // ux_siparis_isletme_id, ux_siparis_idempotency, ux_siparis_belge_no,
            // bilesik FK'ler ve kilit/gecis trigger'lari yalniz DDL'de kurulur.
        });

        modelBuilder.Entity<SiparisKalemi>(varlik =>
        {
            varlik.ToTable("siparis_kalemi", tablo =>
            {
                tablo.HasCheckConstraint("ck_skalem_miktar", "miktar > 0");
                tablo.HasCheckConstraint("ck_skalem_birim_fiyat", "birim_fiyat > 0");
                tablo.HasCheckConstraint("ck_skalem_sira", "sira >= 1");
                tablo.HasCheckConstraint("ck_skalem_tutar", "tutar = miktar * birim_fiyat");
                tablo.HasCheckConstraint(
                    "ck_skalem_kaynak_turu",
                    "fiyat_kaynak_turu IN ('Liste', 'MusteriOzel')");
            });
            varlik.HasKey(kalem => new { kalem.SiparisId, kalem.Sira }).HasName("pk_siparis_kalemi");
            varlik.Property(kalem => kalem.SiparisId).HasColumnName("siparis_id");
            varlik.Property(kalem => kalem.Sira).HasColumnName("sira");
            varlik.Property(kalem => kalem.IsletmeId).HasColumnName("isletme_id");
            varlik.Property(kalem => kalem.UrunId).HasColumnName("urun_id");
            varlik.Property(kalem => kalem.TupTuruId).HasColumnName("tup_turu_id");
            varlik.Property(kalem => kalem.Miktar).HasColumnName("miktar");
            varlik.Property(kalem => kalem.BirimFiyat)
                .HasColumnName("birim_fiyat")
                .HasColumnType("numeric(19,4)");
            varlik.Property(kalem => kalem.FiyatKaynakTuru)
                .HasColumnName("fiyat_kaynak_turu")
                .HasMaxLength(16)
                .HasConversion<string>();
            varlik.Property(kalem => kalem.FiyatKaynakId).HasColumnName("fiyat_kaynak_id");
            varlik.Property(kalem => kalem.Tutar)
                .HasColumnName("tutar")
                .HasColumnType("numeric(19,4)");
        });

        modelBuilder.Entity<TeslimatGorevi>(varlik =>
        {
            varlik.ToTable("teslimat_gorev", tablo =>
            {
                tablo.HasCheckConstraint("ck_gorev_id_v7", "uuid_extract_version(id) = 7");
                tablo.HasCheckConstraint(
                    "ck_gorev_durum",
                    "durum IN ('Bekliyor', 'Atandi', 'Tamamlandi', 'Iptal', 'Basarisiz')");
                tablo.HasCheckConstraint(
                    "ck_gorev_atama_alanlari",
                    "(kurye_id IS NULL AND arac_id IS NULL AND arac_lokasyon_id IS NULL " +
                    "AND gerekli_kapasite_kg IS NULL) OR " +
                    "(kurye_id IS NOT NULL AND arac_id IS NOT NULL " +
                    "AND arac_lokasyon_id IS NOT NULL AND gerekli_kapasite_kg IS NOT NULL)");
                tablo.HasCheckConstraint(
                    "ck_gorev_atandi_dolu",
                    "durum <> 'Atandi' OR kurye_id IS NOT NULL");
                tablo.HasCheckConstraint(
                    "ck_gorev_zamanlar",
                    "guncelleme_zamani >= olusturma_zamani AND " +
                    "(kapanis_zamani IS NULL OR kapanis_zamani >= olusturma_zamani) AND " +
                    "((durum IN ('Bekliyor', 'Atandi') AND kapanis_zamani IS NULL) OR " +
                    "(durum IN ('Tamamlandi', 'Iptal', 'Basarisiz') AND kapanis_zamani IS NOT NULL))");
            });
            varlik.HasKey(gorev => gorev.Id).HasName("pk_teslimat_gorev");
            varlik.Property(gorev => gorev.Id).HasColumnName("id").ValueGeneratedNever();
            varlik.Property(gorev => gorev.IsletmeId).HasColumnName("isletme_id");
            varlik.Property(gorev => gorev.SiparisId).HasColumnName("siparis_id");
            varlik.Property(gorev => gorev.Durum)
                .HasColumnName("durum")
                .HasMaxLength(12)
                .HasConversion<string>();
            varlik.Property(gorev => gorev.KuryeId).HasColumnName("kurye_id");
            varlik.Property(gorev => gorev.AracId).HasColumnName("arac_id");
            varlik.Property(gorev => gorev.AracLokasyonId).HasColumnName("arac_lokasyon_id");
            varlik.Property(gorev => gorev.GerekliKapasiteKg)
                .HasColumnName("gerekli_kapasite_kg")
                .HasColumnType("numeric(9,2)");
            varlik.Property(gorev => gorev.OlusturmaZamani).HasColumnName("olusturma_zamani");
            varlik.Property(gorev => gorev.GuncellemeZamani).HasColumnName("guncelleme_zamani");
            varlik.Property(gorev => gorev.KapanisZamani).HasColumnName("kapanis_zamani");
            varlik.Property(gorev => gorev.IadeKapanisZamani)
                .HasColumnName("iade_kapanis_zamani");
            // ux_gorev_siparis_aktif / ux_gorev_kurye_aktif /
            // ux_gorev_arac_aktif partial index'leri ve trg_gorev_kilit
            // yalniz DDL'de kurulur (partial index EF ile tanimlanmaz).
        });
    }
}
