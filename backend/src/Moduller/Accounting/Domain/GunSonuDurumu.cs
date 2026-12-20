namespace TupBayiProje.Moduller.Accounting.Domain;

// SOT-ACC-002 / TBP-147 (sozlesme §2.6): (kasa, is_gunu) kapanis
// kaydinin tek yonlu durum kumesi. Acik -> Kapali dogrudan (fark sifir
// veya onay politikasi kapali); fark + onay zorunluysa ara durum
// FarkOnayiBekliyor uzerinden gecilir.
public enum GunSonuDurumu
{
    Acik,
    FarkOnayiBekliyor,
    Kapali,
}
