using System.Data.Common;

namespace TupBayiProje.Moduller.Cylinders.Sozlesmeler;

// SOT-CYL-002 / Satis-POS sozlesmesi 2.5: capraz marka/tur takas
// degerlendirme contract'i. Sahip cagri modeli — cagiranin acilmis
// baglantisina ve transaction'ina katilir (yalniz okuma). Degerlendirme
// cagiranin tx'i icinde tek seferde yapilir; gecerli-karar kurali
// "evaluation sorgusunun gordugu committed liste"dir (read committed).
// Sales kurali kopyalamaz — izin/ret + gerekce bu contract'in
// ciktisidir; karar satis satirina snapshot olarak yazilir.
public interface IDegisimPolitikasiSozlesmesi
{
    // Iade edilen bos tup turu ile satilan tup turu icin degisim
    // iznini degerlendirir. Ayni tur degisimi implicit izinlidir;
    // capraz turde iade markasi isletmenin aktif kabul listesinde
    // (harf-duyarsiz) ve kapasiteler esit olmalidir.
    Task<DegisimKarari> DegerlendirAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid iadeTupTuruId,
        Guid satisTupTuruId,
        CancellationToken iptal = default);
}

// Degerlendirme ciktisi — izin sonucu, satis satirina yazilacak
// snapshot alanlari (iade markasi + kapasite) ve ret gerekcesi.
// AyniTur: iade turu satis turuyle ayni (implicit izin, kabul
// listesine girmez).
public sealed record DegisimKarari(
    bool Izin,
    bool AyniTur,
    string IadeMarka,
    decimal IadeKapasiteKg,
    string? Gerekce);
