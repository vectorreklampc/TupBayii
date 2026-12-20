using System.Data.Common;

namespace TupBayiProje.Moduller.Accounting.Sozlesmeler;

// SOT-ACC-002 / TBP-146 (sozlesme §2.6): beklenen kasa mutabakatinin
// sahiplik contract'i. Gun sonu sayim/fark/onay akisi (SayimYaz,
// FarkOnayla, GunKapat) TBP-147'de bu contract'a eklenir — bu surum
// yalniz ledger-turetimli okuma yuzeyini tasir. Beklenen tutar defter
// uzerinden turetilir (§2.6); fiziksel nakit disindaki odeme
// yontemleri beklenen'e girmez, ayri kirilim olarak raporlanir.
public interface IGunSonuSozlesmesi
{
    // Kasa + is gunu bazli beklenen mutabakat ozeti — vardiyali ve
    // vardiyasiz (SatisTahsilat istisnasi) satirlarin tamamini kapsar.
    // BeklenenNakit: turu SayimFarki haric ve odeme_turu NULL/Nakit
    // olan satirlarin net Giris-Cikis toplami (AcilisDevir tek Giris
    // satiridir — cift sayilmaz). Kart/Banka toplamlari beklenen
    // disindadir; yontem kirilimi olarak net dondurulur (ters
    // satirlari orijinalini cikarir). Negatif deger legallir.
    Task<BeklenenKasaSonucu> BeklenenKasaAsync(
        DbConnection baglanti,
        DbTransaction? islem,
        Guid isletmeId,
        Guid kasaId,
        DateOnly isGunu,
        CancellationToken iptal = default);

    // TBP-147 (sozlesme §2.6 adim 1-2): sayim kaydini atomik claim eder —
    // (kasa, is_gunu) unique. Beklenen fiziksel nakit defterden turetilip
    // write-once snapshot'lanir; fark = sayilan - beklenen. fark != 0 ve
    // isletme_operasyon_ayarlari.gun_sonu_fark_onayi_zorunlu ise kayit
    // FarkOnayiBekliyor, aksi halde Acik acilir. Ayar satiri yoksa
    // fail-closed GUN_SONU_YETKI. Replay: ayni sayilanTutar ayni kaydi
    // dondurur; acik kayitta farkli tutar GUN_SONU_IDEMPOTENCY_CONFLICT,
    // kapali kayitta farkli tutar GUN_KAPALI reddeder. Kasa yok/pasifse
    // KASA_YOK / KASA_UYGUNSUZ.
    Task<GunSonuSonucu> SayimYazAsync(
        DbConnection baglanti,
        DbTransaction? islem,
        Guid isletmeId,
        Guid kasaId,
        DateOnly isGunu,
        decimal sayilanTutar,
        Guid sayimYapanKullaniciId,
        CancellationToken iptal = default);

    // §2.6 adim 2-3: Acik kaydi tek adimda Kapali'ya ceker. Kapanis
    // aninda (durum Kapali'dan once, ayni tx icinde): fark != 0 ise
    // 'gun-sonu-fark:{kasaId}:{isGunu}' anahtarli SayimFarki hareketi
    // deftere yazilir (yon farka gore) ve o (kasa, is_gunu)'nin acik
    // vardiyalari Kapali'ya cekilir. Sayim yapilmamissa GUN_SONU_YOK;
    // FarkOnayiBekliyor iken GUN_SONU_ONAY_GEREKLI; Kapali iken replay
    // (kayit dondurulur).
    Task<GunSonuSonucu> GunKapatAsync(
        DbConnection baglanti,
        DbTransaction? islem,
        Guid isletmeId,
        Guid kasaId,
        DateOnly isGunu,
        Guid kapanisiYapanKullaniciId,
        CancellationToken iptal = default);

    // §2.6 adim 2-3 + §4: FarkOnayiBekliyor kaydi Kapali'ya ceker; ayni
    // kapanis yan etkileri GunKapat ile aynidir. Onay sayimi yapandan
    // farkli kullanici ister — ayni kullanici FARK_ONAY_YETKI alir.
    // Acik/Kayit yok iken GUN_SONU_DURUM / GUN_SONU_YOK; Kapali iken
    // replay.
    Task<GunSonuSonucu> FarkOnaylaAsync(
        DbConnection baglanti,
        DbTransaction? islem,
        Guid isletmeId,
        Guid kasaId,
        DateOnly isGunu,
        Guid onaylayanKullaniciId,
        CancellationToken iptal = default);
}

// Gun sonu mutabakat sonucu — sayim + beklenen + fark + odeme yontemi
// kirilimi. KartToplami/BankaToplami beklenen fiziksel kasanin
// disindadir; gun sonu ozetinde ayri raporlanir (§2.6 adim 1).
public sealed record GunSonuSonucu(
    Guid Id,
    Guid KasaId,
    DateOnly IsGunu,
    decimal SayilanTutar,
    decimal BeklenenNakit,
    decimal KartToplami,
    decimal BankaToplami,
    decimal Fark,
    string Durum);

// Mutabakat ozeti — BeklenenNakit fiziksel kasanin beklenen icerigi;
// KartToplami/BankaToplami ayni gun icin fiziksel disi yontemlerin
// net tahsilat toplamidir.
public sealed record BeklenenKasaSonucu(
    decimal BeklenenNakit,
    decimal KartToplami,
    decimal BankaToplami);
