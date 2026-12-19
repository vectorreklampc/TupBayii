using System.Data.Common;

namespace TupBayiProje.Moduller.Accounting.Sozlesmeler;

// SOT-ACC-001 sahip yazma sozlesmesi (TBP-120 / Satis-POS sozlesmesi
// 2.3-2.4): satis tamamlamanin cari etkisini yalniz bu contract uretir —
// diger moduller Accounting'in baglamina veya tablolarina dogrudan
// erisemez. baglanti + islem cagiranin actigi tek NpgsqlConnection +
// transaction'dir; implementasyon kendi baglamini ayni tx'e enlist
// eder, boylece posting cagiranin tek commit sinirina katilir.
//
// Posting semantigi (sozlesme 2.4 — INV-FIN-001 brut ayrim):
// - Satisin genel toplami musteriye BRUT Borc kaydi olarak yazilir
//   (vade_tarihi musteri kredi sartindan posting aninda hesaplanir).
// - Nakit/Kart/Banka odeme satirlari tek tek Alacak (tahsilat) etkisi
//   olarak yazilir; Cari satiri ayrica tahsilat URETMEZ — net cari
//   etkisi tanim geregi genel_toplam - tahsilatlar'dir.
// - Limit kontrolu posting ile ayni transaction'da yapilir: musteri
//   advisory lock altinda acik bakiye + net cari etki kredi limitine
//   gore degerlendirilir; asimda krediLimitAsimiReddedilir=true ise
//   kararli KREDI_LIMIT_ASIMI hatasi firlatilir (Figma 8:211).
public interface ICariSatisPostingSozlesmesi
{
    // Satis posting'ini verilen conn+tx'e yazar; yazilan Borc kaydinin
    // kimligini dondurur. satisId idempotency anahtarlarinin
    // deterministik kalibina girer ('satis-cari:{satisId}:borc' ve
    // ':tahsilat:{sira}') — tekrar posting ikinci etki uretmez.
    Task<Guid> SatisPostingYazAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid musteriId,
        Guid satisId,
        string belgeNo,
        decimal genelToplam,
        IReadOnlyList<CariTahsilatSatiri> tahsilatlar,
        bool krediLimitAsimiReddedilir,
        DateTimeOffset simdi,
        CancellationToken iptal = default);

    // Satis reversal posting'i (TBP-125 / sozlesme 3): orijinal
    // satisin 'satis-cari:{satisId}:*' anahtarli her kaydina bagli
    // ters kayit yazar — Borc<->Alacak terslenir, orijinal kayitlar
    // mutasyona ugramaz (INV-FIN-004 kayit-koruma). Ters anahtarlar
    // 'satis-ters:{satisId}:*' kalibindadir; ux_cari_ters_tek +
    // ux_cari_anahtar tekrar cagrinin ikinci etki uretmesini engeller.
    // Orijinal borc kaydi bulunamazsa kararli CARI_TERS hatasi
    // firlatilir (musterili tamamlanmis satisin posting'i eksik —
    // supheli durum, sessiz gecilmez). Yazilan ters kayit kimlikleri
    // dondurulur.
    Task<IReadOnlyList<Guid>> SatisTersPostingYazAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid musteriId,
        Guid satisId,
        DateTimeOffset simdi,
        CancellationToken iptal = default);
}

// Nakit/Kart/Banka odeme satirinin tahsilat etkisi; sira satis_odeme
// satirinin deterministik sirasidir (idempotency anahtarina girer).
public sealed record CariTahsilatSatiri(int Sira, decimal Tutar);
