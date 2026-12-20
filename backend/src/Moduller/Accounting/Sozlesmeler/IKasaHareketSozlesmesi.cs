using System.Data.Common;

namespace TupBayiProje.Moduller.Accounting.Sozlesmeler;

// SOT-ACC-002 / TBP-143 (sozlesme §2.2): kasa hareket ledger'inin sahiplik
// contract'i. Owner-call: cagiran tenant-DB baglanti + transaction'i acar,
// sahip contract'i o tx icinde cagirir — kasa satirlari cagiranin logical
// operation'iyla ayni commit'te yasar (INV-FIN-003). Baska modul
// kasa_hareket'e dogrudan yazamaz. Hareket turu Accounting'in kapali
// kuralidir — cagiran yalniz semantik komutu ve parametrelerini verir
// (IStokHareketSozlesmesi kalibi).
//
// Idempotency (INV-FIN-004): anahtar cagiranin deterministik
// anahtaridir; ayni anahtar + ayni icerik replay, farkli icerik
// IDEMPOTENCY_CONFLICT uretir.
public interface IKasaHareketSozlesmesi
{
    // Satis odemesinin kasa etkisi — sozlesme §2.5. Tek vardiyasiz
    // yazim istisnasidir: vardiyaId null gecilebilir. odemeTuru kapali
    // kumedir (Nakit/Kart/Banka — §2.2): Kart/Banka satirlari beklenen
    // fiziksel kasanin disinda kalir, yalniz yontem kirilimi tasir.
    Task<Guid> SatisTahsilatYazAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid kasaId,
        Guid? vardiyaId,
        decimal tutar,
        string odemeTuru,
        string? belgeNo,
        string idempotencyAnahtari,
        DateTimeOffset kayitZamani,
        CancellationToken iptal = default);

    // Musteri makbuzunun nakit etkisi — sozlesme §2.3 (vardiya zorunlu).
    // odemeTuru kapali kumedir (Nakit/Kart/Banka — §2.2).
    Task<Guid> MusteriTahsilatYazAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid kasaId,
        Guid vardiyaId,
        decimal tutar,
        string odemeTuru,
        string? belgeNo,
        string idempotencyAnahtari,
        DateTimeOffset kayitZamani,
        CancellationToken iptal = default);

    // Operasyonel giderin kasa cikisi — sozlesme §2.4 (vardiya zorunlu).
    Task<Guid> GiderOdemeYazAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid kasaId,
        Guid vardiyaId,
        decimal tutar,
        string? belgeNo,
        string? aciklama,
        string idempotencyAnahtari,
        DateTimeOffset kayitZamani,
        CancellationToken iptal = default);

    // Aciklanabilir manuel giris/cikis — KasayaGiris / KasadanCikis
    // turleri (yetki ister, §2.2); vardiya zorunlu.
    Task<Guid> ManuelHareketYazAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid kasaId,
        Guid vardiyaId,
        bool girisMi,
        decimal tutar,
        string aciklama,
        string idempotencyAnahtari,
        DateTimeOffset kayitZamani,
        CancellationToken iptal = default);

    // Gun sonu sayim farkinin defter etkisi — yalniz gun-sonu akisi
    // cagirir (§2.6); yon fark isaretine gore verilir.
    Task<Guid> SayimFarkiYazAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid kasaId,
        Guid? vardiyaId,
        bool girisMi,
        decimal tutar,
        string idempotencyAnahtari,
        DateTimeOffset kayitZamani,
        CancellationToken iptal = default);

    // Satis koprusu icin kasa baglami cozumu — sozlesme §2.5. kasaId
    // cagiranin POS/kasa context'inden acik verilir; sahip secim
    // yapmaz, yalniz dogrular: kasa yoksa KASA_YOK, pasif veya
    // verilen subeId ile uyumsuzsa KASA_UYGUNSUZ uretir. Kasa ve
    // (varsa) acik vardiya FOR UPDATE kilitlenir — donen vardiya
    // kimligi ayni tx icindeki SatisTahsilat yazimlarina tasinarak
    // kapanis yarisi serilestirilir. Acik vardiya yoksa null doner
    // (satis bloklanmaz, vardiyasiz istisna §2.5).
    Task<Guid?> KasaBaglamCozAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid kasaId,
        Guid subeId,
        CancellationToken iptal = default);

    // Bagli ters satir (INV-FIN-002) — bir kayit en fazla bir kez
    // terslenir; ikinci cagri mevcut tersi replay eder.
    Task<Guid> TersKayitYazAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid orijinalHareketId,
        string idempotencyAnahtari,
        DateTimeOffset kayitZamani,
        CancellationToken iptal = default);

    // Orijinalin idempotency anahtariyla ters — cagiranin elinde hareket
    // kimligi olmadan (or. satis iptali kendi turetilmis anahtar
    // kalibini bildiginde) kullanilir. Orijinal anahtar kayitsizsa null
    // doner — etkisi hic yazilmamis kaydin tersi uretmez (or. kasaId
    // tasimayan eski satislar). Bulunursa TersKayitYazAsync ile ayni
    // tek-ters/replay kurali uygulanir.
    Task<Guid?> TersKayitAnahtarlaYazAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        string orijinalAnahtar,
        string idempotencyAnahtari,
        DateTimeOffset kayitZamani,
        CancellationToken iptal = default);

    // Kapali-donem duzeltmesi (§3 / TBP-148): gecmis gunun hatasi acik
    // gune TersKayit satiriyla, DUZ-* belge no ile yazilir; orijinal
    // kayit degismez (INV-FIN-002). TersKayitYazAsync'den farki: satir
    // orijinalin (kapanmis olabilen) vardiyasina degil kasanin o an
    // acik vardiyasina baglanir — acik vardiya yoksa vardiyasiz
    // (SayimFarki kalibi); boylece kapali vardiyanin kapanis snapshot'i
    // bozulmaz. Tek-ters/replay ve terslenemez-tur kurallari
    // TersKayitYazAsync ile aynidir.
    Task<Guid> DuzeltmeKaydiYazAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid orijinalHareketId,
        string duzeltmeBelgeNo,
        string aciklama,
        string idempotencyAnahtari,
        DateTimeOffset kayitZamani,
        CancellationToken iptal = default);

    // Kasa+gun bazli defter okumasi — beklenen kasa ve gun sonu sayimi
    // bunun uzerinden turetilir. SayimFarki satirlari da doner; beklenen
    // hesabinda haric tutulmasi cagiranin sorumlulugudur (§2.2).
    Task<IReadOnlyList<KasaHareketSatiri>> HareketListeleAsync(
        DbConnection baglanti,
        DbTransaction? islem,
        Guid isletmeId,
        Guid kasaId,
        DateOnly isGunu,
        CancellationToken iptal = default);
}

// Defter okuma satiri — yon/turu DB'deki varchar karistigini tasir;
// kapali kume tanimi Accounting.Domain tarafindadir.
public sealed record KasaHareketSatiri(
    Guid Id,
    Guid KasaId,
    Guid? VardiyaId,
    string Yon,
    decimal Tutar,
    string Turu,
    string? OdemeTuru,
    string? BelgeNo,
    string? Aciklama,
    string IdempotencyAnahtari,
    Guid? TersKayitId,
    DateOnly IsGunu,
    DateTimeOffset KayitZamani);
