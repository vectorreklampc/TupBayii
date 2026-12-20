using System.Data.Common;

namespace TupBayiProje.Moduller.Accounting.Sozlesmeler;

// TBP-144 / SOT-ACC-002 (sozlesme §2.3): musteri tahsilati tek logical
// operation'dir — cari Alacak + kasa MusteriTahsilat Giris + TAH-*
// makbuz kaydi cagiranin actigi conn+tx icinde ayni commit'te yazilir;
// herhangi bir adim duserse tumu rollback olur (INV-FIN-003). Odeme
// turu kapali kumedir ('Nakit', 'Kart', 'Banka'); 'Cari' veya bilinmeyen
// deger TAHSILAT_TUR ret koduyla reddedilir (mahsup akisi sozlesme §5
// defer). TAH-* belge no IBelgeNumaraSozlesmesi'nden ayni tx'te uretilir
// (BelgeTuru.Tahsilat; {onek}-{yil:D4}-{sira:D6}).
//
// Vardiya cozumleme sahip-call'dir: cagiran kasaId verir, implementasyon
// kasanin acik vardiyasini bulur; yoksa VARDIYA_YOK (§2.1). Idempotency
// anahtari client uretir — ayni anahtar + ayni icerik replay (ayni
// tahsilat ve ayni TAH-*), farkli icerik IDEMPOTENCY_CONFLICT (§4).
public interface IMusteriTahsilatSozlesmesi
{
    // Tahsilat makbuzunu verilen conn+tx'e yazar; tahsilat kimligi ve
    // uretilen TAH-* belge numarasini dondurur.
    Task<TahsilatSonucu> TahsilatYazAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid musteriId,
        Guid kasaId,
        decimal tutar,
        string odemeTuru,
        Guid kaydedenKullaniciId,
        string idempotencyAnahtari,
        DateTimeOffset kayitZamani,
        CancellationToken iptal = default);

    // Tamamlanmis tahsilati iptal eder: bagli ters cari kayit +
    // ters kasa hareketi + IptalEdildi isareti ayni tx'te (INV-FIN-002).
    // IptalEdildi tahsilat icin replay no-op'tur; vardiya kapanmissa
    // ters kasa satiri VARDIYA_DURUM ile reddedilir.
    Task TahsilatTersYazAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid tahsilatId,
        Guid iptalEdenKullaniciId,
        DateTimeOffset kayitZamani,
        CancellationToken iptal = default);

    // Kasa + is gunune gore tahsilat makbuzlarini sirali okur.
    Task<IReadOnlyList<TahsilatSatiri>> TahsilatListeleAsync(
        DbConnection baglanti,
        DbTransaction? islem,
        Guid isletmeId,
        Guid kasaId,
        DateOnly isGunu,
        CancellationToken iptal = default);
}

public sealed record TahsilatSonucu(Guid Id, string BelgeNo);

public sealed record TahsilatSatiri(
    Guid Id,
    Guid MusteriId,
    Guid KasaId,
    Guid VardiyaId,
    decimal Tutar,
    string OdemeTuru,
    string BelgeNo,
    string Durum,
    string IdempotencyAnahtari,
    Guid KaydedenKullaniciId,
    DateOnly IsGunu,
    DateTimeOffset KayitZamani);
