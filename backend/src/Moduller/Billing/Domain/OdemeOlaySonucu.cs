namespace TupBayiProje.Moduller.Billing.Domain;

// SM-PAY-001 (TBP-166 §2.5, §5): provider olayinin domain sonucu. Provider'ın
// ham olay_tipi string'i adapter'da bu kapali kumeye siniflandirilir; Bilinmiyor
// sonuc hicbir state gecisini tetikleyemez (bilinmeyen event turu sessizce
// uygulanmaz — append-only kayitla gorunur kalir).
public enum OdemeOlaySonucu
{
    Basari = 0,
    Basarisizlik = 1,
    Iade = 2,
    Bilinmiyor = 3,
}
