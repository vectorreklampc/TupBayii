using Microsoft.EntityFrameworkCore;
using TupBayiProje.Moduller.Delivery.Domain;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Delivery.Altyapi;

// SOT-DEL-001 tenant DB baglami (TBP-133). DogrulanmisTenantBaglami
// zorunludur — istemci beyani baglanti secimine girmez (ADR-015,
// INV-TEN-003). Tum tablolar tup semasindadir.
public sealed class DeliveryTenantVeritabaniBaglami : DbContext
{
    public const string Sema = "tup";

    public DeliveryTenantVeritabaniBaglami(
        DbContextOptions<DeliveryTenantVeritabaniBaglami> secenekler,
        DogrulanmisTenantBaglami tenantBaglami)
        : base(secenekler)
    {
        TenantBaglami = tenantBaglami ?? throw new ArgumentNullException(nameof(tenantBaglami));
    }

    public DogrulanmisTenantBaglami TenantBaglami { get; }

    public DbSet<Teslimat> Teslimatlar => Set<Teslimat>();

    public DbSet<TeslimatDenemesi> Denemeler => Set<TeslimatDenemesi>();

    public DbSet<RaporTeslimatGun> RaporTeslimatGunler => Set<RaporTeslimatGun>();

    public DbSet<RaporUyum> RaporUyumlar => Set<RaporUyum>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Sema);

        modelBuilder.Entity<Teslimat>(varlik =>
        {
            varlik.ToTable("teslimat", tablo =>
            {
                tablo.HasCheckConstraint(
                    "ck_teslimat_durum",
                    "durum IN ('Planlandi', 'Yuklendi', 'Yolda', 'TeslimEdildi', 'Basarisiz')");
                tablo.HasCheckConstraint(
                    "ck_teslimat_zamanlar",
                    "guncelleme_zamani >= olusturma_zamani AND " +
                    "(kapanis_zamani IS NULL OR kapanis_zamani >= olusturma_zamani) AND " +
                    "((durum IN ('Planlandi', 'Yuklendi', 'Yolda') AND kapanis_zamani IS NULL) OR " +
                    "(durum IN ('TeslimEdildi', 'Basarisiz') AND kapanis_zamani IS NOT NULL))");
            });
            varlik.HasKey(teslimat => teslimat.Id).HasName("pk_teslimat");
            varlik.Property(teslimat => teslimat.Id).HasColumnName("id").ValueGeneratedNever();
            varlik.Property(teslimat => teslimat.IsletmeId).HasColumnName("isletme_id");
            varlik.Property(teslimat => teslimat.SiparisId).HasColumnName("siparis_id");
            varlik.Property(teslimat => teslimat.GorevId).HasColumnName("gorev_id");
            varlik.Property(teslimat => teslimat.Durum)
                .HasColumnName("durum")
                .HasMaxLength(12)
                .HasConversion<string>();
            varlik.Property(teslimat => teslimat.OlusturmaZamani).HasColumnName("olusturma_zamani");
            varlik.Property(teslimat => teslimat.GuncellemeZamani).HasColumnName("guncelleme_zamani");
            varlik.Property(teslimat => teslimat.KapanisZamani).HasColumnName("kapanis_zamani");
            varlik.Property(teslimat => teslimat.IadeKapanisZamani)
                .HasColumnName("iade_kapanis_zamani");
            varlik.HasIndex(teslimat => teslimat.IsletmeId).HasDatabaseName("ix_teslimat_isletme_id");
            varlik.HasMany(teslimat => teslimat.Denemeler)
                .WithOne()
                .HasForeignKey(deneme => new { deneme.IsletmeId, deneme.TeslimatId })
                .HasPrincipalKey(teslimat => new { teslimat.IsletmeId, teslimat.Id })
                .OnDelete(DeleteBehavior.Restrict);
            varlik.Navigation(teslimat => teslimat.Denemeler)
                .UsePropertyAccessMode(PropertyAccessMode.Field);
            // ux_teslimat_isletme_id, ux_teslimat_siparis ve kilit/gecis
            // trigger'lari yalniz DDL'de kurulur.
        });

        modelBuilder.Entity<TeslimatDenemesi>(varlik =>
        {
            varlik.ToTable("teslimat_denemesi", tablo =>
            {
                tablo.HasCheckConstraint(
                    "ck_deneme_durum",
                    "durum IN ('Acik', 'Yolda', 'TeslimEdildi', 'Basarisiz', " +
                    "'IptalEdildi')");
                tablo.HasCheckConstraint(
                    "ck_deneme_zamanlar",
                    "guncelleme_zamani >= olusturma_zamani AND " +
                    "(kapanis_zamani IS NULL OR kapanis_zamani >= olusturma_zamani) AND " +
                    "((durum IN ('Acik', 'Yolda') AND kapanis_zamani IS NULL) OR " +
                    "(durum IN ('TeslimEdildi', 'Basarisiz', 'IptalEdildi') AND " +
                    "kapanis_zamani IS NOT NULL))");
            });
            varlik.HasKey(deneme => deneme.Id).HasName("pk_deneme");
            varlik.Property(deneme => deneme.Id).HasColumnName("id").ValueGeneratedNever();
            varlik.Property(deneme => deneme.IsletmeId).HasColumnName("isletme_id");
            varlik.Property(deneme => deneme.TeslimatId).HasColumnName("teslimat_id");
            varlik.Property(deneme => deneme.Sira).HasColumnName("sira");
            varlik.Property(deneme => deneme.Durum)
                .HasColumnName("durum")
                .HasMaxLength(12)
                .HasConversion<string>();
            varlik.Property(deneme => deneme.OlusturmaZamani).HasColumnName("olusturma_zamani");
            varlik.Property(deneme => deneme.GuncellemeZamani).HasColumnName("guncelleme_zamani");
            varlik.Property(deneme => deneme.KapanisZamani).HasColumnName("kapanis_zamani");
            varlik.Property(deneme => deneme.NedenKodu)
                .HasColumnName("neden_kodu")
                .HasMaxLength(32);
            varlik.Property(deneme => deneme.NotMetni)
                .HasColumnName("not_metni")
                .HasMaxLength(500);
            varlik.Property(deneme => deneme.AlinanBosAdet)
                .HasColumnName("alinan_bos_adet");
            varlik.HasIndex(deneme => new { deneme.IsletmeId, deneme.TeslimatId })
                .HasDatabaseName("ix_deneme_teslimat");
            // ux_deneme_isletme_id, ux_deneme_teslimat_sira,
            // ux_deneme_teslimat_aktif ve kilit/gecis trigger'lari yalniz
            // DDL'de kurulur.
        });

        modelBuilder.Entity<RaporTeslimatGun>(varlik =>
        {
            varlik.ToTable("rapor_teslimat_gun");
            varlik.HasKey(rapor => new { rapor.IsletmeId, rapor.IsGunu })
                .HasName("pk_rapor_teslimat_gun");
            varlik.Property(rapor => rapor.IsletmeId).HasColumnName("isletme_id");
            varlik.Property(rapor => rapor.IsGunu).HasColumnName("is_gunu");
            varlik.Property(rapor => rapor.TeslimEdilenAdet).HasColumnName("teslim_edilen_adet");
            varlik.Property(rapor => rapor.BasarisizAdet).HasColumnName("basarisiz_adet");
            varlik.Property(rapor => rapor.AlinanBosToplam).HasColumnName("alinan_bos_toplam");
            varlik.Property(rapor => rapor.MusteriYokAdet).HasColumnName("musteri_yok_adet");
            varlik.Property(rapor => rapor.AdresHataliAdet).HasColumnName("adres_hatali_adet");
            varlik.Property(rapor => rapor.OdemeReddiAdet).HasColumnName("odeme_reddi_adet");
            varlik.Property(rapor => rapor.DigerAdet).HasColumnName("diger_adet");
            varlik.Property(rapor => rapor.GuncellemeZamani).HasColumnName("guncelleme_zamani");
        });

        modelBuilder.Entity<RaporUyum>(varlik =>
        {
            varlik.ToTable("rapor_teslimat_uyum");
            varlik.HasKey(uyum => uyum.Id).HasName("pk_rapor_teslimat_uyum");
            varlik.Property(uyum => uyum.Id).HasColumnName("id").ValueGeneratedNever();
            varlik.Property(uyum => uyum.IsletmeId).HasColumnName("isletme_id");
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
