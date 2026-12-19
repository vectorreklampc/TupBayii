namespace TupBayiProje.Moduller.Orders.Domain;

// TBP-131: kalem fiyat snapshot'inin kaynagi — Pricing'in
// FiyatKaynakTuru sozluguyle ayni kapali kume; Orders kendi
// gosterimini snapshot olarak saklar (SOT: kopyalanan gosterim alanlari
// sahip modulun enum'uyla isaretlenir).
public enum SiparisFiyatKaynakTuru
{
    Liste = 1,

    MusteriOzel = 2,
}
