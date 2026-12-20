namespace TupBayiProje.Moduller.Sync.Sozlesmeler;

// Sozlesme §2 offline command envelope — istemciden gelen ham beyan.
// Alan kumesi kapalidir; format dogrulamasi Sync.Domain
// (SenkronZarfDogrulayici) yapar, yetki/tenant beyani hicbir zaman
// authoritative degildir (ADR-008, INV-OFF-003).
public sealed record SenkronZarf(
    Guid KomutId,
    string IdempotencyKey,
    Guid TenantBeyani,
    Guid ActorKullaniciId,
    Guid CihazId,
    long CihazSirasi,
    string KomutTipi,
    string PayloadJson,
    int ZarfRevizyonu,
    DateTimeOffset OlusturmaZamaniClient,
    Guid? OncekiKomutId);
