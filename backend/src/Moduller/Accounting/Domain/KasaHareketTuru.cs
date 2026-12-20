namespace TupBayiProje.Moduller.Accounting.Domain;

// SOT-ACC-002 / TBP-143 (sozlesme §2.2): kasa hareket turu kapali kumedir;
// kume genisletmesi sozlesme degisikligidir. SayimFarki yalniz gun-sonu
// sozlesmesinin yazim yolundan gecer; TersKayit yalniz TersKayitOlustur
// ile uretilir — ikisi de serbest Olustur cagrisina kapalidir.
public enum KasaHareketTuru
{
    AcilisDevir,
    SatisTahsilat,
    MusteriTahsilat,
    GiderOdemesi,
    KasadanCikis,
    KasayaGiris,
    SayimFarki,
    TersKayit,
}
