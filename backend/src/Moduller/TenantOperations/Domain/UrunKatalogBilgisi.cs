namespace TupBayiProje.Moduller.TenantOperations.Domain;

// TBP-270: urunun satis ekraninda gereken katalog alanlari. TupTuruId,
// Cylinders registry'sine FK'siz mantiksal referanstir.
public sealed record UrunKatalogBilgisi(
    UrunBirimi Birim,
    string? Barkod = null,
    string? Ozellik = null,
    string? GorselAnahtari = null,
    Guid? TupTuruId = null);
