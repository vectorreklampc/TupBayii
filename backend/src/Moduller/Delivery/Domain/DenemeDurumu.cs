namespace TupBayiProje.Moduller.Delivery.Domain;

// TBP-134 / SOT-DEL-001 + sozlesme 2.3: teslimat denemesinin kapali
// durum kumesi. Terminal durumlar TeslimEdildi, Basarisiz ve
// IptalEdildi'dir; Basarisiz deneme terminal kalir — ayni teslimat
// altinda yeni deneme acilir (DenemeTekrarla, TBP-137).
public enum DenemeDurumu
{
    Acik,
    Yolda,
    TeslimEdildi,
    Basarisiz,
    IptalEdildi,
}
