using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using TupBayiProje.Moduller.Inventory.Domain;
using TupBayiProje.Moduller.Inventory.Sozlesmeler;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Inventory.Altyapi;

// TBP-182 / SOT-INV-002/003: IStokLokasyonDetaySozlesmesi
// implementasyonu. StokLokasyon x StokBakiye join'i uzerinden
// lokasyon detayli bakiye okur; yalniz okur, state degistirmez.
public sealed class StokLokasyonDetayUyarlayici(DogrulanmisTenantBaglami tenantBaglami)
    : IStokLokasyonDetaySozlesmesi
{
    private readonly DogrulanmisTenantBaglami tenantBaglami =
        tenantBaglami ?? throw new ArgumentNullException(nameof(tenantBaglami));

    public async Task<IReadOnlyList<StokLokasyonSatiri>> ListeAsync(
        DbConnection baglanti,
        Guid isletmeId,
        CancellationToken iptal = default)
    {
        ArgumentNullException.ThrowIfNull(baglanti);
        await using var baglam = BaglamKur(baglanti);

        // Left-join: hic hareket gormemis lokasyon da rapora 0/0 ile
        // girer; bakiyesiz lokasyonun damgasi null kalir.
        var lokasyonlar = await baglam.StokLokasyonlar.AsNoTracking()
            .Where(lokasyon => lokasyon.IsletmeId == isletmeId)
            .ToListAsync(iptal);
        var bakiyeler = await baglam.StokBakiyeler.AsNoTracking()
            .Where(bakiye => bakiye.IsletmeId == isletmeId)
            .ToListAsync(iptal);
        var bakiyeGruplari = bakiyeler.ToLookup(bakiye => bakiye.LokasyonId);

        return lokasyonlar
            .SelectMany(lokasyon => bakiyeGruplari[lokasyon.Id]
                .GroupBy(bakiye => bakiye.TupTuruId)
                .DefaultIfEmpty()
                .Select(turGrup => new StokLokasyonSatiri(
                    lokasyon.Id,
                    lokasyon.Turu.ToString(),
                    lokasyon.DepoId,
                    lokasyon.AracId,
                    lokasyon.MusteriId,
                    turGrup?.Key,
                    turGrup?.Where(b => b.StokDurumu == StokDurumu.Dolu).Sum(b => b.Miktar) ?? 0,
                    turGrup?.Where(b => b.StokDurumu == StokDurumu.Bos).Sum(b => b.Miktar) ?? 0,
                    turGrup?.Max(b => (DateTimeOffset?)b.GuncellemeZamani))))
            .ToList();
    }

    private InventoryTenantVeritabaniBaglami BaglamKur(DbConnection baglanti)
    {
        var secenekler = new DbContextOptionsBuilder<InventoryTenantVeritabaniBaglami>()
            .UseNpgsql(baglanti)
            .Options;
        return new InventoryTenantVeritabaniBaglami(secenekler, tenantBaglami);
    }
}
