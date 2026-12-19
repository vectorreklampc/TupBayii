using System.Data.Common;

namespace TupBayiProje.Moduller.Delivery.Sozlesmeler;

// TBP-133 / SOT-DEL-001 + Siparis-Teslimat-Filo sozlesmesi 1/2.3/2.5:
// teslimat state'inin sahibi Delivery'dir. Owner-call kalibi: cagiran
// (Orders) kendi tenant-DB baglanti + transaction'ini acar ve gecirir;
// implementasyon ayni tx'e kendi baglamini enlist eder — yazilari
// cagiranin tek commit sinirina katilir.
// Durum sozlesmeye string olarak acilir (Sozlesmeler projesi Domain'e
// referans vermez); kapali kume Delivery.Domain.TeslimatDurumu'dur.
public sealed record TeslimatOzet(
    Guid Id,
    Guid IsletmeId,
    Guid SiparisId,
    Guid GorevId,
    string Durum);

public interface ITeslimatSozlesmesi
{
    // teslimat:{siparisId} turetilmis anahtariyla get-or-create:
    // teslimat yoksa Planlandi olusturur; varsa mevcut teslimati
    // degistirmeden dondurur (replay). Siparis basina tek teslimat
    // ux_teslimat_siparis ile zorlanir — retry ayni teslimat altinda
    // reconcile edilir (sozlesme 2.3 / SOT-DEL-002).
    Task<TeslimatOzet> TeslimatiBaslatAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid siparisId,
        Guid gorevId,
        DateTimeOffset simdi,
        CancellationToken iptal = default);

    // Planlandi -> Yuklendi: yukleme tamamlandiginda teslimati Yuklendi
    // yapar. Teslimat zaten Yuklendi ise replay no-op olarak doner;
    // Yolda/TeslimEdildi/Basarisiz durumlarda kararli TESLIMAT_DURUM
    // ret kodu firlatir. Bulunamayan teslimat TESLIMAT_YOK.
    Task<TeslimatOzet> YuklemeyiTamamlaAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid teslimatId,
        DateTimeOffset simdi,
        CancellationToken iptal = default);
}
