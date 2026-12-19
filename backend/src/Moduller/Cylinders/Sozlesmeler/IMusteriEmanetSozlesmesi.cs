using System.Data.Common;

namespace TupBayiProje.Moduller.Cylinders.Sozlesmeler;

// SOT-CYL-003 / Satis-POS sozlesmesi 2.3 adim 4: musteri-tup emanet
// iliskisinin command contract'i. Sahip cagri modeli — cagiranin
// acilmis baglantisi ve transaction'ina katilir (conn+tx); kendi
// transaction sinirini acmaz. Sales ve Delivery bu contract uzerinden
// Cylinders'in domain kaydina yazar; modul tablosuna dogrudan yazma
// yasaktir.
//
// Semantik: verilen (musteri, tup turu) icin Aktif emanet kaydini
// garanti eder ve depozito sartini uygular — kayit yoksa verilen
// birim tutarla acilir, Aktif kayit varsa birim tutar son anlasmaya
// guncellenir (depozito sarti yeniden anlasma sayilir). Fiziksel adet
// bu kayitta tutulmaz; Inventory ledger'indan turetilir.
//
// Idempotency: ayni girdiyle tekrar cagri ayni durumu uretir (upsert).
// Serilestirme: implementasyon okuma-yazma ikilisini (musteri,
// tup turu) bazinda transaction-scoped advisory lock ile korur;
// ux_emanet_aktif unique indeksi tek aktif donemi veri katmaninda
// zorlar.
public interface IMusteriEmanetSozlesmesi
{
    // Aktif emanet donemini garanti eder ve depozito birim tutarini
    // uygular; Aktif/Kapali emanet kaydinin kimligini dondurur.
    Task<Guid> EmanetIsleAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid musteriId,
        Guid tupTuruId,
        decimal depozitoBirimTutari,
        DateTimeOffset simdi,
        CancellationToken iptal = default);
}
