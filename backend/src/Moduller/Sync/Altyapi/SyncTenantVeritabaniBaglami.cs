using Microsoft.EntityFrameworkCore;
using TupBayiProje.Moduller.Sync.Domain;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Sync.Altyapi;

// SOT-SYN-001 tenant DB baglami (TBP-158). DogrulanmisTenantBaglami
// zorunludur — istemci beyani baglanti secimine girmez (ADR-015,
// INV-TEN-003). Tum tablolar tup semasindadir.
public sealed class SyncTenantVeritabaniBaglami : DbContext
{
    public const string Sema = "tup";

    public SyncTenantVeritabaniBaglami(
        DbContextOptions<SyncTenantVeritabaniBaglami> secenekler,
        DogrulanmisTenantBaglami tenantBaglami)
        : base(secenekler)
    {
        TenantBaglami = tenantBaglami ?? throw new ArgumentNullException(nameof(tenantBaglami));
    }

    public DogrulanmisTenantBaglami TenantBaglami { get; }

    public DbSet<SenkronKomut> SenkronKomutlar => Set<SenkronKomut>();

    public DbSet<CihazSenkronDurumu> CihazSenkronDurumlari => Set<CihazSenkronDurumu>();

    public DbSet<SenkronCihaz> SenkronCihazlar => Set<SenkronCihaz>();

    public DbSet<SenkronSiraBoslugu> SenkronSiraBosluklari => Set<SenkronSiraBoslugu>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Sema);

        modelBuilder.Entity<SenkronKomut>(e =>
        {
            e.ToTable("senkron_komut");
            e.HasKey(k => k.KomutId);
            e.Property(k => k.KomutId).HasColumnName("komut_id");
            e.Property(k => k.IdempotencyKey).HasColumnName("idempotency_key").HasMaxLength(128).IsRequired();
            e.HasIndex(k => k.IdempotencyKey).IsUnique();
            e.Property(k => k.PayloadJson).HasColumnName("payload_json").HasColumnType("jsonb").IsRequired();
            e.Property(k => k.PayloadHash).HasColumnName("payload_hash").HasMaxLength(64).IsRequired();
            e.Property(k => k.ActorKullaniciId).HasColumnName("actor_kullanici_id");
            e.Property(k => k.CihazId).HasColumnName("cihaz_id");
            e.Property(k => k.CihazSirasi).HasColumnName("cihaz_sirasi");
            e.Property(k => k.KomutTipi).HasColumnName("komut_tipi").HasMaxLength(40).IsRequired();
            e.Property(k => k.ZarfRevizyonu).HasColumnName("zarf_revizyonu");
            e.Property(k => k.Durum).HasColumnName("durum").HasConversion<string>().HasMaxLength(16).IsRequired();
            e.Property(k => k.TerminalKod).HasColumnName("terminal_kod").HasMaxLength(32);
            e.Property(k => k.KabulZamani).HasColumnName("kabul_zamani");
            e.Property(k => k.OncekiKomutId).HasColumnName("onceki_komut_id");
        });

        modelBuilder.Entity<CihazSenkronDurumu>(e =>
        {
            e.ToTable("senkron_cihaz_durum");
            e.HasKey(c => c.CihazId);
            e.Property(c => c.CihazId).HasColumnName("cihaz_id");
            e.Property(c => c.SonIslenenSira).HasColumnName("son_islenen_sira");
            e.Property(c => c.GuncellemeZamani).HasColumnName("guncelleme_zamani");
        });

        modelBuilder.Entity<SenkronCihaz>(e =>
        {
            e.ToTable("senkron_cihaz");
            e.HasKey(c => c.CihazId);
            e.Property(c => c.CihazId).HasColumnName("cihaz_id");
            e.Property(c => c.Aktif).HasColumnName("aktif");
            e.Property(c => c.KayitZamani).HasColumnName("kayit_zamani");
        });

        modelBuilder.Entity<SenkronSiraBoslugu>(e =>
        {
            e.ToTable("senkron_sira_boslugu");
            e.HasKey(b => b.Id);
            e.Property(b => b.Id).HasColumnName("id");
            e.Property(b => b.CihazId).HasColumnName("cihaz_id");
            e.Property(b => b.KomutId).HasColumnName("komut_id");
            e.Property(b => b.BeklenenSira).HasColumnName("beklenen_sira");
            e.Property(b => b.GelenSira).HasColumnName("gelen_sira");
            e.Property(b => b.KayitZamani).HasColumnName("kayit_zamani");
        });
    }
}
