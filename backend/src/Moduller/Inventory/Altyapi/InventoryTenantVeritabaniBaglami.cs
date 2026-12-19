using Microsoft.EntityFrameworkCore;
using TupBayiProje.Moduller.Inventory.Domain;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Inventory.Altyapi;

// SOT-INV-001 tenant DB baglami (TBP-108). DogrulanmisTenantBaglami
// zorunludur — istemci beyani baglanti secimine girmez (ADR-015,
// INV-TEN-003). Tum tablolar tup semasindadir. depo/musteri referanslari
// sahip modul tablolarina fiziksel FK tasir; Inventory yalniz okur.
public sealed class InventoryTenantVeritabaniBaglami : DbContext
{
    public const string Sema = "tup";

    public InventoryTenantVeritabaniBaglami(
        DbContextOptions<InventoryTenantVeritabaniBaglami> secenekler,
        DogrulanmisTenantBaglami tenantBaglami)
        : base(secenekler)
    {
        TenantBaglami = tenantBaglami ?? throw new ArgumentNullException(nameof(tenantBaglami));
    }

    public DogrulanmisTenantBaglami TenantBaglami { get; }

    public DbSet<StokLokasyon> StokLokasyonlar => Set<StokLokasyon>();

    public DbSet<StokHareket> StokHareketler => Set<StokHareket>();

    public DbSet<StokBakiye> StokBakiyeler => Set<StokBakiye>();

    public DbSet<StokSayim> StokSayimlar => Set<StokSayim>();

    public DbSet<StokSayimKalemi> StokSayimKalemleri => Set<StokSayimKalemi>();

    public DbSet<StokUyum> StokUyumlar => Set<StokUyum>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Sema);

        modelBuilder.Entity<StokLokasyon>(varlik =>
        {
            varlik.ToTable("stok_lokasyon", tablo =>
            {
                tablo.HasCheckConstraint("ck_lokasyon_id_v7", "uuid_extract_version(id) = 7");
                tablo.HasCheckConstraint(
                    "ck_lokasyon_turu",
                    "turu IN ('Depo', 'Arac', 'Musteri')");
                tablo.HasCheckConstraint(
                    "ck_lokasyon_tek_hedef",
                    "(turu = 'Depo' AND depo_id IS NOT NULL AND arac_id IS NULL AND musteri_id IS NULL) OR " +
                    "(turu = 'Arac' AND arac_id IS NOT NULL AND depo_id IS NULL AND musteri_id IS NULL) OR " +
                    "(turu = 'Musteri' AND musteri_id IS NOT NULL AND depo_id IS NULL AND arac_id IS NULL)");
                tablo.HasCheckConstraint(
                    "ck_lokasyon_pasif",
                    "pasiflestirme_zamani IS NULL OR pasiflestirme_zamani >= olusturma_zamani");
            });
            varlik.HasKey(lokasyon => lokasyon.Id).HasName("pk_stok_lokasyon");
            varlik.Property(lokasyon => lokasyon.Id).HasColumnName("id").ValueGeneratedNever();
            varlik.Property(lokasyon => lokasyon.IsletmeId).HasColumnName("isletme_id");
            varlik.Property(lokasyon => lokasyon.Turu)
                .HasColumnName("turu")
                .HasMaxLength(10)
                .HasConversion<string>();
            varlik.Property(lokasyon => lokasyon.DepoId).HasColumnName("depo_id");
            varlik.Property(lokasyon => lokasyon.AracId).HasColumnName("arac_id");
            varlik.Property(lokasyon => lokasyon.MusteriId).HasColumnName("musteri_id");
            varlik.Property(lokasyon => lokasyon.OlusturmaZamani).HasColumnName("olusturma_zamani");
            varlik.Property(lokasyon => lokasyon.GuncellemeZamani).HasColumnName("guncelleme_zamani");
            varlik.Property(lokasyon => lokasyon.PasiflestirmeZamani).HasColumnName("pasiflestirme_zamani");
            varlik.HasIndex(lokasyon => lokasyon.IsletmeId).HasDatabaseName("ix_stok_lokasyon_isletme_id");
            // ux_lokasyon_*_aktif kismi indekslerdir; EF tarafinda filtresiz
            // eslenemez, yalniz DDL'de kurulur. fk_lokasyon_depo ve
            // fk_lokasyon_musteri yalniz DDL'de: modul sinirini asmamak icin
            // EF tarafinda sahip modul entity'lerine iliski kurulmaz.
        });

        modelBuilder.Entity<StokHareket>(varlik =>
        {
            varlik.ToTable("stok_hareket", tablo =>
            {
                tablo.HasCheckConstraint("ck_hareket_id_v7", "uuid_extract_version(id) = 7");
                tablo.HasCheckConstraint(
                    "ck_hareket_turu",
                    $"char_length(btrim(hareket_turu, E' \t\n\r\f\v')) BETWEEN 1 AND {StokHareket.HareketTuruAzamiUzunlugu}");
                tablo.HasCheckConstraint("ck_hareket_miktar", "miktar > 0");
                tablo.HasCheckConstraint(
                    "ck_hareket_yon",
                    "kaynak_lokasyon_id IS NOT NULL OR hedef_lokasyon_id IS NOT NULL");
                tablo.HasCheckConstraint(
                    "ck_hareket_kaynak_durum",
                    "(kaynak_lokasyon_id IS NULL) = (kaynak_durumu IS NULL) AND " +
                    "(kaynak_durumu IS NULL OR kaynak_durumu IN ('Dolu', 'Bos'))");
                tablo.HasCheckConstraint(
                    "ck_hareket_hedef_durum",
                    "(hedef_lokasyon_id IS NULL) = (hedef_durumu IS NULL) AND " +
                    "(hedef_durumu IS NULL OR hedef_durumu IN ('Dolu', 'Bos'))");
                tablo.HasCheckConstraint(
                    "ck_hareket_iki_uclu",
                    "hareket_turu NOT IN ('DepodanAraca', 'AractanDepoya', " +
                    "'AractanMusteriyeTeslim', 'MusteridenBosAlim') OR " +
                    "(kaynak_lokasyon_id IS NOT NULL AND hedef_lokasyon_id IS NOT NULL)");
                tablo.HasCheckConstraint(
                    "ck_hareket_transfer_durum",
                    "hareket_turu NOT IN ('DepodanAraca', 'AractanDepoya') OR " +
                    "kaynak_durumu = hedef_durumu");
            });
            varlik.HasKey(hareket => hareket.Id).HasName("pk_stok_hareket");
            varlik.Property(hareket => hareket.Id).HasColumnName("id").ValueGeneratedNever();
            varlik.Property(hareket => hareket.IsletmeId).HasColumnName("isletme_id");
            varlik.Property(hareket => hareket.TupTuruId).HasColumnName("tup_turu_id");
            varlik.Property(hareket => hareket.HareketTuru)
                .HasColumnName("hareket_turu")
                .HasMaxLength(StokHareket.HareketTuruAzamiUzunlugu);
            varlik.Property(hareket => hareket.KaynakLokasyonId).HasColumnName("kaynak_lokasyon_id");
            varlik.Property(hareket => hareket.KaynakDurumu)
                .HasColumnName("kaynak_durumu")
                .HasMaxLength(10)
                .HasConversion<string>();
            varlik.Property(hareket => hareket.HedefLokasyonId).HasColumnName("hedef_lokasyon_id");
            varlik.Property(hareket => hareket.HedefDurumu)
                .HasColumnName("hedef_durumu")
                .HasMaxLength(10)
                .HasConversion<string>();
            varlik.Property(hareket => hareket.Miktar).HasColumnName("miktar");
            varlik.Property(hareket => hareket.HareketAnahtari)
                .HasColumnName("hareket_anahtari")
                .HasMaxLength(StokHareket.HareketAnahtariAzamiUzunlugu);
            varlik.Property(hareket => hareket.TersKayitId).HasColumnName("ters_kayit_id");
            varlik.Property(hareket => hareket.OlusturmaZamani).HasColumnName("olusturma_zamani");
            varlik.HasIndex(hareket => hareket.IsletmeId).HasDatabaseName("ix_hareket_isletme_id");
            // ux_hareket_anahtar, ux_hareket_ters_tek, append-only trigger
            // ve bilesik FK'ler yalniz DDL'de kurulur.
        });

        modelBuilder.Entity<StokBakiye>(varlik =>
        {
            varlik.ToTable("stok_bakiye", tablo =>
            {
                tablo.HasCheckConstraint("ck_bakiye_durum", "stok_durumu IN ('Dolu', 'Bos')");
                tablo.HasCheckConstraint("ck_bakiye_miktar", "miktar >= 0");
            });
            varlik.HasKey(bakiye => new
            {
                bakiye.IsletmeId,
                bakiye.LokasyonId,
                bakiye.TupTuruId,
                bakiye.StokDurumu,
            }).HasName("pk_stok_bakiye");
            varlik.Property(bakiye => bakiye.IsletmeId).HasColumnName("isletme_id");
            varlik.Property(bakiye => bakiye.LokasyonId).HasColumnName("lokasyon_id");
            varlik.Property(bakiye => bakiye.TupTuruId).HasColumnName("tup_turu_id");
            varlik.Property(bakiye => bakiye.StokDurumu)
                .HasColumnName("stok_durumu")
                .HasMaxLength(10)
                .HasConversion<string>();
            varlik.Property(bakiye => bakiye.Miktar).HasColumnName("miktar");
            varlik.Property(bakiye => bakiye.GuncellemeZamani).HasColumnName("guncelleme_zamani");
            // Projection salt-okunurdur; trigger'li yazi kanali EF
            // iliskisiyle modellenmez.
        });

        modelBuilder.Entity<StokSayim>(varlik =>
        {
            varlik.ToTable("stok_sayim", tablo =>
            {
                tablo.HasCheckConstraint("ck_sayim_id_v7", "uuid_extract_version(id) = 7");
                tablo.HasCheckConstraint(
                    "ck_sayim_durum",
                    "durum IN ('Acik', 'OnayBekliyor', 'Onaylandi', 'Uygulandi', 'Iptal')");
                tablo.HasCheckConstraint(
                    "ck_sayim_gerekce",
                    $"gerekce IS NULL OR char_length(btrim(gerekce, E' \t\n\r\f\v')) " +
                    $"BETWEEN 1 AND {StokSayim.GerekceAzamiUzunlugu}");
                tablo.HasCheckConstraint(
                    "ck_sayim_zamanlar",
                    "(durum <> 'Acik' OR (gonderme_zamani IS NULL AND onay_zamani IS NULL " +
                    "AND uygulama_zamani IS NULL AND iptal_zamani IS NULL)) AND " +
                    "(durum <> 'OnayBekliyor' OR (gonderme_zamani IS NOT NULL AND " +
                    "onay_zamani IS NULL AND uygulama_zamani IS NULL AND iptal_zamani IS NULL)) AND " +
                    "(durum <> 'Onaylandi' OR (gonderme_zamani IS NOT NULL AND " +
                    "onay_zamani IS NOT NULL AND uygulama_zamani IS NULL AND iptal_zamani IS NULL)) AND " +
                    "(durum <> 'Uygulandi' OR (gonderme_zamani IS NOT NULL AND " +
                    "uygulama_zamani IS NOT NULL AND iptal_zamani IS NULL)) AND " +
                    "(durum <> 'Iptal' OR (iptal_zamani IS NOT NULL AND uygulama_zamani IS NULL)) AND " +
                    "(gonderme_zamani IS NULL OR gonderme_zamani >= olusturma_zamani) AND " +
                    "(onay_zamani IS NULL OR gonderme_zamani IS NULL OR " +
                    "onay_zamani >= gonderme_zamani) AND " +
                    "(uygulama_zamani IS NULL OR gonderme_zamani IS NULL OR " +
                    "uygulama_zamani >= gonderme_zamani) AND " +
                    "(iptal_zamani IS NULL OR iptal_zamani >= olusturma_zamani)");
            });
            varlik.HasKey(sayim => sayim.Id).HasName("pk_stok_sayim");
            varlik.Property(sayim => sayim.Id).HasColumnName("id").ValueGeneratedNever();
            varlik.Property(sayim => sayim.IsletmeId).HasColumnName("isletme_id");
            varlik.Property(sayim => sayim.LokasyonId).HasColumnName("lokasyon_id");
            varlik.Property(sayim => sayim.Durum)
                .HasColumnName("durum")
                .HasMaxLength(12)
                .HasConversion<string>();
            varlik.Property(sayim => sayim.Gerekce)
                .HasColumnName("gerekce")
                .HasMaxLength(StokSayim.GerekceAzamiUzunlugu);
            varlik.Property(sayim => sayim.OlusturmaZamani).HasColumnName("olusturma_zamani");
            varlik.Property(sayim => sayim.GondermeZamani).HasColumnName("gonderme_zamani");
            varlik.Property(sayim => sayim.OnayZamani).HasColumnName("onay_zamani");
            varlik.Property(sayim => sayim.UygulamaZamani).HasColumnName("uygulama_zamani");
            varlik.Property(sayim => sayim.IptalZamani).HasColumnName("iptal_zamani");
            varlik.HasIndex(sayim => sayim.LokasyonId).HasDatabaseName("ix_sayim_lokasyon");
            varlik.HasMany(sayim => sayim.Kalemler)
                .WithOne()
                .HasForeignKey(kalem => kalem.SayimId)
                .OnDelete(DeleteBehavior.Restrict);
            varlik.Navigation(sayim => sayim.Kalemler)
                .UsePropertyAccessMode(PropertyAccessMode.Field);
            // ux_sayim_isletme_id, bilesik FK'ler ve kilit trigger'lari
            // yalniz DDL'de kurulur.
        });

        modelBuilder.Entity<StokSayimKalemi>(varlik =>
        {
            varlik.ToTable("stok_sayim_kalemi", tablo =>
            {
                tablo.HasCheckConstraint("ck_kalem_durum", "stok_durumu IN ('Dolu', 'Bos')");
                tablo.HasCheckConstraint("ck_kalem_sayilan", "sayilan_miktar >= 0");
                tablo.HasCheckConstraint("ck_kalem_sistem", "sistem_miktari >= 0");
                tablo.HasCheckConstraint(
                    "ck_kalem_fark", "fark = sayilan_miktar - sistem_miktari");
            });
            varlik.HasKey(kalem => new
            {
                kalem.SayimId,
                kalem.TupTuruId,
                kalem.StokDurumu,
            }).HasName("pk_sayim_kalemi");
            varlik.Property(kalem => kalem.SayimId).HasColumnName("sayim_id");
            varlik.Property(kalem => kalem.IsletmeId).HasColumnName("isletme_id");
            varlik.Property(kalem => kalem.TupTuruId).HasColumnName("tup_turu_id");
            varlik.Property(kalem => kalem.StokDurumu)
                .HasColumnName("stok_durumu")
                .HasMaxLength(10)
                .HasConversion<string>();
            varlik.Property(kalem => kalem.SayilanMiktar).HasColumnName("sayilan_miktar");
            varlik.Property(kalem => kalem.SistemMiktari).HasColumnName("sistem_miktari");
            varlik.Property(kalem => kalem.Fark).HasColumnName("fark");
        });

        modelBuilder.Entity<StokUyum>(varlik =>
        {
            varlik.ToTable("stok_uyum", tablo =>
            {
                tablo.HasCheckConstraint("ck_uyum_id_v7", "uuid_extract_version(id) = 7");
                tablo.HasCheckConstraint("ck_uyum_kalem", "kalem_sayisi >= 0");
                tablo.HasCheckConstraint(
                    "ck_uyum_drift_tutarli",
                    "drift_var = (kalem_sayisi > 0)");
                tablo.HasCheckConstraint(
                    "ck_uyum_onarim",
                    "onarildi = false OR drift_var");
            });
            varlik.HasKey(uyum => uyum.Id).HasName("pk_stok_uyum");
            varlik.Property(uyum => uyum.Id).HasColumnName("id").ValueGeneratedNever();
            varlik.Property(uyum => uyum.IsletmeId).HasColumnName("isletme_id");
            varlik.Property(uyum => uyum.DriftVar).HasColumnName("drift_var");
            varlik.Property(uyum => uyum.KalemSayisi).HasColumnName("kalem_sayisi");
            varlik.Property(uyum => uyum.Onarildi).HasColumnName("onarildi");
            varlik.Property(uyum => uyum.Detay).HasColumnName("detay").HasMaxLength(4000);
            varlik.Property(uyum => uyum.CalismaZamani).HasColumnName("calisma_zamani");
            // Append-only kisitlari ve isletme FK'si yalniz DDL'de kurulur.
        });
    }
}
