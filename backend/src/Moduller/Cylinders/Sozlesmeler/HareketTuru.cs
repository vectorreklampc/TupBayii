namespace TupBayiProje.Moduller.Cylinders.Sozlesmeler;

// SOT-CYL-001: fiziksel tup hareketinin canonical tur sozlugu. Kapali
// kumedir; Inventory movement ledger'i kayitlarini ancak bu kimliklerle
// yazabilir, baska modul yerel hareket turu uretemez. Lokasyon yonu her
// turun kuralidir (Depo/Arac/Musteri — SOT-INV-001 kapali lokasyon kumesi).
public enum HareketTuru
{
    // Tedarikciden depoya dolu kabul (TBP-113).
    TedariktenDoluKabul,

    // Depodan tedarikciye bos iade (TBP-113).
    TedarikciyeBosIade,

    // Depodan araca yukleme.
    DepodanAraca,

    // Aractan depoya iade.
    AractanDepoya,

    // Aractan musteriye dolu teslim (satis/emanet akisi).
    AractanMusteriyeTeslim,

    // Musteriden bos alim (iade veya takas alimi).
    MusteridenBosAlim,

    // Sayim farki duzeltme hareketi (SOT-INV-004, TBP-110).
    SayimFarkDuzeltme,

    // Onceki hareketin bagli ters kaydi (INV-STK-004).
    TersKayit,
}
