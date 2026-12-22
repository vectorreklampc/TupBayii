using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using TupBayiProje.Moduller.Sales.Domain;
using TupBayiProje.Moduller.Sales.Sozlesmeler;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Sales.Altyapi;

// TBP-180 / SOT-SAL-001: ISatisGunOzetSozlesmesi implementasyonu.
// Yalniz okur — cagiranin baglantisi uzerinde kendi baglamini kurar,
// transaction istemez; satis state'i degistirilemez. gun araligi
// [gun, gun+1) UTC olarak uygulanir.
public sealed class SatisGunOzetUyarlayici(DogrulanmisTenantBaglami tenantBaglami)
    : ISatisGunOzetSozlesmesi
{
    private readonly DogrulanmisTenantBaglami tenantBaglami =
        tenantBaglami ?? throw new ArgumentNullException(nameof(tenantBaglami));

    public async Task<SatisGunOzet> GunlukOzetAsync(
        DbConnection baglanti,
        Guid isletmeId,
        DateOnly gun,
        CancellationToken iptal = default)
    {
        ArgumentNullException.ThrowIfNull(baglanti);
        await using var baglam = BaglamKur(baglanti);

        var baslangic = gun.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var bitis = baslangic.AddDays(1);

        var tamamlanan = await baglam.Satislar.AsNoTracking()
            .Where(s => s.IsletmeId == isletmeId &&
                        s.Durum == SatisDurumu.Tamamlandi &&
                        s.TamamlanmaZamani >= baslangic &&
                        s.TamamlanmaZamani < bitis)
            .GroupBy(_ => 1)
            .Select(g => new { Adet = g.Count(), Tutar = g.Sum(s => s.GenelToplam) })
            .SingleOrDefaultAsync(iptal);

        var iptalAdet = await baglam.Satislar.AsNoTracking()
            .CountAsync(
                s => s.IsletmeId == isletmeId &&
                     s.Durum == SatisDurumu.Iptal &&
                     s.IptalZamani >= baslangic &&
                     s.IptalZamani < bitis,
                iptal);

        return new SatisGunOzet(
            tamamlanan?.Adet ?? 0,
            tamamlanan?.Tutar ?? 0m,
            iptalAdet);
    }

    private SalesTenantVeritabaniBaglami BaglamKur(DbConnection baglanti)
    {
        var secenekler = new DbContextOptionsBuilder<SalesTenantVeritabaniBaglami>()
            .UseNpgsql(baglanti)
            .Options;
        return new SalesTenantVeritabaniBaglami(secenekler, tenantBaglami);
    }
}
