using System.Data.Common;

namespace TupBayiProje.Moduller.Accounting.Sozlesmeler;

// TBP-180 / SOT-ACC-001/002 + Rapor-ve-Bildirim sozlesmesi 2-3-4:
// cari ve kasa ledger'inin sahibi Accounting'dir; dashboard ozeti
// mevcut RaporKasaGun ve RaporCariBakiye projection'larindan okur.
// kaynakZamani projection'in GuncellemeZamani/SonKayitZamani
// damgasidir — cagiran bunu yanitin kaynakVersiyon damgasi olarak
// kullanir (sozlesme 4; projection-backed bilesen damgasi kaynaktan
// gelir). Yalniz okur; state degistirmez.
public sealed record FinansOzet(
    DateOnly? SonIsGunu,
    decimal NakitGiris,
    decimal NakitCikis,
    decimal KartToplam,
    decimal BankaToplam,
    int KasaGunSatirSayisi,
    decimal CariNetBakiye,
    int CariMusteriSayisi,
    DateTimeOffset? KaynakZamani);

public interface IFinansOzetSozlesmesi
{
    // Son is gunu satiri: isletmenin en yeni RaporKasaGun kaydi;
    // projection hic uretmediyse SonIsGunu null ve parasal alanlar 0
    // doner — bos veri hata degildir.
    Task<FinansOzet> OzetAsync(
        DbConnection baglanti,
        Guid isletmeId,
        CancellationToken iptal = default);
}
