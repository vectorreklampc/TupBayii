namespace TupBayiProje.Moduller.Sales.Domain;

// SOT-CYL-002 / sozlesme 2.5: satis satirina yazilan degisim
// degerlendirme sonucunun kapali kumesi — karar snapshot'i.
// ImplicitIzin: iade turu satis turuyle ayni (kabul listesine girmez).
// KabulIzin: capraz tur, iade markasi aktif kabul listesinde ve
// kapasiteler esit (SOT-CYL-002 evaluation'i izin verdi).
public enum DegisimIzinSonucu
{
    ImplicitIzin = 1,

    KabulIzin = 2,
}
