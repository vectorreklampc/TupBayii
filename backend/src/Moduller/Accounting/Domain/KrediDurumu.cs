namespace TupBayiProje.Moduller.Accounting.Domain;

// TBP-101: acik bakiyenin musteri kredi limitine gore durumu.
// LimitTanimliDegil = kredi limiti yok (limitsiz kabul); posting katmani
// LimitAsiminda durumunda Tenant Operations'in onay politikasina bakar.
public enum KrediDurumu
{
    LimitTanimliDegil = 0,
    LimitDahilinde = 1,
    LimitAsiminda = 2,
}
