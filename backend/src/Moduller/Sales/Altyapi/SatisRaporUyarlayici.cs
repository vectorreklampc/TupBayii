using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using TupBayiProje.Moduller.Sales.Sozlesmeler;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Sales.Altyapi;

// TBP-181 / SOT-SAL-001: ISatisRaporSozlesmesi implementasyonu.
// Yalniz okur — cagiranin baglantisi uzerinde kendi baglamini kurar,
// transaction istemez; satis state'i degistirilemez.
public sealed class SatisRaporUyarlayici(DogrulanmisTenantBaglami tenantBaglami)
    : ISatisRaporSozlesmesi
{
    private readonly DogrulanmisTenantBaglami tenantBaglami =
        tenantBaglami ?? throw new ArgumentNullException(nameof(tenantBaglami));

    public async Task<SatisGunlukRaporSonucu> GunlukListeAsync(
        DbConnection baglanti,
        Guid isletmeId,
        DateOnly baslangic,
        DateOnly bitis,
        CancellationToken iptal = default)
    {
        ArgumentNullException.ThrowIfNull(baglanti);
        await using var baglam = BaglamKur(baglanti);

        var satirlar = await baglam.RaporSatisGunler.AsNoTracking()
            .Where(rapor => rapor.IsletmeId == isletmeId &&
                            rapor.IsGunu >= baslangic &&
                            rapor.IsGunu <= bitis)
            .OrderBy(rapor => rapor.IsGunu)
            .Select(rapor => new SatisGunlukRaporSatiri(
                rapor.IsGunu,
                rapor.TamamlananAdet,
                rapor.TamamlananTutar,
                rapor.NakitTutar,
                rapor.KartTutar,
                rapor.BankaTutar,
                rapor.CariTutar,
                rapor.IptalAdet,
                rapor.IptalTutar,
                rapor.TersAdet,
                rapor.TersTutar))
            .ToListAsync(iptal);

        // kaynakVersiyon araliktan bagimsiz tenant kovasinin son
        // beslenme zamanidir — istemci eskimeyi gorebilsin diye.
        var kaynakVersiyon = await baglam.RaporSatisGunler.AsNoTracking()
            .Where(rapor => rapor.IsletmeId == isletmeId)
            .MaxAsync(rapor => (DateTimeOffset?)rapor.GuncellemeZamani, iptal);

        return new SatisGunlukRaporSonucu(satirlar, kaynakVersiyon);
    }

    private SalesTenantVeritabaniBaglami BaglamKur(DbConnection baglanti)
    {
        var secenekler = new DbContextOptionsBuilder<SalesTenantVeritabaniBaglami>()
            .UseNpgsql(baglanti)
            .Options;
        return new SalesTenantVeritabaniBaglami(secenekler, tenantBaglami);
    }
}
