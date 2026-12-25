using System.Data.Common;

namespace TupBayiProje.Moduller.Pricing.Sozlesmeler;

// SOT-PRI-001 + Siparis-Teslimat-Filo sahiplik sozlesmesi 1 (TBP-131):
// aktif fiyat cozumu Pricing'in tek authoritative yuzeyidir — siparis ve
// ileride diger yazma akislari kalem fiyatini client beyanindan degil bu
// contract'tan alir (fiyat backend'de authoritative'dir).
// baglanti + islem cagiranin actigi tek NpgsqlConnection + transaction'dir;
// cozumleme ayni tx icinde okunur, boylece snapshot karari cagiranin
// rollback'iyle birlikte gorunmez olur.
public enum FiyatKaynakTuru
{
    // Aktif urun liste fiyati (urun_fiyat_kaydi'nin en yeni kaydi)
    Liste = 1,

    // Musteri ozel fiyati (musteri_ozel_fiyat_kaydi'nin en yeni kaydi);
    // varsa liste fiyatini her zaman ezer.
    MusteriOzel = 2,
}

// Tek kalem icin cozulmus fiyat snapshot'i. KaynakId hangi fiyat
// kaydindan uretildigini belgeler (audit izi; FK tasimaz — kayitlar
// append-only tutulur ve snapshot bagimi metinsel kalir).
public sealed record FiyatCozumu(
    decimal BirimFiyat,
    FiyatKaynakTuru KaynakTuru,
    Guid KaynakId);

public interface IFiyatCozumlemeSozlesmesi
{
    // musteri + urun icin aktif fiyat cozumu: musteri ozel kaydinin en
    // yeni satiri varsa o, yoksa urun fiyat kaydinin en yeni satiri.
    // Iki tabloda da kayit yoksa kararli FIYAT_YOK koduyla reddedilir.
    Task<FiyatCozumu> CozAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid musteriId,
        Guid urunId,
        CancellationToken iptal = default);

    // TBP-270: katalog gosterimi icin aktif liste fiyatlari; fiyati olmayan
    // urun sonucta yer almaz. Yalniz gosterimdir — yazma akislari CozAsync
    // ile kendi transaction'inda yeniden cozer.
    Task<IReadOnlyDictionary<Guid, decimal>> ListeFiyatlariAsync(
        DbConnection baglanti,
        Guid isletmeId,
        IReadOnlyCollection<Guid> urunIdleri,
        CancellationToken iptal = default);
}
