using Microsoft.EntityFrameworkCore;
using TupBayiProje.Moduller.Notifications.Domain;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Notifications.Altyapi;

// SOT-NOT-001 tenant DB baglami (TBP-185). DogrulanmisTenantBaglami
// zorunludur — istemci beyani baglanti secimine girmez (ADR-015,
// INV-TEN-003). Tum tablolar tup semasindadir.
public sealed class NotificationsTenantVeritabaniBaglami : DbContext
{
    public const string Sema = "tup";

    public NotificationsTenantVeritabaniBaglami(
        DbContextOptions<NotificationsTenantVeritabaniBaglami> secenekler,
        DogrulanmisTenantBaglami tenantBaglami)
        : base(secenekler)
    {
        TenantBaglami = tenantBaglami ?? throw new ArgumentNullException(nameof(tenantBaglami));
    }

    public DogrulanmisTenantBaglami TenantBaglami { get; }

    public DbSet<Bildirim> Bildirimler => Set<Bildirim>();

    public DbSet<BildirimTuketimi> Tuketimler => Set<BildirimTuketimi>();

    public DbSet<BildirimDurumGecmisi> DurumGecmisi => Set<BildirimDurumGecmisi>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Sema);

        modelBuilder.Entity<Bildirim>(varlik =>
        {
            varlik.ToTable("bildirim", tablo =>
            {
                tablo.HasCheckConstraint(
                    "ck_bildirim_durum",
                    "durum IN ('Planlandi', 'Gonderiliyor', 'Iletildi', 'Susturuldu', 'Karantina')");
                tablo.HasCheckConstraint(
                    "ck_bildirim_kullanici_durumu",
                    "kullanici_durumu IN ('Okunmadi', 'Okundu', 'AksiyonAlindi')");
                tablo.HasCheckConstraint("ck_bildirim_kanal", "kanal = 'UYGULAMA_ICI'");
            });
            varlik.HasKey(bildirim => bildirim.Id).HasName("pk_bildirim");
            varlik.Property(bildirim => bildirim.Id).HasColumnName("id").ValueGeneratedNever();
            varlik.Property(bildirim => bildirim.IsletmeId).HasColumnName("isletme_id");
            varlik.Property(bildirim => bildirim.AliciKimligi).HasColumnName("alici_kimligi");
            varlik.Property(bildirim => bildirim.Kanal).HasColumnName("kanal").HasMaxLength(20);
            varlik.Property(bildirim => bildirim.KaynakOlayId).HasColumnName("kaynak_olay_id");
            varlik.Property(bildirim => bildirim.OlayAdi).HasColumnName("olay_adi").HasMaxLength(80);
            varlik.Property(bildirim => bildirim.Baslik).HasColumnName("baslik").HasMaxLength(200);
            varlik.Property(bildirim => bildirim.Govde).HasColumnName("govde").HasMaxLength(500);
            varlik.Property(bildirim => bildirim.Hedef).HasColumnName("hedef").HasMaxLength(300);
            varlik.Property(bildirim => bildirim.Durum)
                .HasColumnName("durum").HasMaxLength(12).HasConversion<string>();
            varlik.Property(bildirim => bildirim.KullaniciDurumu)
                .HasColumnName("kullanici_durumu").HasMaxLength(14).HasConversion<string>();
            varlik.Property(bildirim => bildirim.OlusturmaZamani).HasColumnName("olusturma_zamani");
            varlik.Property(bildirim => bildirim.GuncellemeZamani).HasColumnName("guncelleme_zamani");
            varlik.HasMany(bildirim => bildirim.Gecmis)
                .WithOne()
                .HasForeignKey(gecmis => gecmis.BildirimId)
                .HasConstraintName("fk_bildirim_gecmis_bildirim");
            varlik.Navigation(bildirim => bildirim.Gecmis).AutoInclude(false);
            // Eszamanli okundu/aksiyon isteginde silent last-write-wins
            // yasak (Codex P2): PostgreSQL xmin optimistic token'dir;
            // eskiyen istek DbUpdateConcurrencyException alir.
            varlik.Property<uint>("xmin").HasColumnName("xmin").IsRowVersion();
            varlik.HasIndex(bildirim => new
            { bildirim.KaynakOlayId, bildirim.AliciKimligi, bildirim.Kanal })
                .IsUnique().HasDatabaseName("ux_bildirim_dedup");
            varlik.HasIndex(bildirim => new { bildirim.IsletmeId, bildirim.Id })
                .HasDatabaseName("ix_bildirim_isletme");
        });

        modelBuilder.Entity<BildirimTuketimi>(varlik =>
        {
            varlik.ToTable("bildirim_tuketim", tablo =>
            {
                tablo.HasCheckConstraint(
                    "ck_bildirim_tuketim_durum",
                    "durum IN ('Isleniyor', 'Islendi', 'Karantina')");
                tablo.HasCheckConstraint(
                    "ck_bildirim_tuketim_kaynak",
                    "kaynak_tablo IN ('teslimat_olay', 'gun_sonu_olay')");
            });
            varlik.HasKey(tuketim => tuketim.MessageId).HasName("pk_bildirim_tuketim");
            varlik.Property(tuketim => tuketim.MessageId).HasColumnName("message_id").ValueGeneratedNever();
            varlik.Property(tuketim => tuketim.KaynakTablo).HasColumnName("kaynak_tablo").HasMaxLength(40);
            varlik.Property(tuketim => tuketim.Durum)
                .HasColumnName("durum").HasMaxLength(10).HasConversion<string>();
            varlik.Property(tuketim => tuketim.DenemeSayisi).HasColumnName("deneme_sayisi");
            varlik.Property(tuketim => tuketim.KilitZamani).HasColumnName("kilit_zamani");
            varlik.Property(tuketim => tuketim.SonHata).HasColumnName("son_hata").HasMaxLength(200);
            varlik.Property(tuketim => tuketim.OlusturmaZamani).HasColumnName("olusturma_zamani");
            varlik.Property(tuketim => tuketim.GuncellemeZamani).HasColumnName("guncelleme_zamani");
            varlik.HasIndex(tuketim => new { tuketim.Durum, tuketim.KilitZamani })
                .HasDatabaseName("ix_bildirim_tuketim_durum");
        });

        modelBuilder.Entity<BildirimDurumGecmisi>(varlik =>
        {
            varlik.ToTable("bildirim_durum_gecmisi");
            varlik.HasKey(gecmis => gecmis.Id).HasName("pk_bildirim_durum_gecmisi");
            varlik.Property(gecmis => gecmis.Id).HasColumnName("id").ValueGeneratedNever();
            varlik.Property(gecmis => gecmis.BildirimId).HasColumnName("bildirim_id");
            varlik.Property(gecmis => gecmis.Alan).HasColumnName("alan").HasMaxLength(20);
            varlik.Property(gecmis => gecmis.Onceki).HasColumnName("onceki").HasMaxLength(14);
            varlik.Property(gecmis => gecmis.Sonraki).HasColumnName("sonraki").HasMaxLength(14);
            varlik.Property(gecmis => gecmis.Zaman).HasColumnName("zaman");
            varlik.HasIndex(gecmis => gecmis.BildirimId).HasDatabaseName("ix_bildirim_gecmis_bildirim");
        });
    }
}
