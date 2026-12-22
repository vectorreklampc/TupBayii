using Microsoft.EntityFrameworkCore;
using TupBayiProje.Moduller.Sales.Domain;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Sales.Altyapi;

// SOT-SAL-001 tenant DB baglami (TBP-119). DogrulanmisTenantBaglami
// zorunludur — istemci beyani baglanti secimine girmez (ADR-015,
// INV-TEN-003). Tum tablolar tup semasindadir. musteri/tup_turu/ters
// referanslari sahip modul tablolarina fiziksel FK tasir; Sales onlari
// yalniz okur.
public sealed class SalesTenantVeritabaniBaglami : DbContext
{
    public const string Sema = "tup";

    public SalesTenantVeritabaniBaglami(
        DbContextOptions<SalesTenantVeritabaniBaglami> secenekler,
        DogrulanmisTenantBaglami tenantBaglami)
        : base(secenekler)
    {
        TenantBaglami = tenantBaglami ?? throw new ArgumentNullException(nameof(tenantBaglami));
    }

    public DogrulanmisTenantBaglami TenantBaglami { get; }

    public DbSet<Satis> Satislar => Set<Satis>();

    public DbSet<SatisKalemi> SatisKalemleri => Set<SatisKalemi>();

    public DbSet<SatisOdeme> SatisOdemeleri => Set<SatisOdeme>();

    public DbSet<RaporSatisGun> RaporSatisGunler => Set<RaporSatisGun>();

    public DbSet<RaporUyum> RaporUyumlar => Set<RaporUyum>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Sema);

        modelBuilder.Entity<Satis>(varlik =>
        {
            varlik.ToTable("satis", tablo =>
            {
                tablo.HasCheckConstraint("ck_satis_id_v7", "uuid_extract_version(id) = 7");
                tablo.HasCheckConstraint(
                    "ck_satis_durum",
                    "durum IN ('Taslak', 'Tamamlandi', 'Iptal', 'Ters')");
                tablo.HasCheckConstraint("ck_satis_toplam", "genel_toplam >= 0");
                tablo.HasCheckConstraint("ck_satis_indirim_tutar", "indirim_tutari >= 0");
                tablo.HasCheckConstraint(
                    "ck_satis_indirim_gerekce",
                    "(indirim_tutari = 0 AND indirim_gerekcesi IS NULL) OR " +
                    "(indirim_tutari > 0 AND indirim_gerekcesi IS NOT NULL)");
                tablo.HasCheckConstraint(
                    "ck_satis_idempotency",
                    $"char_length(btrim(idempotency_key, E' \t\n\r\f\v')) " +
                    $"BETWEEN 1 AND {Satis.IdempotencyAnahtariAzamiUzunlugu}");
                tablo.HasCheckConstraint(
                    "ck_satis_zamanlar",
                    "(durum <> 'Taslak' OR (belge_no IS NULL AND tamamlanma_zamani IS NULL AND " +
                    "iptal_zamani IS NULL AND ters_zamani IS NULL AND ters_satis_id IS NULL)) AND " +
                    "(durum <> 'Tamamlandi' OR (belge_no IS NOT NULL AND tamamlanma_zamani IS NOT NULL AND " +
                    "iptal_zamani IS NULL AND ters_zamani IS NULL)) AND " +
                    "(durum <> 'Iptal' OR iptal_zamani IS NOT NULL) AND " +
                    "(durum <> 'Ters' OR (ters_zamani IS NOT NULL AND ters_satis_id IS NOT NULL)) AND " +
                    "(tamamlanma_zamani IS NULL OR tamamlanma_zamani >= olusturma_zamani) AND " +
                    "(iptal_zamani IS NULL OR iptal_zamani >= olusturma_zamani) AND " +
                    "(ters_zamani IS NULL OR ters_zamani >= tamamlanma_zamani)");
            });
            varlik.HasKey(satis => satis.Id).HasName("pk_satis");
            varlik.Property(satis => satis.Id).HasColumnName("id").ValueGeneratedNever();
            varlik.Property(satis => satis.IsletmeId).HasColumnName("isletme_id");
            varlik.Property(satis => satis.MusteriId).HasColumnName("musteri_id");
            varlik.Property(satis => satis.BelgeNo)
                .HasColumnName("belge_no")
                .HasMaxLength(Satis.BelgeNoAzamiUzunlugu);
            varlik.Property(satis => satis.Durum)
                .HasColumnName("durum")
                .HasMaxLength(12)
                .HasConversion<string>();
            varlik.Property(satis => satis.GenelToplam)
                .HasColumnName("genel_toplam")
                .HasColumnType("numeric(19,4)");
            varlik.Property(satis => satis.IndirimTutari)
                .HasColumnName("indirim_tutari")
                .HasColumnType("numeric(19,4)");
            varlik.Property(satis => satis.IndirimGerekcesi)
                .HasColumnName("indirim_gerekcesi")
                .HasMaxLength(Satis.IndirimGerekcesiAzamiUzunlugu);
            varlik.Property(satis => satis.FiyatOnayKullaniciId)
                .HasColumnName("fiyat_onay_kullanici_id");
            varlik.Property(satis => satis.IdempotencyAnahtari)
                .HasColumnName("idempotency_key")
                .HasMaxLength(Satis.IdempotencyAnahtariAzamiUzunlugu)
                .IsRequired();
            varlik.Property(satis => satis.IstekOzeti)
                .HasColumnName("istek_ozeti")
                .HasMaxLength(Satis.IstekOzetiAzamiUzunlugu)
                .IsRequired();
            varlik.Property(satis => satis.TersSatisId).HasColumnName("ters_satis_id");
            varlik.Property(satis => satis.OlusturmaZamani).HasColumnName("olusturma_zamani");
            varlik.Property(satis => satis.TamamlanmaZamani).HasColumnName("tamamlanma_zamani");
            varlik.Property(satis => satis.IptalZamani).HasColumnName("iptal_zamani");
            varlik.Property(satis => satis.TersZamani).HasColumnName("ters_zamani");
            varlik.HasIndex(satis => satis.IsletmeId).HasDatabaseName("ix_satis_isletme_id");
            varlik.HasMany(satis => satis.Kalemler)
                .WithOne()
                .HasForeignKey(kalem => kalem.SatisId)
                .OnDelete(DeleteBehavior.Restrict);
            varlik.Navigation(satis => satis.Kalemler)
                .UsePropertyAccessMode(PropertyAccessMode.Field);
            varlik.HasMany(satis => satis.Odemeler)
                .WithOne()
                .HasForeignKey(odeme => odeme.SatisId)
                .OnDelete(DeleteBehavior.Restrict);
            varlik.Navigation(satis => satis.Odemeler)
                .UsePropertyAccessMode(PropertyAccessMode.Field);
            // ux_satis_isletme_id, ux_satis_idempotency, ux_satis_belge_no,
            // ux_satis_ters_tek, bilesik FK'ler ve kilit/gecis trigger'lari
            // yalniz DDL'de kurulur.
        });

        modelBuilder.Entity<SatisKalemi>(varlik =>
        {
            varlik.ToTable("satis_kalemi", tablo =>
            {
                tablo.HasCheckConstraint("ck_skalem_miktar", "miktar > 0");
                tablo.HasCheckConstraint("ck_skalem_bos_iade", "bos_iade_miktari >= 0");
                tablo.HasCheckConstraint("ck_skalem_birim_fiyat", "birim_fiyat >= 0");
                tablo.HasCheckConstraint("ck_skalem_sira", "sira >= 1");
                tablo.HasCheckConstraint("ck_skalem_tutar", "tutar = miktar * birim_fiyat");
                tablo.HasCheckConstraint(
                    "ck_skalem_bos_sinir", "bos_iade_miktari <= miktar");
                tablo.HasCheckConstraint(
                    "ck_skalem_depozito_birim", "depozito_birim_tutari >= 0");
                tablo.HasCheckConstraint(
                    "ck_skalem_depozito_tutar",
                    "depozito_tutari = (miktar - bos_iade_miktari) * depozito_birim_tutari");
                tablo.HasCheckConstraint(
                    "ck_skalem_liste_fiyat",
                    "liste_birim_fiyat IS NULL OR liste_birim_fiyat >= 0");
            });
            varlik.HasKey(kalem => new { kalem.SatisId, kalem.Sira }).HasName("pk_satis_kalemi");
            varlik.Property(kalem => kalem.SatisId).HasColumnName("satis_id");
            varlik.Property(kalem => kalem.Sira).HasColumnName("sira");
            varlik.Property(kalem => kalem.IsletmeId).HasColumnName("isletme_id");
            varlik.Property(kalem => kalem.TupTuruId).HasColumnName("tup_turu_id");
            varlik.Property(kalem => kalem.Miktar).HasColumnName("miktar");
            varlik.Property(kalem => kalem.BosIadeMiktari).HasColumnName("bos_iade_miktari");
            varlik.Property(kalem => kalem.BirimFiyat)
                .HasColumnName("birim_fiyat")
                .HasColumnType("numeric(19,4)");
            varlik.Property(kalem => kalem.ListeBirimFiyati)
                .HasColumnName("liste_birim_fiyat")
                .HasColumnType("numeric(19,4)");
            varlik.Property(kalem => kalem.Tutar)
                .HasColumnName("tutar")
                .HasColumnType("numeric(19,4)");
            varlik.Property(kalem => kalem.DepozitoBirimTutari)
                .HasColumnName("depozito_birim_tutari")
                .HasColumnType("numeric(19,4)");
            varlik.Property(kalem => kalem.DepozitoTutari)
                .HasColumnName("depozito_tutari")
                .HasColumnType("numeric(19,4)");
            varlik.Property(kalem => kalem.IadeTupTuruId).HasColumnName("iade_tup_turu_id");
            varlik.Property(kalem => kalem.IadeMarka).HasColumnName("iade_marka").HasMaxLength(60);
            varlik.Property(kalem => kalem.IadeKapasiteKg)
                .HasColumnName("iade_kapasite_kg")
                .HasColumnType("numeric(6,2)");
            varlik.Property(kalem => kalem.DegisimSonucu)
                .HasColumnName("degisim_sonucu")
                .HasMaxLength(14)
                .HasConversion<string>();
        });

        modelBuilder.Entity<SatisOdeme>(varlik =>
        {
            varlik.ToTable("satis_odeme", tablo =>
            {
                tablo.HasCheckConstraint("ck_sodeme_sira", "sira >= 1");
                tablo.HasCheckConstraint("ck_sodeme_tutar", "tutar > 0");
                tablo.HasCheckConstraint(
                    "ck_sodeme_turu",
                    "odeme_turu IN ('Nakit', 'Kart', 'Banka', 'Cari')");
            });
            varlik.HasKey(odeme => new { odeme.SatisId, odeme.Sira }).HasName("pk_satis_odeme");
            varlik.Property(odeme => odeme.SatisId).HasColumnName("satis_id");
            varlik.Property(odeme => odeme.Sira).HasColumnName("sira");
            varlik.Property(odeme => odeme.IsletmeId).HasColumnName("isletme_id");
            varlik.Property(odeme => odeme.Turu)
                .HasColumnName("odeme_turu")
                .HasMaxLength(10)
                .HasConversion<string>();
            varlik.Property(odeme => odeme.Tutar)
                .HasColumnName("tutar")
                .HasColumnType("numeric(19,4)");
        });

        modelBuilder.Entity<RaporSatisGun>(varlik =>
        {
            varlik.ToTable("rapor_satis_gun");
            varlik.HasKey(rapor => new { rapor.IsletmeId, rapor.IsGunu })
                .HasName("pk_rapor_satis_gun");
            varlik.Property(rapor => rapor.IsletmeId).HasColumnName("isletme_id");
            varlik.Property(rapor => rapor.IsGunu).HasColumnName("is_gunu");
            varlik.Property(rapor => rapor.TamamlananAdet).HasColumnName("tamamlanan_adet");
            varlik.Property(rapor => rapor.TamamlananTutar)
                .HasColumnName("tamamlanan_tutar")
                .HasColumnType("numeric(19,4)");
            varlik.Property(rapor => rapor.NakitTutar)
                .HasColumnName("nakit_tutar")
                .HasColumnType("numeric(19,4)");
            varlik.Property(rapor => rapor.KartTutar)
                .HasColumnName("kart_tutar")
                .HasColumnType("numeric(19,4)");
            varlik.Property(rapor => rapor.BankaTutar)
                .HasColumnName("banka_tutar")
                .HasColumnType("numeric(19,4)");
            varlik.Property(rapor => rapor.CariTutar)
                .HasColumnName("cari_tutar")
                .HasColumnType("numeric(19,4)");
            varlik.Property(rapor => rapor.IptalAdet).HasColumnName("iptal_adet");
            varlik.Property(rapor => rapor.IptalTutar)
                .HasColumnName("iptal_tutar")
                .HasColumnType("numeric(19,4)");
            varlik.Property(rapor => rapor.TersAdet).HasColumnName("ters_adet");
            varlik.Property(rapor => rapor.TersTutar)
                .HasColumnName("ters_tutar")
                .HasColumnType("numeric(19,4)");
            varlik.Property(rapor => rapor.GuncellemeZamani).HasColumnName("guncelleme_zamani");
        });

        modelBuilder.Entity<RaporUyum>(varlik =>
        {
            varlik.ToTable("rapor_satis_uyum");
            varlik.HasKey(uyum => uyum.Id).HasName("pk_rapor_satis_uyum");
            varlik.Property(uyum => uyum.Id).HasColumnName("id").ValueGeneratedNever();
            varlik.Property(uyum => uyum.IsletmeId).HasColumnName("isletme_id");
            varlik.Property(uyum => uyum.Kaynak)
                .HasColumnName("kaynak")
                .HasMaxLength(16);
            varlik.Property(uyum => uyum.DriftVar).HasColumnName("drift_var");
            varlik.Property(uyum => uyum.KalemSayisi).HasColumnName("kalem_sayisi");
            varlik.Property(uyum => uyum.Onarildi).HasColumnName("onarildi");
            varlik.Property(uyum => uyum.Detay)
                .HasColumnName("detay")
                .HasMaxLength(4000);
            varlik.Property(uyum => uyum.CalismaZamani).HasColumnName("calisma_zamani");
        });
    }
}
