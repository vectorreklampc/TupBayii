using System.Data.Common;

namespace TupBayiProje.Moduller.Inventory.Sozlesmeler;

// TBP-180 / SOT-INV-002/003 + Rapor-ve-Bildirim sozlesmesi 2-3: fiziksel
// stok gerceginin sahibi Inventory movement ledger'idir; bu sozlesme
// ledger'dan turetilmis StokBakiye projection'i uzerinden anlik ozet
// okur — yeni bir authoritative kaynak uretmez, state'i degistirmez.
// FULL/EMPTY ayrimi StokDurumu enum'unun kapali kumesiyle korunur;
// esik/kritik-stok is kurali bu sozlesmede tanimlanmaz.
public sealed record StokOzet(
    int DoluAdet,
    int BosAdet);

public interface IStokOzetSozlesmesi
{
    Task<StokOzet> OzetAsync(
        DbConnection baglanti,
        Guid isletmeId,
        CancellationToken iptal = default);
}
