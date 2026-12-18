namespace TupBayiProje.Moduller.Inventory.Domain;

// SOT-INV-001 / INV-STK-003: fiziksel stok lokasyonunun kapali tur kumesi.
// Depo kimligi Tenant Operations'in (SOT-OPS-002), musteri kimligi
// Customers'in (SOT-CUS-001), arac kimligi Fleet'in sahipligidir; Inventory
// yalniz kimligi referanslar — tanimi uretmez.
public enum LokasyonTuru
{
    // Depo kaydina bagli fiziksel lokasyon (tup.depo referansi).
    Depo,

    // Araca bagli bagimsiz fiziksel lokasyon — Vehicle Stock. Arac
    // kimligi Fleet modulunun sahipligidir (arac tanimi sonraki fazda).
    Arac,

    // Musteri kaydina bagli fiziksel lokasyon — musteride duran
    // dolu/bos tuplerin lokasyon kimligi.
    Musteri,
}
