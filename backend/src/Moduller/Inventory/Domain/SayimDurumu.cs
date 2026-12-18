namespace TupBayiProje.Moduller.Inventory.Domain;

// SOT-INV-004: sayim tutanaginin kapali durum kumesi (Figma 'Sayim
// farki' ekrani: giris -> Onaya Gonder -> yonetici onayi -> duzeltme
// hareketleri yazilir). Gecisler:
// Acik -> OnayBekliyor -> Onaylandi -> Uygulandi
// Acik/OnayBekliyor/Onaylandi -> Iptal
// Farksiz sayimda OnayaGonder dogrudan Uygulandi'ya gecirir — onaylanacak
// hareket yoktur.
public enum SayimDurumu
{
    Acik = 1,

    OnayBekliyor = 2,

    Onaylandi = 3,

    Uygulandi = 4,

    Iptal = 5,
}
