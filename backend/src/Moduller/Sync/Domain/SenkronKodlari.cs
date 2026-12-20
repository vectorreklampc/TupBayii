namespace TupBayiProje.Moduller.Sync.Domain;

// Kararli terminal hata kodlari — sozlesme §4 matrisinin sunucu tarafi.
public static class SenkronKodlari
{
    public const string TenantUyumsuz = "TENANT_UYUMSUZ";
    public const string Yetki = "YETKI";
    public const string Cihaz = "CIHAZ";
    public const string KomutTipiBilinmiyor = "KOMUT_TIPI_BILINMIYOR";
    public const string ZarfRevizyon = "ZARF_REVIZYON";
    public const string ZarfGecersiz = "ZARF_GECERSIZ";
    public const string ZarfUyumsuz = "ZARF_UYUMSUZ";
    public const string SiraDedupe = "SIRA_DEDUPE";
    public const string IdempotencyConflict = "IDEMPOTENCY_CONFLICT";
}
