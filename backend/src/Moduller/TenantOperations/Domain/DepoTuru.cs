namespace TupBayiProje.Moduller.TenantOperations.Domain;

// SOT-OPS-002: depo turu. Serbest metin degil kapali enum'dur; DB'de enum adi
// varchar olarak tutulur ve kapali kume check kisitiyla zorlanir
// (TenantProvisioningIsi.Durum ile ayni kalip). Inventory lokasyon referansi
// bu degerlere baglanir.
public enum DepoTuru
{
    // Merkez/ana depo — subeye bagli degildir.
    AnaDepo,
    // Subeye bagli depo — SubeId zorunlu.
    SubeDepo,
    // Araca bagli mobil depo (arac stogu lokasyonu, INV-STK-003). Arac referansi
    // Fleet domaini (P08) gelene dek tur bilgisiyle sinirlidir.
    AracDepo,
}
