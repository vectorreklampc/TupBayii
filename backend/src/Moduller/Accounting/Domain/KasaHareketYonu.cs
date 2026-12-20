namespace TupBayiProje.Moduller.Accounting.Domain;

// SOT-ACC-002 / TBP-143: kasa hareket yonunu kapali kumeler; tutar her zaman
// pozitif tutulur, isareti yon belirler (CariHareket Borc/Alacak kalibi).
public enum KasaHareketYonu
{
    Giris,
    Cikis,
}
