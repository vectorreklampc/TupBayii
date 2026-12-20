namespace TupBayiProje.Moduller.Billing.Domain;

// TBP-166 §5: dogrulanmis saglayici olayinin isleme sonucu — kapali kume.
// Bekliyor: tabloya yazilmis, henuz state'e uygulanmamis. Islendi: bir niyet
// gecisinin kaniti olarak tuketildi — yalniz basarili gecis uretebilir; kayit
// yolu (Kaydet/KarantinayaAl) Islendi uretemez, bu yuzden Islendi "state'e
// uygulandi" kanitidir ve ayni olay ikinci geciste tekrar kullanilamaz.
// SirasiBelirsiz karantina: sira bilinmeyen olay state'e uygulanmaz, gorunur kalir.
public enum OdemeOlayIslemeDurumu
{
    Bekliyor,
    Islendi,
    SirasiBelirsiz,
}
