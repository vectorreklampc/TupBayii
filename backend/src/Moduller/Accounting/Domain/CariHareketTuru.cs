namespace TupBayiProje.Moduller.Accounting.Domain;

// SOT-ACC-001 / TBP-100: cari hareket turu kapali kumedir; DB'de enum adi
// varchar tutulur (DepoTuru kalibi). Bakiye ledger'dan turetilir — tur
// musteri bakiyesinin isaretini belirler: Borc artirir, Alacak azaltir.
public enum CariHareketTuru
{
    // Musteri borcu (satis, vade acilisi vb.).
    Borc,
    // Musteri alacagi (tahsilat, iade, duzeltme alacagi vb.).
    Alacak,
}
