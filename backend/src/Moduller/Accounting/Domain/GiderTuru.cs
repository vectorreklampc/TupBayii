namespace TupBayiProje.Moduller.Accounting.Domain;

// SOT-ACC-002 / TBP-145 (sozlesme §2.4): operasyonel gider turu kapali
// kumedir; serbest metin tur yoktur. Kume genisletmesi sozlesme
// degisikligidir.
public enum GiderTuru
{
    Personel,
    Yakit,
    Bakim,
    Kira,
    VergiResmi,
    Nakliye,
    Diger,
}
