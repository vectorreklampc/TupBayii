using System.Data.Common;

namespace TupBayiProje.Moduller.Accounting.Sozlesmeler;

// SOT-ACC-002 / TBP-145 (sozlesme §2.4): operasyonel gider kaydinin
// sahiplik contract'i. Owner-call: cagiran tenant-DB baglanti +
// transaction'i acar; gider kaydi + kasa GiderOdemesi cikis hareketi
// ayni commit'te yasar (INV-FIN-003). Baska modul gider tablosuna
// dogrudan yazamaz.
//
// Yetki (§2.4): gider yazimi isletme operasyon ayarlarinin varligini
// ister; politika satiri yoksa fail-closed 'GIDER_YETKI' ile
// reddedilir (P09/P10 kalibi). 'Diger' turu aciklama zorunludur.
//
// Idempotency (§4): anahtar intent'ten gelir; ayni anahtar + ayni
// icerik replay, farkli icerik IDEMPOTENCY_CONFLICT uretir.
public interface IGiderSozlesmesi
{
    // Gider kaydi + kasa cikisi tek tx'te. Kasada acik vardiya
    // zorunludur (§2.1); vardiya yoksa VARDIYA_YOK.
    Task<GiderSonucu> GiderYazAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid kasaId,
        string giderTuru,
        decimal tutar,
        string? aciklama,
        Guid kaydedenKullaniciId,
        string idempotencyAnahtari,
        DateTimeOffset kayitZamani,
        CancellationToken iptal = default);

    // Bagli ters kasa hareketi + gider iptali tek tx'te (INV-FIN-002).
    // Zaten iptal edilmis kayit icin ikinci cagri etkisiz replay'dir.
    Task GiderTersYazAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid giderId,
        Guid iptalEdenKullaniciId,
        DateTimeOffset kayitZamani,
        CancellationToken iptal = default);

    // Kasa+gun bazli gider listesi — gun sonu/rapor okumasi icin.
    Task<IReadOnlyList<GiderSatiri>> GiderListeleAsync(
        DbConnection baglanti,
        DbTransaction? islem,
        Guid isletmeId,
        Guid kasaId,
        DateOnly isGunu,
        CancellationToken iptal = default);
}

public sealed record GiderSonucu(Guid Id);

public sealed record GiderSatiri(
    Guid Id,
    Guid KasaId,
    Guid VardiyaId,
    string Turu,
    decimal Tutar,
    string? Aciklama,
    string Durum,
    string IdempotencyAnahtari,
    Guid KaydedenKullaniciId,
    DateOnly IsGunu,
    DateTimeOffset KayitZamani);
