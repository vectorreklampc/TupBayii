namespace TupBayiProje.Moduller.Billing.Domain;

// SM-PAY-001 kapali durum kumesi (TBP-166 sozlesmesi §2.4).
public enum OdemeNiyetiDurumu
{
    Beklemede,
    Islemede,
    Basarili,
    Basarisiz,
    Iptal,
    Iade,
}
