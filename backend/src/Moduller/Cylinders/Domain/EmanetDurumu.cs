namespace TupBayiProje.Moduller.Cylinders.Domain;

// SOT-CYL-003: musteri-tup emanet kaydinin kapali durum kumesi.
// Kapali terminaldir — yeni emanet donemi yeni kayitla acilir, kapanan
// kayit gecmis olarak korunur.
public enum EmanetDurumu
{
    Aktif = 1,

    Kapali = 2,
}
