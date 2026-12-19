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
}
