using System.Data.Common;

namespace TupBayiProje.Moduller.Sales.Sozlesmeler;

// TBP-180 / SOT-SAL-001 + Rapor-ve-Bildirim sozlesmesi 2-3: satis
// state'inin sahibi Sales'tir; cross-domain rapor satiri yalniz sahip
// domainin tanimli query contract'indan beslenir. Bu sozlesme yalniz
// okur — cagiranin baglantisi uzerinde calisir, transaction istemez,
// domain state'ini degistirmez. Donen ozet rapor/projection'dir;
// authoritative satis kaydi SOT-SAL-001'de kalir.
public sealed record SatisGunOzet(
    int TamamlananAdet,
    decimal TamamlananTutar,
    int IptalAdet);

public interface ISatisGunOzetSozlesmesi
{
    // gun kapanis araligi [gun, gun+1) UTC'dir; tamamlanan sayimi
    // TamamlanmaZamani, iptal sayimi IptalZamani uzerinden yapilir.
    Task<SatisGunOzet> GunlukOzetAsync(
        DbConnection baglanti,
        Guid isletmeId,
        DateOnly gun,
        CancellationToken iptal = default);
}
