namespace TupBayiProje.Moduller.Notifications.Domain;

public sealed record BildirimIcerigi(string Baslik, string Govde, string Hedef);

// Sözlesme 5.1: yalniz event-contracts registry'sindeki olaylardan bildirim
// uretilir; bilinmeyen olay adi veya surumu sessizce islenemez. Kanal
// eslemesi ayni belgenin "İlk dilimde" tablosundadir (uygulama ici).
public static class BildirimSablonu
{
    public const string KanalUygulamaIci = "UYGULAMA_ICI";

    public static BildirimIcerigi IcerikCoz(
        string olayAdi, int schemaRevision, Guid kaynakId)
    {
        return (olayAdi, schemaRevision) switch
        {
            ("DeliveryAttemptFailed", 1) => new(
                "Teslimat denemesi basarisiz",
                "Kurye denemesi basarisiz bildirildi; teslimat icin tekrar dene veya kapat karari bekleniyor.",
                $"/teslimat-raporlari/performans?kaynakId={kaynakId}"),
            ("DayCloseDifferenceDetected", 1) => new(
                "Gun sonu sayim farki",
                "Gun sonu kasa sayimi beklenen tutardan farkli; kasa gunluk raporunu inceleyin.",
                "/finans-raporlari/kasa-gunluk"),
            _ => throw new InvalidOperationException(
                $"BILDIRIM_OLAY_BILINMIYOR: '{olayAdi}' rev.{schemaRevision} icin sablon tanimli degil."),
        };
    }
}
