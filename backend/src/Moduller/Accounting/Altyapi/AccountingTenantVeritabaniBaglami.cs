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

    public DbSet<Kasa> Kasalar => Set<Kasa>();

    public DbSet<Vardiya> Vardiyalar => Set<Vardiya>();

    public DbSet<KasaHareket> KasaHareketler => Set<KasaHareket>();

    public DbSet<Tahsilat> Tahsilatlar => Set<Tahsilat>();

    public DbSet<Gider> Giderler => Set<Gider>();

    public DbSet<GunSonu> GunSonuler => Set<GunSonu>();

    public DbSet<RaporKasaGun> RaporKasaGunler => Set<RaporKasaGun>();

    public DbSet<RaporCariBakiye> RaporCariBakiyeler => Set<RaporCariBakiye>();

    public DbSet<RaporUyum> RaporUyumlar => Set<RaporUyum>();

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
                tablo.HasCheckConstraint("ck_kredi_vade", "vade_gunu IS NULL OR (vade_gunu >= 1 AND vade_gunu <= 3650)");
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

        modelBuilder.Entity<Kasa>(varlik =>
        {
            varlik.ToTable("kasa", tablo =>
            {
                tablo.HasCheckConstraint("ck_kasa_id_v7", "uuid_extract_version(id) = 7");
                tablo.HasCheckConstraint("ck_kasa_durum", "durum IN ('Aktif', 'Pasif')");
            });
            varlik.HasKey(kayit => kayit.Id).HasName("pk_kasa");

            varlik.Property(kayit => kayit.Id).HasColumnName("id");
            varlik.Property(kayit => kayit.IsletmeId).HasColumnName("isletme_id");
            varlik.Property(kayit => kayit.SubeId).HasColumnName("sube_id");
            varlik.Property(kayit => kayit.Ad).HasColumnName("ad").HasMaxLength(Kasa.AdAzamiUzunlugu);
            varlik.Property(kayit => kayit.Durum)
                .HasColumnName("durum")
                .HasConversion<string>()
                .HasMaxLength(8);
            varlik.Property(kayit => kayit.OlusturmaZamani).HasColumnName("olusturma_zamani");
            varlik.Property(kayit => kayit.GuncellemeZamani).HasColumnName("guncelleme_zamani");

            varlik.HasIndex(kayit => new { kayit.IsletmeId, kayit.Id })
                .IsUnique()
                .HasDatabaseName("ux_kasa_isletme_id");
            // ux_kasa_sube_ad ve FK'lar yalniz DDL'de.
        });

        modelBuilder.Entity<Vardiya>(varlik =>
        {
            varlik.ToTable("vardiya", tablo =>
            {
                tablo.HasCheckConstraint("ck_vardiya_id_v7", "uuid_extract_version(id) = 7");
                tablo.HasCheckConstraint("ck_vardiya_durum", "durum IN ('Acik', 'Kapali')");
                tablo.HasCheckConstraint("ck_vardiya_devir", "acilis_devir_tutari >= 0");
            });
            varlik.HasKey(kayit => kayit.Id).HasName("pk_vardiya");

            varlik.Property(kayit => kayit.Id).HasColumnName("id");
            varlik.Property(kayit => kayit.IsletmeId).HasColumnName("isletme_id");
            varlik.Property(kayit => kayit.KasaId).HasColumnName("kasa_id");
            varlik.Property(kayit => kayit.AcilisZamani).HasColumnName("acilis_zamani");
            varlik.Property(kayit => kayit.AcilisDevirTutari).HasColumnName("acilis_devir_tutari").HasColumnType("numeric(19,4)");
            varlik.Property(kayit => kayit.AcanKullaniciId).HasColumnName("acan_kullanici_id");
            varlik.Property(kayit => kayit.KapanisZamani).HasColumnName("kapanis_zamani");
            varlik.Property(kayit => kayit.KapatanKullaniciId).HasColumnName("kapatan_kullanici_id");
            varlik.Property(kayit => kayit.KapanisBeklenenTutari).HasColumnName("kapanis_beklenen_tutari").HasColumnType("numeric(19,4)");
            varlik.Property(kayit => kayit.Durum)
                .HasColumnName("durum")
                .HasConversion<string>()
                .HasMaxLength(8);
            varlik.Property(kayit => kayit.IdempotencyAnahtari)
                .HasColumnName("idempotency_key")
                .HasMaxLength(Vardiya.IdempotencyAnahtariAzamiUzunlugu)
                .IsRequired();

            varlik.HasIndex(kayit => new { kayit.IsletmeId, kayit.Id })
                .IsUnique()
                .HasDatabaseName("ux_vardiya_isletme_id");
            // ux_vardiya_kasa_acik ve ux_vardiya_idempotency yalniz DDL'de.
        });

        modelBuilder.Entity<KasaHareket>(varlik =>
        {
            varlik.ToTable("kasa_hareket", tablo =>
            {
                tablo.HasCheckConstraint("ck_kasahareket_id_v7", "uuid_extract_version(id) = 7");
                tablo.HasCheckConstraint("ck_kasahareket_yon", "yon IN ('Giris', 'Cikis')");
                tablo.HasCheckConstraint("ck_kasahareket_tutar", "tutar > 0");
                tablo.HasCheckConstraint(
                    "ck_kasahareket_odeme",
                    "odeme_turu IS NULL OR odeme_turu IN ('Nakit', 'Kart', 'Banka')");
            });
            varlik.HasKey(kayit => kayit.Id).HasName("pk_kasa_hareket");

            varlik.Property(kayit => kayit.Id).HasColumnName("id");
            varlik.Property(kayit => kayit.IsletmeId).HasColumnName("isletme_id");
            varlik.Property(kayit => kayit.KasaId).HasColumnName("kasa_id");
            varlik.Property(kayit => kayit.VardiyaId).HasColumnName("vardiya_id");
            varlik.Property(kayit => kayit.Yon)
                .HasColumnName("yon")
                .HasConversion<string>()
                .HasMaxLength(8);
            varlik.Property(kayit => kayit.Tutar).HasColumnName("tutar").HasColumnType("numeric(19,4)");
            varlik.Property(kayit => kayit.Turu)
                .HasColumnName("turu")
                .HasConversion<string>()
                .HasMaxLength(20);
            varlik.Property(kayit => kayit.OdemeTuru)
                .HasColumnName("odeme_turu")
                .HasMaxLength(8);
            varlik.Property(kayit => kayit.BelgeNo)
                .HasColumnName("belge_no")
                .HasMaxLength(KasaHareket.BelgeNoAzamiUzunlugu);
            varlik.Property(kayit => kayit.Aciklama)
                .HasColumnName("aciklama")
                .HasMaxLength(KasaHareket.AciklamaAzamiUzunlugu);
            varlik.Property(kayit => kayit.IdempotencyAnahtari)
                .HasColumnName("idempotency_key")
                .HasMaxLength(KasaHareket.IdempotencyAnahtariAzamiUzunlugu)
                .IsRequired();
            varlik.Property(kayit => kayit.TersKayitId).HasColumnName("ters_kayit_id");
            varlik.Property(kayit => kayit.IsGunu).HasColumnName("is_gunu");
            varlik.Property(kayit => kayit.KayitZamani).HasColumnName("kayit_zamani");

            varlik.Ignore(kayit => kayit.TersKayitMi);
            varlik.Ignore(kayit => kayit.NakitEtkili);
            varlik.HasIndex(kayit => new { kayit.IsletmeId, kayit.Id })
                .IsUnique()
                .HasDatabaseName("ux_kasahareket_isletme_id");
            // ux_kasahareket_idempotency, ux_kasahareket_ters_tek ve FK'lar
            // yalniz DDL'de; append-only kurali trigger'larla zorlanir.
        });

        modelBuilder.Entity<Tahsilat>(varlik =>
        {
            varlik.ToTable("tahsilat", tablo =>
            {
                tablo.HasCheckConstraint("ck_tahsilat_id_v7", "uuid_extract_version(id) = 7");
                tablo.HasCheckConstraint("ck_tahsilat_tutar", "tutar > 0");
                tablo.HasCheckConstraint(
                    "ck_tahsilat_odeme", "odeme_turu IN ('Nakit', 'Kart', 'Banka')");
                tablo.HasCheckConstraint(
                    "ck_tahsilat_durum", "durum IN ('Tamamlandi', 'IptalEdildi')");
            });
            varlik.HasKey(kayit => kayit.Id).HasName("pk_tahsilat");

            varlik.Property(kayit => kayit.Id).HasColumnName("id");
            varlik.Property(kayit => kayit.IsletmeId).HasColumnName("isletme_id");
            varlik.Property(kayit => kayit.MusteriId).HasColumnName("musteri_id");
            varlik.Property(kayit => kayit.KasaId).HasColumnName("kasa_id");
            varlik.Property(kayit => kayit.VardiyaId).HasColumnName("vardiya_id");
            varlik.Property(kayit => kayit.Tutar).HasColumnName("tutar").HasColumnType("numeric(19,4)");
            varlik.Property(kayit => kayit.OdemeTuru)
                .HasColumnName("odeme_turu")
                .HasConversion<string>()
                .HasMaxLength(8);
            varlik.Property(kayit => kayit.BelgeNo)
                .HasColumnName("belge_no")
                .HasMaxLength(32);
            varlik.Property(kayit => kayit.Durum)
                .HasColumnName("durum")
                .HasConversion<string>()
                .HasMaxLength(12);
            varlik.Property(kayit => kayit.IdempotencyAnahtari)
                .HasColumnName("idempotency_key")
                .HasMaxLength(64)
                .IsRequired();
            varlik.Property(kayit => kayit.KaydedenKullaniciId).HasColumnName("kaydeden_kullanici_id");
            varlik.Property(kayit => kayit.KayitZamani).HasColumnName("kayit_zamani");
            varlik.Property(kayit => kayit.IsGunu).HasColumnName("is_gunu");
            varlik.Property(kayit => kayit.IptalZamani).HasColumnName("iptal_zamani");
            varlik.Property(kayit => kayit.IptalEdenKullaniciId).HasColumnName("iptal_eden_kullanici_id");

            varlik.HasIndex(kayit => new { kayit.IsletmeId, kayit.Id })
                .IsUnique()
                .HasDatabaseName("ux_tahsilat_isletme_id");
            // ux_tahsilat_idempotency, ix_* ve FK'lar yalniz DDL'de; kilit
            // kurali tahsilat_kilit_engelle trigger'iyla zorlanir.
        });

        modelBuilder.Entity<Gider>(varlik =>
        {
            varlik.ToTable("gider", tablo =>
            {
                tablo.HasCheckConstraint("ck_gider_id_v7", "uuid_extract_version(id) = 7");
                tablo.HasCheckConstraint("ck_gider_tutar", "tutar > 0");
                tablo.HasCheckConstraint(
                    "ck_gider_tur",
                    "turu IN ('Personel', 'Yakit', 'Bakim', 'Kira', 'VergiResmi', 'Nakliye', 'Diger')");
                tablo.HasCheckConstraint(
                    "ck_gider_aciklama", "turu <> 'Diger' OR aciklama IS NOT NULL");
                tablo.HasCheckConstraint(
                    "ck_gider_durum", "durum IN ('Kaydedildi', 'IptalEdildi')");
            });
            varlik.HasKey(kayit => kayit.Id).HasName("pk_gider");

            varlik.Property(kayit => kayit.Id).HasColumnName("id");
            varlik.Property(kayit => kayit.IsletmeId).HasColumnName("isletme_id");
            varlik.Property(kayit => kayit.KasaId).HasColumnName("kasa_id");
            varlik.Property(kayit => kayit.VardiyaId).HasColumnName("vardiya_id");
            varlik.Property(kayit => kayit.Turu)
                .HasColumnName("turu")
                .HasConversion<string>()
                .HasMaxLength(12);
            varlik.Property(kayit => kayit.Tutar).HasColumnName("tutar").HasColumnType("numeric(19,4)");
            varlik.Property(kayit => kayit.Aciklama)
                .HasColumnName("aciklama")
                .HasMaxLength(200);
            varlik.Property(kayit => kayit.Durum)
                .HasColumnName("durum")
                .HasConversion<string>()
                .HasMaxLength(12);
            varlik.Property(kayit => kayit.IdempotencyAnahtari)
                .HasColumnName("idempotency_key")
                .HasMaxLength(64)
                .IsRequired();
            varlik.Property(kayit => kayit.KaydedenKullaniciId).HasColumnName("kaydeden_kullanici_id");
            varlik.Property(kayit => kayit.KayitZamani).HasColumnName("kayit_zamani");
            varlik.Property(kayit => kayit.IsGunu).HasColumnName("is_gunu");
            varlik.Property(kayit => kayit.IptalZamani).HasColumnName("iptal_zamani");
            varlik.Property(kayit => kayit.IptalEdenKullaniciId).HasColumnName("iptal_eden_kullanici_id");

            varlik.HasIndex(kayit => new { kayit.IsletmeId, kayit.Id })
                .IsUnique()
                .HasDatabaseName("ux_gider_isletme_id");
            // ux_gider_idempotency, ix_* ve FK'lar yalniz DDL'de; kilit
            // kurali gider_kilit_engelle trigger'iyla zorlanir.
        });

        modelBuilder.Entity<GunSonu>(varlik =>
        {
            varlik.ToTable("gun_sonu", tablo =>
            {
                tablo.HasCheckConstraint(
                    "ck_gunsonu_durum", "durum IN ('Acik', 'FarkOnayiBekliyor', 'Kapali')");
                tablo.HasCheckConstraint("ck_gunsonu_sayilan", "sayilan_tutar >= 0");
            });
            varlik.HasKey(kayit => kayit.Id).HasName("pk_gun_sonu");

            varlik.Property(kayit => kayit.Id).HasColumnName("id");
            varlik.Property(kayit => kayit.IsletmeId).HasColumnName("isletme_id");
            varlik.Property(kayit => kayit.KasaId).HasColumnName("kasa_id");
            varlik.Property(kayit => kayit.IsGunu).HasColumnName("is_gunu");
            varlik.Property(kayit => kayit.SayilanTutar).HasColumnName("sayilan_tutar").HasColumnType("numeric(14,2)");
            varlik.Property(kayit => kayit.BeklenenTutar).HasColumnName("beklenen_tutar").HasColumnType("numeric(14,2)");
            varlik.Property(kayit => kayit.Fark).HasColumnName("fark").HasColumnType("numeric(14,2)");
            varlik.Property(kayit => kayit.Durum)
                .HasColumnName("durum")
                .HasConversion<string>()
                .HasMaxLength(24);
            varlik.Property(kayit => kayit.SayimYapanKullaniciId).HasColumnName("sayim_yapan_kullanici_id");
            varlik.Property(kayit => kayit.FarkOnayKullaniciId).HasColumnName("fark_onay_kullanici_id");
            varlik.Property(kayit => kayit.FarkOnayZamani).HasColumnName("fark_onay_zamani");
            varlik.Property(kayit => kayit.OlusturmaZamani).HasColumnName("olusturma_zamani");

            // ux_gunsonu_kasa_gun ve FK'lar yalniz DDL'de; tek yonlu
            // gecis ve write-once kurali gunsonu_kilit_engelle
            // trigger'iyla zorlanir.
        });

        modelBuilder.Entity<RaporKasaGun>(varlik =>
        {
            varlik.ToTable("rapor_kasa_gun");
            varlik.HasKey(kayit => new
            {
                kayit.IsletmeId,
                kayit.KasaId,
                kayit.IsGunu,
            }).HasName("pk_rapor_kasa_gun");
            varlik.Property(kayit => kayit.IsletmeId).HasColumnName("isletme_id");
            varlik.Property(kayit => kayit.KasaId).HasColumnName("kasa_id");
            varlik.Property(kayit => kayit.IsGunu).HasColumnName("is_gunu");
            varlik.Property(kayit => kayit.NakitGiris).HasColumnName("nakit_giris").HasColumnType("numeric(19,4)");
            varlik.Property(kayit => kayit.NakitCikis).HasColumnName("nakit_cikis").HasColumnType("numeric(19,4)");
            varlik.Property(kayit => kayit.KartToplam).HasColumnName("kart_toplam").HasColumnType("numeric(19,4)");
            varlik.Property(kayit => kayit.BankaToplam).HasColumnName("banka_toplam").HasColumnType("numeric(19,4)");
            varlik.Property(kayit => kayit.SayimFarki).HasColumnName("sayim_farki").HasColumnType("numeric(19,4)");
            varlik.Property(kayit => kayit.SatirSayisi).HasColumnName("satir_sayisi");
            varlik.Property(kayit => kayit.GunDurum).HasColumnName("gun_durum").HasMaxLength(24);
            varlik.Property(kayit => kayit.SayilanTutar).HasColumnName("sayilan_tutar").HasColumnType("numeric(14,2)");
            varlik.Property(kayit => kayit.BeklenenTutar).HasColumnName("beklenen_tutar").HasColumnType("numeric(14,2)");
            varlik.Property(kayit => kayit.Fark).HasColumnName("fark").HasColumnType("numeric(14,2)");
            varlik.Property(kayit => kayit.GuncellemeZamani).HasColumnName("guncelleme_zamani");
            // Projection salt-okunurdur; trigger'li yazi kanali EF
            // iliskisiyle modellenmez.
        });

        modelBuilder.Entity<RaporCariBakiye>(varlik =>
        {
            varlik.ToTable("rapor_cari_bakiye");
            varlik.HasKey(kayit => new
            {
                kayit.IsletmeId,
                kayit.MusteriId,
            }).HasName("pk_rapor_cari_bakiye");
            varlik.Property(kayit => kayit.IsletmeId).HasColumnName("isletme_id");
            varlik.Property(kayit => kayit.MusteriId).HasColumnName("musteri_id");
            varlik.Property(kayit => kayit.BorcToplam).HasColumnName("borc_toplam").HasColumnType("numeric(19,4)");
            varlik.Property(kayit => kayit.AlacakToplam).HasColumnName("alacak_toplam").HasColumnType("numeric(19,4)");
            varlik.Property(kayit => kayit.SatirSayisi).HasColumnName("satir_sayisi");
            varlik.Property(kayit => kayit.SonKayitZamani).HasColumnName("son_kayit_zamani");
            varlik.Ignore(kayit => kayit.NetBakiye);
        });

        modelBuilder.Entity<RaporUyum>(varlik =>
        {
            varlik.ToTable("rapor_uyum", tablo =>
            {
                tablo.HasCheckConstraint("ck_ru_kaynak", "kaynak IN ('kasa_gun', 'cari_bakiye')");
                tablo.HasCheckConstraint("ck_ru_kalem", "kalem_sayisi >= 0");
                tablo.HasCheckConstraint("ck_ru_drift_tutarli", "drift_var = (kalem_sayisi > 0)");
                tablo.HasCheckConstraint("ck_ru_onarim", "onarildi = false OR drift_var");
            });
            varlik.HasKey(uyum => uyum.Id).HasName("pk_rapor_uyum");
            varlik.Property(uyum => uyum.Id).HasColumnName("id").ValueGeneratedNever();
            varlik.Property(uyum => uyum.IsletmeId).HasColumnName("isletme_id");
            varlik.Property(uyum => uyum.Kaynak).HasColumnName("kaynak").HasMaxLength(16);
            varlik.Property(uyum => uyum.DriftVar).HasColumnName("drift_var");
            varlik.Property(uyum => uyum.KalemSayisi).HasColumnName("kalem_sayisi");
            varlik.Property(uyum => uyum.Onarildi).HasColumnName("onarildi");
            varlik.Property(uyum => uyum.Detay).HasColumnName("detay").HasMaxLength(4000);
            varlik.Property(uyum => uyum.CalismaZamani).HasColumnName("calisma_zamani");
            // Append-only kisitlari ve isletme FK'si yalniz DDL'de kurulur.
        });
    }
}
