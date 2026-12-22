using System.Data.Common;

namespace TupBayiProje.Moduller.Sales.Sozlesmeler;

// TBP-181 / SOT-SAL-001 + SOT-REP-001: gunluk satis rapor
// projection'inin okuma contract'i — sahiplik satista kalir; rapor
// satiri yalniz sahip domain'in contract'indan beslenir. Yalniz okur:
// cagiranin baglantisi uzerinde calisir, transaction istemez, domain
// state'ini degistirmez. Donen satirlar projection'dir; authoritative
// satis kaydi SOT-SAL-001'de kalir.
public sealed record SatisGunlukRaporSatiri(
    DateOnly IsGunu,
    int TamamlananAdet,
    decimal TamamlananTutar,
    decimal NakitTutar,
    decimal KartTutar,
    decimal BankaTutar,
    decimal CariTutar,
    int IptalAdet,
    decimal IptalTutar,
    int TersAdet,
    decimal TersTutar);

public sealed record SatisGunlukRaporSonucu(
    IReadOnlyList<SatisGunlukRaporSatiri> Satirlar,
    // Projection'in son beslendigi kaynak satir gecis zamani; tenant'ta
    // hic kova yoksa null (isteyen taraf RAPOR_KAYNAK_YOK'a cevirir).
    DateTimeOffset? KaynakVersiyon);

public interface ISatisRaporSozlesmesi
{
    // [baslangic, bitis] kapanisli gun araligi; cagiran aralik
    // sinirini zorlar.
    Task<SatisGunlukRaporSonucu> GunlukListeAsync(
        DbConnection baglanti,
        Guid isletmeId,
        DateOnly baslangic,
        DateOnly bitis,
        CancellationToken iptal = default);
}
