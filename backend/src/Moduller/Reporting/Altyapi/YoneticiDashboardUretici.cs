using System.Data.Common;
using TupBayiProje.Moduller.Accounting.Sozlesmeler;
using TupBayiProje.Moduller.Delivery.Sozlesmeler;
using TupBayiProje.Moduller.Inventory.Sozlesmeler;
using TupBayiProje.Moduller.Reporting.Sozlesmeler;
using TupBayiProje.Moduller.Sales.Sozlesmeler;

namespace TupBayiProje.Moduller.Reporting.Altyapi;

// TBP-180 / SOT-REP-001: IYoneticiDashboardSozlesmesi implementasyonu.
// Anlik kompozisyon — dort sahip domain query contract'ini tek
// baglantida ardisik cagirir; sonuc saklanmaz, kaynak domain
// state'i degistirilemez. Damga kurallari (Rapor-ve-Bildirim
// sozlesmesi 4): her bilesen uretilmeZamani tasir; kaynak damgasi
// sunan bilesen (finans projection'i) kaynakVersiyon da tasir.
public sealed class YoneticiDashboardUretici(
    TimeProvider zaman,
    ISatisGunOzetSozlesmesi satisOzet,
    IStokOzetSozlesmesi stokOzet,
    IFinansOzetSozlesmesi finansOzet,
    ITeslimatGunOzetSozlesmesi teslimatOzet)
    : IYoneticiDashboardSozlesmesi
{
    private readonly TimeProvider zaman = zaman ?? throw new ArgumentNullException(nameof(zaman));
    private readonly ISatisGunOzetSozlesmesi satisOzet =
        satisOzet ?? throw new ArgumentNullException(nameof(satisOzet));
    private readonly IStokOzetSozlesmesi stokOzet =
        stokOzet ?? throw new ArgumentNullException(nameof(stokOzet));
    private readonly IFinansOzetSozlesmesi finansOzet =
        finansOzet ?? throw new ArgumentNullException(nameof(finansOzet));
    private readonly ITeslimatGunOzetSozlesmesi teslimatOzet =
        teslimatOzet ?? throw new ArgumentNullException(nameof(teslimatOzet));

    public async Task<YoneticiDashboard> DashboardUretAsync(
        DbConnection baglanti,
        Guid isletmeId,
        DateOnly gun,
        CancellationToken iptal = default)
    {
        ArgumentNullException.ThrowIfNull(baglanti);

        var (ilk, son) = IsGunu.Aralik(gun, gun);
        var satis = await satisOzet.GunlukOzetAsync(baglanti, isletmeId, ilk, son, iptal);
        var satisKarti = new SatisKarti(
            satis.TamamlananAdet,
            satis.TamamlananTutar,
            satis.IptalAdet,
            zaman.GetUtcNow());

        var stok = await stokOzet.OzetAsync(baglanti, isletmeId, iptal);
        var stokKarti = new StokKarti(
            stok.DoluAdet,
            stok.BosAdet,
            zaman.GetUtcNow());

        var finans = await finansOzet.OzetAsync(baglanti, isletmeId, iptal);
        var finansKarti = new FinansKarti(
            finans.SonIsGunu,
            finans.NakitGiris,
            finans.NakitCikis,
            finans.KartToplam,
            finans.BankaToplam,
            finans.KasaGunSatirSayisi,
            finans.CariNetBakiye,
            finans.CariMusteriSayisi,
            zaman.GetUtcNow(),
            finans.KaynakZamani);

        var teslimat = await teslimatOzet.GunlukOzetAsync(baglanti, isletmeId, gun, iptal);
        var teslimatKarti = new TeslimatKarti(
            teslimat.BekleyenAdet,
            teslimat.YuklenenAdet,
            teslimat.YoldaAdet,
            teslimat.TeslimEdilenAdet,
            teslimat.BasarisizAdet,
            zaman.GetUtcNow());

        return new YoneticiDashboard(
            zaman.GetUtcNow(),
            gun,
            satisKarti,
            stokKarti,
            finansKarti,
            teslimatKarti);
    }
}
