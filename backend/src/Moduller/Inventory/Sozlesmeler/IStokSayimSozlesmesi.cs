using System.Data.Common;

namespace TupBayiProje.Moduller.Inventory.Sozlesmeler;

// TBP-138 / Siparis-Teslimat-Filo sozlesmesi 2.5 + SOT-INV-004:
// arac-turu donus sayiminin sahibi Inventory'dir. Cagiran (Orders)
// kendi tenant-DB baglanti + transaction'ini acar ve gecirir;
// implementasyon ayni tx icinde lokasyon bakiyelerini okur ve fark
// varsa sayim tutanagi olusturur — tutanagin onay/uygulama akisi
// (SayimFarkDuzeltme hareketleri) mevcut sayim is akisiyla ayri
// giderilir; bu cagri fark hareketi yazmaz, yalniz tutanagi acar.
public interface IStokSayimSozlesmesi
{
    // Iade sayimi kalemi: tur donusunde sayilan fiziksel miktar.
    // sistemMiktari implementasyon tarafindan lokasyon projection'indan
    // snapshot'lanir — cagiran beklenen bakiye vermez, yalniz saydigini
    // bildirir.
    public sealed record IadeSayimKalemi(Guid TupTuruId, bool DoluMu, int SayilanMiktar);

    // Lokasyonda (arac) iade sayimi tutanagi acar. Fark yoksa
    // (sayilan = sistem tum kalemlerde) tutanak acilmaz ve null
    // doner; farkli kalem varsa tum farkli satirlari iceren tek bir
    // Acik tutanak olusturulur ve kimligi doner. Idempotency cagiranin
    // sorumlulugundadir — ayni iade icin ikinci tutanak bu contract'ta
    // engellenmez (iade kapanisi idempotent oldugundan ikinci cagri
    // dogal olarak gelmez).
    Task<Guid?> IadeSayimiKaydetAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid lokasyonId,
        IReadOnlyList<IadeSayimKalemi> kalemler,
        string? gerekce,
        CancellationToken iptal = default);
}
