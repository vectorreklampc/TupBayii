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

    // TBP-134 / sozlesme 2.3: Yuklendi -> Yolda — kurye yola ciktiginda
    // teslimat ve aktif denemesi (Acik -> Yolda) ayni tx'te gecer;
    // siparis tarafi cagiranin sorumlulugundadir (TeslimSonucuBildir,
    // sozlesme 2.1). Teslimat zaten Yolda ve denemesi de Yolda ise
    // replay no-op; teslimat Yolda'da ama aktif deneme yoksa
    // DENEME_YOK (Basarisiz denemeden sonra yeni deneme acilmadan
    // yola cikilamaz — DenemeTekrarla, TBP-137). Planlandi/Yuklendi
    // disindaki teslimatlar ve Yuklendi'de aktif deneme yokluğu da
    // kararli TESLIMAT_DURUM/DENEME_YOK ret kodu uretir.
    Task<TeslimatOzet> YolaCikAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid gorevId,
        DateTimeOffset simdi,
        CancellationToken iptal = default);

    // TBP-135 / sozlesme 2.4 adim 5: Yolda -> TeslimEdildi — deneme
    // teslim kaniti (alinan bos adet + kurye notu) ve teslimat durumu
    // ayni tx'te yazilir. Stok hareketleri, emanet ve tahsilat
    // cagiranin sorumlulugundadir (adim 2-4). Teslimat zaten
    // TeslimEdildi ise replay no-op olarak doner; teslimat Yolda
    // disinda ise kararli TESLIMAT_DURUM, aktif deneme Yolda degilse
    // DENEME_DURUM ret kodu firlatir.
    Task<TeslimatOzet> TeslimEtAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid gorevId,
        int alinanBosAdet,
        string? teslimNotu,
        DateTimeOffset simdi,
        CancellationToken iptal = default);

    // TBP-137 / sozlesme 2.3: BasarisizBildir — yalniz aktif (Yolda)
    // denemeyi kapali-kume neden koduyla Basarisiz yapar; teslimat
    // Yolda'da kalir, Orders'a sonuc bildirilmez, stok hareketi
    // uretilmez. Kurye karsi adimlari (DenemeTekrarla/TeslimatiKapat)
    // ayri cagrilardir. Aktif deneme zaten ayni neden koduyla
    // Basarisiz ise kararli replay olarak doner; aktif deneme yoksa
    // DENEME_YOK, teslimat bulunamazsa TESLIMAT_YOK, neden kume
    // disindaysa DENEME_NEDEN ret kodu firlatir.
    Task<TeslimatOzet> BasarisizBildirAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid gorevId,
        string nedenKodu,
        string? notMetni,
        DateTimeOffset simdi,
        CancellationToken iptal = default);

    // TBP-137 / sozlesme 2.3: DenemeTekrarla — yalniz teslimat
    // Yolda'dayken ve aktif deneme yokken gecerlidir; ayni teslimat
    // altinda yeni deneme Acik acilir (sira = en buyuk sira + 1).
    // Basarisiz deneme terminal kalir — retry yeni denemedir.
    // Teslimat terminal ise (TeslimEdildi|Basarisiz) veya Yolda
    // disindaysa kararli TESLIMAT_DURUM + currentState, aktif deneme
    // varsa DENEME_AKTIF ret kodu firlatir.
    Task<TeslimatOzet> DenemeTekrarlaAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid gorevId,
        DateTimeOffset simdi,
        CancellationToken iptal = default);

    // TBP-137 / sozlesme 2.3: TeslimatiKapat — teslimati Yolda'dan
    // terminale (Basarisiz) kapatir; "vazgec/tekrar denenmeyecek" is
    // kararidir. Siparis/gorev tarafi cagiranin sorumlulugundadir
    // (TeslimSonucuBildir(Basarisiz) ayni tx'te). Aktif deneme varken
    // kapama DENEME_AKTIF ret kodu uretir — once BasarisizBildir veya
    // deneme iptali gerekir. Teslimat zaten Basarisiz ise kararli
    // replay; TeslimEdildi ise TESLIMAT_DURUM ret kodu firlatir.
    Task<TeslimatOzet> TeslimatiKapatAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid gorevId,
        DateTimeOffset simdi,
        CancellationToken iptal = default);

    // TBP-137 / sozlesme 3 iptal agaci: gorev/siparis iptalinde (varsa)
    // acik denemeyi IptalEdildi yapar. Teslimat yoksa veya aktif deneme
    // yoksa no-op doner — iptal agaci "varsa" semantigi tasir. Stok
    // hareketi veya sonuc bildirimi uretmez.
    Task DenemeIptalEtAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid gorevId,
        DateTimeOffset simdi,
        CancellationToken iptal = default);

    // TBP-138 / sozlesme 2.5 + SOT-DEL-001: arac-turu donus kapanis
    // kaydi — goreve bagli teslimatin iade kapanisini write-once
    // yazar. Teslimat yoksa (gorev yukle oncesi terminal yapilmissa)
    // no-op doner; yazilmis kapanis icin kararli replay. Durum
    // kumesine dokunmaz — iade kapanisi teslimat yasam dongusunden
    // ayri reconcile kaynagidir.
    Task IadeKapatAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid gorevId,
        DateTimeOffset simdi,
        CancellationToken iptal = default);

    // Gorev'e bagli teslimatin salt-okur ozeti — orkestrasyon replay
    // kontrolu icin (gorev Tamamlandi ise teslimat zaten TeslimEdildi).
    // Bulunamayan teslimat TESLIMAT_YOK ret kodu firlatir.
    Task<TeslimatOzet> TeslimatGetirByGorevAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid gorevId,
        CancellationToken iptal = default);
}
