namespace TupBayiProje.Moduller.Orders.Domain;

// TBP-132 / SOT-ORD-002 + sozlesme 2.2: dispatch gorevi kapali durum
// kumesi. Bekliyor -> Atandi -> (Tamamlandi | Iptal | Basarisiz);
// Bekliyor'dan da Iptal'a gidilebilir (siparis iptali agaci, TBP-137).
// EF Core enum'u varchar olarak yazar (SiparisDurumu kalibi).
public enum GorevDurumu
{
    Bekliyor = 0,
    Atandi = 1,
    Tamamlandi = 2,
    Iptal = 3,
    Basarisiz = 4,
}
