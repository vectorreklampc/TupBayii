using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using TupBayiProje.Moduller.Inventory.Domain;
using TupBayiProje.Moduller.Inventory.Sozlesmeler;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Inventory.Altyapi;

// TBP-180 / SOT-INV-002/003: IStokOzetSozlesmesi implementasyonu.
// StokBakiye ledger-turevli projection'i uzerinden durum bazli
// toplam okur; yalniz okur, state degistirmez.
public sealed class StokOzetUyarlayici(DogrulanmisTenantBaglami tenantBaglami)
    : IStokOzetSozlesmesi
{
    private readonly DogrulanmisTenantBaglami tenantBaglami =
        tenantBaglami ?? throw new ArgumentNullException(nameof(tenantBaglami));

    public async Task<StokOzet> OzetAsync(
        DbConnection baglanti,
        Guid isletmeId,
        CancellationToken iptal = default)
    {
        ArgumentNullException.ThrowIfNull(baglanti);
        await using var baglam = BaglamKur(baglanti);

        var toplamlar = await baglam.StokBakiyeler.AsNoTracking()
            .Where(b => b.IsletmeId == isletmeId)
            .GroupBy(b => b.StokDurumu)
            .Select(g => new { Durum = g.Key, Miktar = g.Sum(b => b.Miktar) })
            .ToListAsync(iptal);

        return new StokOzet(
            toplamlar.FirstOrDefault(t => t.Durum == StokDurumu.Dolu)?.Miktar ?? 0,
            toplamlar.FirstOrDefault(t => t.Durum == StokDurumu.Bos)?.Miktar ?? 0);
    }

    private InventoryTenantVeritabaniBaglami BaglamKur(DbConnection baglanti)
    {
        var secenekler = new DbContextOptionsBuilder<InventoryTenantVeritabaniBaglami>()
            .UseNpgsql(baglanti)
            .Options;
        return new InventoryTenantVeritabaniBaglami(secenekler, tenantBaglami);
    }
}
