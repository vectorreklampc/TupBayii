namespace TupBayiProje.Moduller.Orders.Domain;

// TBP-131 / Siparis-Teslimat-Filo sahiplik sozlesmesi 2.1: siparisin
// kapali durum kumesi. Serbest string state yasak; gecisler
// Siparis.DurumDegistir uzerinden ve kapali haritayla yapilir.
public enum SiparisDurumu
{
    // Telefonla hizli siparisin dogdugu durum — kalemler + fiyat/
    // lokasyon snapshot'iyla birlikte tek atomik cagriyla olusur.
    Olusturuldu = 1,

    // Dispatch gorevi atandi (TBP-132 uretir)
    Atandi = 2,

    // Arac yolda (teslimat denemesi acik)
    Yolda = 3,

    // Teslimat basariyla kapandi — terminal
    TeslimEdildi = 4,

    // Teslimat terminal basarisizlikla kapandi — terminal
    Basarisiz = 5,

    // Siparis iptal edildi — terminal
    Iptal = 6,
}
