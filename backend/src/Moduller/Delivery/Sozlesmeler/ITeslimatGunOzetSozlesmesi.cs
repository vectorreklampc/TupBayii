using System.Data.Common;

namespace TupBayiProje.Moduller.Delivery.Sozlesmeler;

// TBP-180 / SOT-DEL-001 + Rapor-ve-Bildirim sozlesmesi 2-3: teslimat
// state'inin sahibi Delivery'dir; dashboard ozeti yalniz bu query
// contract'i uzerinden okunur. Durum adlari sozlesmeye string yerine
// acik alanlar olarak acilir — kapali kume TeslimatDurumu'dur,
// cagiran serbest durum adi uretezmez. Yalniz okur; state degistirmez.
public sealed record TeslimatGunOzet(
    int BekleyenAdet,
    int YuklenenAdet,
    int YoldaAdet,
    int TeslimEdilenAdet,
    int BasarisizAdet);

public interface ITeslimatGunOzetSozlesmesi
{
    // TeslimEdilenAdet ve BasarisizAdet, gun (Europe/Istanbul is gunu)
    // icin performans raporuyla ayni projection'dan gelir; acik
    // durumlar gunden bagimsiz anlik sayimdir.
    Task<TeslimatGunOzet> GunlukOzetAsync(
        DbConnection baglanti,
        Guid isletmeId,
        DateOnly gun,
        CancellationToken iptal = default);
}
