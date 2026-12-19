namespace TupBayiProje.Moduller.Sales.Domain;

// SOT-SAL-001 / Satis-POS sozlesmesi 2.4: odeme turu kapali kumesi bu
// sozlesmede kapanmistir; kumeye ekleme/ckarma sozlesme degisikligidir.
// Parcali odeme bir tur degil kompozisyondur — satis birden cok odeme
// satiri tasir, her satir tek tur + pozitif tutar tasir (Figma 7:609).
// DB'de enum adi varchar tutulur.
public enum OdemeTuru
{
    Nakit,

    Kart,

    Banka,

    // Borclandirma etkisidir — tahsilat degildir; musteri kredi sartini
    // tuketir ve musteri_id zorunlu kilar.
    Cari,
}
