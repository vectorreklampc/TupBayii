using System.Data.Common;

namespace TupBayiProje.Moduller.Fleet.Sozlesmeler;

// TBP-132 / SOT-FLT-002 + sozlesme 1/2.2: kurye + arac atama uygunluk
// sonucunun sahibi Fleet'tir. Owner-call kalibi: cagiran (Orders) kendi
// tenant-DB baglanti + transaction'ini acar ve gecirir; implementasyon
// ayni tx icinde salt-okunur sorgu yapar — kendi baglami yoktur,
// boylece sonuc cagiranin tek commit sinirina katilir.
//
// Neden kodlari (kapali kume):
//   ARAC_YOK               — arac kaydi yok
//   ARAC_PASIF             — arac pasiflestirilmis
//   ARAC_KAPASITE_YETERSIZ — kapasite_kg < gerekliKapasiteKg
//   KURYE_ATAMA_YOK        — kuryenin isletmede aktif sube atamasi yok
public sealed record AracUygunlukSonucu(bool Uygun, string? NedenKodu);

public interface IAracUygunlukSozlesmesi
{
    Task<AracUygunlukSonucu> UygunlukSorgulaAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid kuryeId,
        Guid aracId,
        decimal gerekliKapasiteKg,
        CancellationToken iptal = default);
}
