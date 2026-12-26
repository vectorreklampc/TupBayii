namespace TupBayiProje.Moduller.Notifications.Domain;

// Gecici audit karari (QUESTION 2026-12-26): bildirimin durum gecmisi
// Tenant DB'de append-only tutulur; ayri audit yuzeyi tanimlanmaz.
public sealed class BildirimDurumGecmisi
{
    private BildirimDurumGecmisi(Guid id, Guid bildirimId, string alan, string onceki, string sonraki)
    {
        Id = id;
        BildirimId = bildirimId;
        Alan = alan;
        Onceki = onceki;
        Sonraki = sonraki;
    }

    public Guid Id { get; private set; }

    public Guid BildirimId { get; private set; }

    public string Alan { get; private set; } = string.Empty;

    public string Onceki { get; private set; } = string.Empty;

    public string Sonraki { get; private set; } = string.Empty;

    public DateTimeOffset Zaman { get; private set; }

    public static BildirimDurumGecmisi Olustur(
        Guid bildirimId, string alan, string onceki, string sonraki, DateTimeOffset simdi) =>
        new(Guid.CreateVersion7(), bildirimId, alan, onceki, sonraki) { Zaman = simdi };
}
