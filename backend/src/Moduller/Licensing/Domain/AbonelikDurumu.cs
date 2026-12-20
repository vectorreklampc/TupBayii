namespace TupBayiProje.Moduller.Licensing.Domain;

// SM-SUB-001 kapali durum kumesi (TBP-166 sozlesmesi §2.1). Deger adlari
// veritabaninda kanonik string olarak saklanir; ad degisikligi migration plani ister.
public enum AbonelikDurumu
{
    Trial,
    Aktif,
    Grace,
    Askida,
    Iptal,
    SuresiDoldu,
}
