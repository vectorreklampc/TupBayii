using System.Data.Common;

namespace TupBayiProje.Moduller.Accounting.Sozlesmeler;

// TBP-136 / SOT-ACC-001 + Siparis-Teslimat-Filo sozlesmesi 2.4 adim 4:
// teslimatta tahsilatin cari etkisini yalniz bu contract uretir —
// diger moduller Accounting'in baglamina veya tablolarina dogrudan
// erisemez. baglanti + islem cagiranin actigi tek NpgsqlConnection +
// transaction'dir; implementasyon kendi baglamini ayni tx'e enlist
// eder, boylece posting cagiranin tek commit sinirina katilir.
//
// Posting semantigi satis ile aynidir (INV-FIN-001 brut ayrim):
// siparisin tahmini toplami musteriye BRUT Borc kaydi olarak yazilir
// (vade_tarihi musteri kredi sartindan posting aninda hesaplanir);
// kurye tarafindan tahsil edilen satirlar tek tek Alacak etkisi
// uretir. Net cari etki tanim geregi genel_toplam - tahsilatlar'dir.
// Limit kontrolu posting ile ayni transaction'da yapilir; asimda
// isletme politikasi onay zorluyorsa kararli KREDI_LIMIT_ASIMI
// firlatilir.
public interface ITeslimatTahsilatSozlesmesi
{
    // Teslimat tahsilat posting'ini verilen conn+tx'e yazar; yazilan
    // Borc kaydinin kimligini dondurur. teslimatId idempotency
    // anahtarlarinin deterministik kalibina girer
    // ('tahsilat:{teslimatId}:borc' ve 'tahsilat:{teslimatId}:{sira}'
    // — sozlesme 2.4 'tahsilat:{deliveryId}' turetilmis anahtari);
    // tekrar posting ikinci etki uretmez. Tahsilat satirlari pozitif
    // tutar tasir ve toplami genel toplami asamaz; aksi kararli ret.
    Task<Guid> TeslimatTahsilatYazAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid musteriId,
        Guid teslimatId,
        string belgeNo,
        decimal genelToplam,
        IReadOnlyList<CariTahsilatSatiri> tahsilatlar,
        bool krediLimitAsimiReddedilir,
        DateTimeOffset simdi,
        CancellationToken iptal = default);
}
