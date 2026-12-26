using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using TupBayiProje.Moduller.Inventory.Domain;
using TupBayiProje.Moduller.Inventory.Sozlesmeler;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Inventory.Altyapi;

// TBP-96 duzeltme / Tenant-ana-verisi plani Paket A:
// IStokLokasyonYazmaSozlesmesi implementasyonu. Cagiranin baglantisi
// uzerine baglam kurulup verilen transaction'a enlist edilir
// (StokHareketSozlesmeUyarlayici kalibi) — lokasyon yazimi cagiranin tek
// commit sinirina katilir; disaridan verilen baglanti bu sinifca
// kapatilmaz.
public sealed class StokLokasyonYazmaUyarlayici(DogrulanmisTenantBaglami tenantBaglami)
    : IStokLokasyonYazmaSozlesmesi
{
    private readonly DogrulanmisTenantBaglami tenantBaglami =
        tenantBaglami ?? throw new ArgumentNullException(nameof(tenantBaglami));

    public async Task<Guid> MusteriLokasyonuAcAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid musteriId,
        DateTimeOffset simdi,
        CancellationToken iptal = default)
    {
        ArgumentNullException.ThrowIfNull(baglanti);
        ArgumentNullException.ThrowIfNull(islem);
        if (islem.Connection != baglanti)
        {
            throw new ArgumentException(
                "Islem baglantisi verilen baglantiyla ayni olmalidir.", nameof(islem));
        }

        var secenekler = new DbContextOptionsBuilder<InventoryTenantVeritabaniBaglami>()
            .UseNpgsql(baglanti)
            .Options;
        await using var baglam = new InventoryTenantVeritabaniBaglami(secenekler, tenantBaglami);
        await baglam.Database.UseTransactionAsync(islem, iptal);

        var lokasyon = StokLokasyon.MusteriIcinOlustur(isletmeId, musteriId, simdi);
        baglam.StokLokasyonlar.Add(lokasyon);
        await baglam.SaveChangesAsync(iptal);
        return lokasyon.Id;
    }
}
