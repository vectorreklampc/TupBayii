namespace TupBayiProje.Moduller.Sync.Domain;

// Sozlesme §5: sira boslugu komutu reddettirmez ama sessiz de kalmaz —
// append-only iz tablosu (tup.senkron_sira_boslugu). Bir kayit tek bosluk
// olayini belgeler; eksik sira araligi [BeklenenSira, GelenSira) araligidir.
public sealed class SenkronSiraBoslugu
{
    private SenkronSiraBoslugu() { } // EF Core

    public SenkronSiraBoslugu(
        Guid id,
        Guid cihazId,
        Guid komutId,
        long beklenenSira,
        long gelenSira,
        DateTimeOffset kayitZamani)
    {
        Id = id;
        CihazId = cihazId;
        KomutId = komutId;
        BeklenenSira = beklenenSira;
        GelenSira = gelenSira;
        KayitZamani = kayitZamani;
    }

    public Guid Id { get; private set; }

    public Guid CihazId { get; private set; }

    // Boslugu ortaya cikaran komut — izlenebilirlik baglantisidir.
    public Guid KomutId { get; private set; }

    public long BeklenenSira { get; private set; }

    public long GelenSira { get; private set; }

    public DateTimeOffset KayitZamani { get; private set; }
}
