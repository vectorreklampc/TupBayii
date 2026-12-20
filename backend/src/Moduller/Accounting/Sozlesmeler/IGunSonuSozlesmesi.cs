using System.Data.Common;

namespace TupBayiProje.Moduller.Accounting.Sozlesmeler;

// SOT-ACC-002 / TBP-146 (sozlesme §2.6): beklenen kasa mutabakatinin
// sahiplik contract'i. Gun sonu sayim/fark/onay akisi (SayimYaz,
// FarkOnayla, GunKapat) TBP-147'de bu contract'a eklenir — bu surum
// yalniz ledger-turetimli okuma yuzeyini tasir. Beklenen tutar defter
// uzerinden turetilir (§2.6); fiziksel nakit disindaki odeme
// yontemleri beklenen'e girmez, ayri kirilim olarak raporlanir.
public interface IGunSonuSozlesmesi
{
    // Kasa + is gunu bazli beklenen mutabakat ozeti — vardiyali ve
    // vardiyasiz (SatisTahsilat istisnasi) satirlarin tamamini kapsar.
    // BeklenenNakit: turu SayimFarki haric ve odeme_turu NULL/Nakit
    // olan satirlarin net Giris-Cikis toplami (AcilisDevir tek Giris
    // satiridir — cift sayilmaz). Kart/Banka toplamlari beklenen
    // disindadir; yontem kirilimi olarak net dondurulur (ters
    // satirlari orijinalini cikarir). Negatif deger legallir.
    Task<BeklenenKasaSonucu> BeklenenKasaAsync(
        DbConnection baglanti,
        DbTransaction? islem,
        Guid isletmeId,
        Guid kasaId,
        DateOnly isGunu,
        CancellationToken iptal = default);
}

// Mutabakat ozeti — BeklenenNakit fiziksel kasanin beklenen icerigi;
// KartToplami/BankaToplami ayni gun icin fiziksel disi yontemlerin
// net tahsilat toplamidir.
public sealed record BeklenenKasaSonucu(
    decimal BeklenenNakit,
    decimal KartToplami,
    decimal BankaToplami);
