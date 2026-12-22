using System.Data.Common;

namespace TupBayiProje.Moduller.Cylinders.Sozlesmeler;

// TBP-182 / SOT-CYL-003 + Rapor-ve-Bildirim sozlesmesi 2: musteri-tup
// emanet iliskisinin sahibi Cylinders'dir; bu sozlesme Aktif emanet
// kayitlarinin depozito sartini okuma amacli disari verir — state
// degistirmez. Fiziksel emanet adedi bu kayitta tutulmaz; cagiran
// Inventory ledger'indan turetilmis bakiyeyi (musteri lokasyonu) kendi
// kompozisyonunda birlestirir.
public sealed record EmanetSatiri(
    Guid MusteriId,
    Guid TupTuruId,
    decimal DepozitoBirimTutari);

public interface IMusteriEmanetOzetSozlesmesi
{
    Task<IReadOnlyList<EmanetSatiri>> ListeAsync(
        DbConnection baglanti,
        Guid isletmeId,
        CancellationToken iptal = default);
}
