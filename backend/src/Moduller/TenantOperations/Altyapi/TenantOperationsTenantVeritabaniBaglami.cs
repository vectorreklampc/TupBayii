using Microsoft.EntityFrameworkCore;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;
using TupBayiProje.Moduller.TenantOperations.Domain;

namespace TupBayiProje.Moduller.TenantOperations.Altyapi;

// SOT-OPS-001..004 tenant DB baglami (TBP-86). DogrulanmisTenantBaglami zorunludur:
// baglam TenantBaglantiCozucusu'nun kiraladigi baglantiya kurulur ve istemci beyani
// baglanti secimine girmez (ADR-015, INV-TEN-003). Tum tablolar tup semasindadir.
public sealed class TenantOperationsTenantVeritabaniBaglami : DbContext
{
    public const string Sema = "tup";

    public TenantOperationsTenantVeritabaniBaglami(
        DbContextOptions<TenantOperationsTenantVeritabaniBaglami> secenekler,
        DogrulanmisTenantBaglami tenantBaglami)
        : base(secenekler)
    {
        TenantBaglami = tenantBaglami ?? throw new ArgumentNullException(nameof(tenantBaglami));
    }

    public DogrulanmisTenantBaglami TenantBaglami { get; }

    public DbSet<Isletme> Isletmeler => Set<Isletme>();

    public DbSet<Sube> Subeler => Set<Sube>();

    public DbSet<Depo> Depolar => Set<Depo>();

    public DbSet<KullaniciSubeAtamasi> KullaniciSubeAtamalari => Set<KullaniciSubeAtamasi>();

    public DbSet<Urun> Urunler => Set<Urun>();

    public DbSet<IsletmeOperasyonAyarlari> IsletmeOperasyonAyarlari => Set<IsletmeOperasyonAyarlari>();

    public DbSet<BelgeNumaraSayaci> BelgeNumaraSayaclari => Set<BelgeNumaraSayaci>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Sema);

        modelBuilder.Entity<Isletme>(varlik =>
        {
            varlik.ToTable("isletme", tablo =>
            {
                tablo.HasCheckConstraint("ck_isletme_id_v7", "uuid_extract_version(id) = 7");
                tablo.HasCheckConstraint(
                    "ck_isletme_unvan",
                    $"char_length(btrim(unvan, E' \t\n\r\f\v')) BETWEEN 1 AND {Isletme.UnvanAzamiUzunlugu}");
            });
            varlik.HasKey(isletme => isletme.Id).HasName("pk_isletme");
            varlik.Property(isletme => isletme.Id).HasColumnName("id").ValueGeneratedNever();
            varlik.Property(isletme => isletme.Unvan)
                .HasColumnName("unvan")
                .HasMaxLength(Isletme.UnvanAzamiUzunlugu);
            varlik.Property(isletme => isletme.VergiNumarasi)
                .HasColumnName("vergi_numarasi")
                .HasMaxLength(Isletme.VergiNumarasiAzamiUzunlugu);
            varlik.Property(isletme => isletme.OlusturmaZamani).HasColumnName("olusturma_zamani");
            varlik.Property(isletme => isletme.GuncellemeZamani).HasColumnName("guncelleme_zamani");
        });

        modelBuilder.Entity<Sube>(varlik =>
        {
            varlik.ToTable("sube", tablo =>
            {
                tablo.HasCheckConstraint("ck_sube_id_v7", "uuid_extract_version(id) = 7");
                tablo.HasCheckConstraint(
                    "ck_sube_ad",
                    $"char_length(btrim(ad, E' \t\n\r\f\v')) BETWEEN 1 AND {Sube.AdAzamiUzunlugu}");
                tablo.HasCheckConstraint(
                    "ck_sube_pasif",
                    "pasiflestirme_zamani IS NULL OR pasiflestirme_zamani >= olusturma_zamani");
            });
            varlik.HasKey(sube => sube.Id).HasName("pk_sube");
            varlik.Property(sube => sube.Id).HasColumnName("id").ValueGeneratedNever();
            varlik.Property(sube => sube.IsletmeId).HasColumnName("isletme_id");
            varlik.Property(sube => sube.Ad).HasColumnName("ad").HasMaxLength(Sube.AdAzamiUzunlugu);
            varlik.Property(sube => sube.OlusturmaZamani).HasColumnName("olusturma_zamani");
            varlik.Property(sube => sube.GuncellemeZamani).HasColumnName("guncelleme_zamani");
            varlik.Property(sube => sube.PasiflestirmeZamani).HasColumnName("pasiflestirme_zamani");
            // Fiziksel FK yok: ayni tenant DB icinde de kayit silinmez; isletme_id yalniz kimlik tasir.
            varlik.HasIndex(sube => new { sube.IsletmeId, sube.Ad })
                .IsUnique()
                .HasDatabaseName("ux_sube_isletme_ad");
            varlik.HasIndex(sube => sube.IsletmeId).HasDatabaseName("ix_sube_isletme_id");
            // Ayni tenant DB icindeki FK'ler TBP-87'de eklendi (fk_sube_isletme); iliski
            // EF'e de beyan edilir ki ekleme sirasi fiziksel butunlugu korur.
            varlik.HasOne<Isletme>()
                .WithMany()
                .HasForeignKey(sube => sube.IsletmeId)
                .HasConstraintName("fk_sube_isletme")
                .OnDelete(DeleteBehavior.Restrict);
            // Bilesik FK hedefi: depo (isletme_id, sube_id) -> sube (isletme_id, id).
            varlik.HasAlternateKey(sube => new { sube.IsletmeId, sube.Id })
                .HasName("ux_sube_isletme_id");
        });

        modelBuilder.Entity<Depo>(varlik =>
        {
            varlik.ToTable("depo", tablo =>
            {
                tablo.HasCheckConstraint("ck_depo_id_v7", "uuid_extract_version(id) = 7");
                tablo.HasCheckConstraint(
                    "ck_depo_ad",
                    $"char_length(btrim(ad, E' \t\n\r\f\v')) BETWEEN 1 AND {Depo.AdAzamiUzunlugu}");
                // TBP-87 / SOT-OPS-002: tur kolonu kapali kume zorlar; gecersiz enum
                // adi DB'de de tutunamaz (TenantProvisioningIsi.Durum ile ayni kalip).
                tablo.HasCheckConstraint(
                    "ck_depo_turu",
                    "turu IN ('AnaDepo', 'SubeDepo', 'AracDepo')");
                // SubeDepo sube_id zorunlu; diger turlerde null.
                tablo.HasCheckConstraint(
                    "ck_depo_sube_turu",
                    "(turu = 'SubeDepo') = (sube_id IS NOT NULL)");
                tablo.HasCheckConstraint(
                    "ck_depo_pasif",
                    "pasiflestirme_zamani IS NULL OR pasiflestirme_zamani >= olusturma_zamani");
            });
            varlik.HasKey(depo => depo.Id).HasName("pk_depo");
            varlik.Property(depo => depo.Id).HasColumnName("id").ValueGeneratedNever();
            varlik.Property(depo => depo.IsletmeId).HasColumnName("isletme_id");
            varlik.Property(depo => depo.SubeId).HasColumnName("sube_id");
            varlik.Property(depo => depo.Ad).HasColumnName("ad").HasMaxLength(Depo.AdAzamiUzunlugu);
            varlik.Property(depo => depo.Turu)
                .HasColumnName("turu")
                .HasConversion<string>()
                .HasMaxLength(16);
            varlik.Property(depo => depo.OlusturmaZamani).HasColumnName("olusturma_zamani");
            varlik.Property(depo => depo.GuncellemeZamani).HasColumnName("guncelleme_zamani");
            varlik.Property(depo => depo.PasiflestirmeZamani).HasColumnName("pasiflestirme_zamani");
            varlik.HasIndex(depo => depo.IsletmeId).HasDatabaseName("ix_depo_isletme_id");
            varlik.HasIndex(depo => depo.SubeId).HasDatabaseName("ix_depo_sube_id");
            varlik.HasIndex(depo => depo.Turu).HasDatabaseName("ix_depo_turu");
            varlik.HasOne<Isletme>()
                .WithMany()
                .HasForeignKey(depo => depo.IsletmeId)
                .HasConstraintName("fk_depo_isletme")
                .OnDelete(DeleteBehavior.Restrict);
            varlik.HasOne<Sube>()
                .WithMany()
                .HasForeignKey(depo => new { depo.IsletmeId, depo.SubeId })
                .HasPrincipalKey(sube => new { sube.IsletmeId, sube.Id })
                .HasConstraintName("fk_depo_sube")
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<KullaniciSubeAtamasi>(varlik =>
        {
            varlik.ToTable("kullanici_sube_atamasi", tablo =>
            {
                tablo.HasCheckConstraint("ck_atama_id_v7", "uuid_extract_version(id) = 7");
                tablo.HasCheckConstraint(
                    "ck_atama_pasif",
                    "pasiflestirme_zamani IS NULL OR pasiflestirme_zamani >= olusturma_zamani");
            });
            varlik.HasKey(atama => atama.Id).HasName("pk_kullanici_sube_atamasi");
            varlik.Property(atama => atama.Id).HasColumnName("id").ValueGeneratedNever();
            varlik.Property(atama => atama.IsletmeId).HasColumnName("isletme_id");
            varlik.Property(atama => atama.SubeId).HasColumnName("sube_id");
            // Identity referansi: FK'siz mantiksal deger (sozlesme 2.3).
            varlik.Property(atama => atama.KullaniciId).HasColumnName("kullanici_id");
            varlik.Property(atama => atama.OlusturmaZamani).HasColumnName("olusturma_zamani");
            varlik.Property(atama => atama.PasiflestirmeZamani).HasColumnName("pasiflestirme_zamani");
            // Ayni (kullanici, sube) cifti tek aktif kayitla tutulur; pasiflestirme
            // sonrasi yeniden atamaya izin verir (kismi unique index).
            varlik.HasIndex(atama => new { atama.KullaniciId, atama.SubeId })
                .IsUnique()
                .HasFilter("pasiflestirme_zamani IS NULL")
                .HasDatabaseName("ux_atama_kullanici_sube_aktif");
            varlik.HasIndex(atama => atama.SubeId).HasDatabaseName("ix_atama_sube_id");
            varlik.HasIndex(atama => atama.KullaniciId).HasDatabaseName("ix_atama_kullanici_id");
            varlik.HasOne<Isletme>()
                .WithMany()
                .HasForeignKey(atama => atama.IsletmeId)
                .HasConstraintName("fk_atama_isletme")
                .OnDelete(DeleteBehavior.Restrict);
            varlik.HasOne<Sube>()
                .WithMany()
                .HasForeignKey(atama => new { atama.IsletmeId, atama.SubeId })
                .HasPrincipalKey(sube => new { sube.IsletmeId, sube.Id })
                .HasConstraintName("fk_atama_sube")
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Urun>(varlik =>
        {
            varlik.ToTable("urun", tablo =>
            {
                tablo.HasCheckConstraint("ck_urun_id_v7", "uuid_extract_version(id) = 7");
                tablo.HasCheckConstraint(
                    "ck_urun_ad",
                    $"char_length(btrim(ad, E' \t\n\r\f\v')) BETWEEN 1 AND {Urun.AdAzamiUzunlugu}");
                // SOT-OPS-004 / TBP-89: kapali kume; gecersiz enum adi DB'de tutunamaz.
                tablo.HasCheckConstraint("ck_urun_turu", "turu IN ('Tup', 'Diger')");
                // TBP-270: domain katalog kurallarinin DB karsiligi.
                tablo.HasCheckConstraint(
                    "ck_urun_birim",
                    "birim IN ('Adet', 'Kilogram', 'Metre', 'Litre', 'Paket') AND (turu <> 'Tup' OR birim = 'Adet')");
                tablo.HasCheckConstraint("ck_urun_barkod", "barkod COLLATE \"C\" ~ '^[!-~]+$'");
                tablo.HasCheckConstraint(
                    "ck_urun_ozellik", "char_length(btrim(ozellik, E' \t\n\r\f\v')) > 0");
                tablo.HasCheckConstraint(
                    "ck_urun_gorsel_anahtari", "gorsel_anahtari COLLATE \"C\" ~ '^[a-z0-9]+(-[a-z0-9]+)*$'");
                tablo.HasCheckConstraint("ck_urun_tup_turu", "tup_turu_id IS NULL OR turu = 'Tup'");
                tablo.HasCheckConstraint(
                    "ck_urun_pasif",
                    "pasiflestirme_zamani IS NULL OR pasiflestirme_zamani >= olusturma_zamani");
            });
            varlik.HasKey(urun => urun.Id).HasName("pk_urun");
            varlik.Property(urun => urun.Id).HasColumnName("id").ValueGeneratedNever();
            varlik.Property(urun => urun.IsletmeId).HasColumnName("isletme_id");
            varlik.Property(urun => urun.Ad).HasColumnName("ad").HasMaxLength(Urun.AdAzamiUzunlugu);
            varlik.Property(urun => urun.Turu)
                .HasColumnName("turu")
                .HasConversion<string>()
                .HasMaxLength(16);
            varlik.Property(urun => urun.Birim)
                .HasColumnName("birim")
                .HasConversion<string>()
                .HasMaxLength(16);
            varlik.Property(urun => urun.Barkod)
                .HasColumnName("barkod").HasMaxLength(Urun.BarkodAzamiUzunlugu);
            varlik.Property(urun => urun.Ozellik)
                .HasColumnName("ozellik").HasMaxLength(Urun.OzellikAzamiUzunlugu);
            varlik.Property(urun => urun.GorselAnahtari)
                .HasColumnName("gorsel_anahtari").HasMaxLength(Urun.GorselAnahtariAzamiUzunlugu);
            varlik.Property(urun => urun.TupTuruId).HasColumnName("tup_turu_id");
            varlik.Property(urun => urun.OlusturmaZamani).HasColumnName("olusturma_zamani");
            varlik.Property(urun => urun.GuncellemeZamani).HasColumnName("guncelleme_zamani");
            varlik.Property(urun => urun.PasiflestirmeZamani).HasColumnName("pasiflestirme_zamani");
            // Ayni isletmede urun adi tekil; ad guncellemesi baska urunle cakisamaz.
            // Bilesik anahtar: fiyat kayitlari urunu (isletme_id, id) ile
            // referanslar; ux_urun_isletme_id DDL'de de kurulur (TBP-99).
            varlik.HasAlternateKey(urun => new { urun.IsletmeId, urun.Id })
                .HasName("ux_urun_isletme_id");
            varlik.HasIndex(urun => new { urun.IsletmeId, urun.Ad })
                .IsUnique()
                .HasDatabaseName("ux_urun_isletme_ad");
            varlik.HasIndex(urun => urun.Turu).HasDatabaseName("ix_urun_turu");
            varlik.HasIndex(urun => new { urun.IsletmeId, urun.Barkod })
                .IsUnique()
                .HasFilter("barkod IS NOT NULL")
                .HasDatabaseName("ux_urun_isletme_barkod");
            varlik.HasOne<Isletme>()
                .WithMany()
                .HasForeignKey(urun => urun.IsletmeId)
                .HasConstraintName("fk_urun_isletme")
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<IsletmeOperasyonAyarlari>(varlik =>
        {
            varlik.ToTable("isletme_operasyon_ayarlari", tablo =>
            {
                tablo.HasCheckConstraint("ck_ayar_id_v7", "uuid_extract_version(id) = 7");
            });
            varlik.HasKey(ayar => ayar.Id).HasName("pk_isletme_operasyon_ayarlari");
            varlik.Property(ayar => ayar.Id).HasColumnName("id").ValueGeneratedNever();
            varlik.Property(ayar => ayar.IsletmeId).HasColumnName("isletme_id");
            varlik.Property(ayar => ayar.NegatifStokIzinli).HasColumnName("negatif_stok_izinli");
            varlik.Property(ayar => ayar.FiyatDegisikligiYoneticiOnayiZorunlu)
                .HasColumnName("fiyat_degisikligi_yonetici_onayi_zorunlu");
            varlik.Property(ayar => ayar.KrediLimitAsimiYoneticiOnayiZorunlu)
                .HasColumnName("kredi_limit_asimi_yonetici_onayi_zorunlu");
            varlik.Property(ayar => ayar.SayimFarkiGerekceZorunlu).HasColumnName("sayim_farki_gerekce_zorunlu");
            varlik.Property(ayar => ayar.FarkliMarkaDegisimiIzinli).HasColumnName("farkli_marka_degisimi_izinli");
            varlik.Property(ayar => ayar.GunSonuFarkOnayiZorunlu).HasColumnName("gun_sonu_fark_onayi_zorunlu");
            varlik.Property(ayar => ayar.OlusturmaZamani).HasColumnName("olusturma_zamani");
            varlik.Property(ayar => ayar.GuncellemeZamani).HasColumnName("guncelleme_zamani");
            // Isletme basina tek ayar kaydi (ck'li unique index DDL'de de kurulur).
            varlik.HasIndex(ayar => ayar.IsletmeId).IsUnique().HasDatabaseName("ux_ayar_isletme");
            varlik.HasOne<Isletme>()
                .WithMany()
                .HasForeignKey(ayar => ayar.IsletmeId)
                .HasConstraintName("fk_ayar_isletme")
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<BelgeNumaraSayaci>(varlik =>
        {
            varlik.ToTable("belge_numara_sayaci", tablo =>
            {
                tablo.HasCheckConstraint("ck_belge_sayac_id_v7", "uuid_extract_version(id) = 7");
                // Kapali tur kumesi; prefix degeri tutulur.
                tablo.HasCheckConstraint(
                    "ck_belge_sayac_turu",
                    "turu IN ('SAT', 'ORD', 'TAH', 'IA', 'DUZ')");
                tablo.HasCheckConstraint("ck_belge_sayac_sira", "son_sira > 0");
            });
            varlik.HasKey(sayac => sayac.Id).HasName("pk_belge_numara_sayaci");
            varlik.Property(sayac => sayac.Id).HasColumnName("id").ValueGeneratedNever();
            varlik.Property(sayac => sayac.IsletmeId).HasColumnName("isletme_id");
            varlik.Property(sayac => sayac.Turu)
                .HasColumnName("turu")
                .HasConversion(
                    tur => tur.Onek(),
                    onek => BelgeTuruUzantilari.OnektenTure(onek))
                .HasMaxLength(4);
            varlik.Property(sayac => sayac.Yil).HasColumnName("yil");
            varlik.Property(sayac => sayac.SonSira).HasColumnName("son_sira");
            varlik.Property(sayac => sayac.OlusturmaZamani).HasColumnName("olusturma_zamani");
            // Isletme + tur + yil basina tek sayac; ON CONFLICT hedefi.
            varlik.HasIndex(sayac => new { sayac.IsletmeId, sayac.Turu, sayac.Yil })
                .IsUnique()
                .HasDatabaseName("ux_belge_sayac");
            varlik.HasOne<Isletme>()
                .WithMany()
                .HasForeignKey(sayac => sayac.IsletmeId)
                .HasConstraintName("fk_belge_sayac_isletme")
                .OnDelete(DeleteBehavior.Restrict);
        });
    }

}
