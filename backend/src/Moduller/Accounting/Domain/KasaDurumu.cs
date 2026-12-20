namespace TupBayiProje.Moduller.Accounting.Domain;

// SOT-ACC-002 / TBP-143: kasa durumu kapali kumedir; DB'de enum adi varchar
// tutulur. Pasif kasaya yeni vardiya/hareket yazilmaz.
public enum KasaDurumu
{
    Aktif,
    Pasif,
}
