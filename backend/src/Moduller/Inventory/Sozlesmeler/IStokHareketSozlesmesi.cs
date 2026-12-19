using System.Data.Common;

namespace TupBayiProje.Moduller.Inventory.Sozlesmeler;

// SOT-INV-002 sahip yazma sozlesmesi (TBP-119 / Satis-POS sozlesmesi
// 2.3): diger moduller stok etkisini yalniz bu contract uzerinden
// uretir; Inventory'nin baglamina veya tablolarina dogrudan erisemez.
// baglanti + islem cagiranin actigi tek NpgsqlConnection +
// transaction'dir — implementasyon kendi baglamini ayni tx'e enlist
// eder; boylece sahip yazilari cagiranin tek commit sinirina katilir.
// Hareket turu ve taraf durumlari Inventory'nin kapali kurallaridir —
// cagiran yalniz semantik komutu ve parametrelerini verir.
public interface IStokHareketSozlesmesi
{
    // Dolu tup teslimi: arac Dolu -> musteri Dolu
    // (AractanMusteriyeTeslim; SOT-INV-002 / Figma 7:609).
    // hareketAnahtari cagiranin deterministik anahtaridir
    // ('satis:{satisId}:{kalemSira}' kalibi) — tekrar yazim veri
    // katmaninda reddedilir.
    Task<Guid> TeslimYazAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid tupTuruId,
        Guid aracLokasyonId,
        Guid musteriLokasyonId,
        int miktar,
        string hareketAnahtari,
        CancellationToken iptal = default);

    // Bos iade alimi: musteri Dolu -> arac Bos (MusteridenBosAlim;
    // SOT-INV-002 / sozlesme 2.3-2.5 — musterinin dolu emaneti duser,
    // araca bos girer; parasal etki uretmez). hareketAnahtari
    // cagiranin deterministik anahtaridir
    // ('satis:{satisId}:{kalemSira}:iade' kalibi).
    Task<Guid> BosIadeYazAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid tupTuruId,
        Guid musteriLokasyonId,
        Guid aracLokasyonId,
        int miktar,
        string hareketAnahtari,
        CancellationToken iptal = default);

    // Arac yukleme: depo -> arac transferi (DepodanAraca;
    // SOT-INV-002 / Siparis-Teslimat-Filo sozlesmesi 2.5). Iki tarafta
    // da tup durumu doluMu ile aynidir; yeterli depo stoğu sahibin
    // bakiye kisitiyla zorlanir — yetersizde cagri ve dolayisiyla
    // cagiranin transaction'i rollback olur. hareketAnahtari cagiranin
    // deterministik anahtaridir ('yukle:{teslimatId}:{sira}' kalibi).
    Task<Guid> YuklemeYazAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid tupTuruId,
        Guid depoLokasyonId,
        Guid aracLokasyonId,
        bool doluMu,
        int miktar,
        string hareketAnahtari,
        CancellationToken iptal = default);

    // Arac bosaltma: arac -> depo transferi (AractanDepoya;
    // SOT-INV-002 / Siparis-Teslimat-Filo sozlesmesi 2.5). Iade
    // kapanisinin fiziksel yuzu — gorev/teslimat kapanis kaydi
    // cagiranin sorumlulugudur. hareketAnahtari cagiranin
    // deterministik anahtaridir ('bosalt:{gorevId}:{sira}' kalibi).
    Task<Guid> BosaltmaYazAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid tupTuruId,
        Guid aracLokasyonId,
        Guid depoLokasyonId,
        bool doluMu,
        int miktar,
        string hareketAnahtari,
        CancellationToken iptal = default);

    // Ters kayit: orijinal hareketin kaynak/hedef taraflari yer
    // degistirilmis TersKayit turunde satir yazar — ledger etkisi
    // ters satirla geri alinir (INV-STK-004 kayit-koruma; orijinal
    // hareket mutasyona ugramaz). orijinalHareketAnahtari ile
    // (isletme_id, hareket_anahtari) tekilinde bulunur; bulunamazsa
    // kararli STOK_TERS hatasi firlatilir. Orijinalin zaten bir ters
    // kaydi varsa veya orijinalin kendisi bir ters kayitsa cagri
    // reddedilir (ters-in-tersi yasak). tersAnahtari cagiranin
    // deterministik anahtaridir ('satis-ters:{orijinalId}:{sira}'
    // kalibi) — tekrar yazim veri katmaninda reddedilir.
    Task<Guid> TersHareketYazAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        string orijinalHareketAnahtari,
        string tersAnahtari,
        DateTimeOffset simdi,
        CancellationToken iptal = default);
}
