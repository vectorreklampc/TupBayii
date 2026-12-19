namespace TupBayiProje.Moduller.Sales.Domain;

// SOT-SAL-001 / Satis-POS sozlesmesi 2.2: satis durumu kapali kumedir;
// serbest string state yoktur. DB'de enum adi varchar tutulur.
public enum SatisDurumu
{
    // Stok/cari etkisi uretmeyen taslak ("Taslag'a Kaydet").
    Taslak,

    // Orchestration'in tek commit'iyle yazilan durum; yalniz Iptal veya
    // Ters ile devam eder.
    Tamamlandi,

    // Terminal — iptal akisi (reversal iliskisi TBP-125'te islenir).
    Iptal,

    // Terminal — reversal; orijinal satisa bagli ters kayitla tutulur.
    Ters,
}
