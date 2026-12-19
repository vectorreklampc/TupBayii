namespace TupBayiProje.Moduller.Delivery.Domain;

// SOT-DEL-001 / Siparis-Teslimat-Filo sozlesmesi 2.3: teslimat
// aggregate'inin kapali durum kumesi. Terminal durumlar TeslimEdildi ve
// Basarisiz'dir; terminalden donus hicbir durumda mumkun degildir.
public enum TeslimatDurumu
{
    Planlandi,
    Yuklendi,
    Yolda,
    TeslimEdildi,
    Basarisiz,
}
