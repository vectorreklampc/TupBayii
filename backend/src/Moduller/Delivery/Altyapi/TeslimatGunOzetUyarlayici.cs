using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using TupBayiProje.Moduller.Delivery.Domain;
using TupBayiProje.Moduller.Delivery.Sozlesmeler;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Delivery.Altyapi;

// TBP-180 / SOT-DEL-001: ITeslimatGunOzetSozlesmesi implementasyonu.
// Yalniz okur — cagiranin baglantisi uzerinde kendi baglamini kurar;
// teslimat state'i degistirilemez. Kapali durumlarin sayimi
// KapanisZamani [gun, gun+1) UTC araliginda, acik durumlar anliktir.
public sealed class TeslimatGunOzetUyarlayici(DogrulanmisTenantBaglami tenantBaglami)
    : ITeslimatGunOzetSozlesmesi
{
    private readonly DogrulanmisTenantBaglami tenantBaglami =
        tenantBaglami ?? throw new ArgumentNullException(nameof(tenantBaglami));

    public async Task<TeslimatGunOzet> GunlukOzetAsync(
        DbConnection baglanti,
        Guid isletmeId,
        DateOnly gun,
        CancellationToken iptal = default)
    {
        ArgumentNullException.ThrowIfNull(baglanti);
        await using var baglam = BaglamKur(baglanti);

        var baslangic = gun.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var bitis = baslangic.AddDays(1);

        var durumSayilari = await baglam.Teslimatlar.AsNoTracking()
            .Where(t => t.IsletmeId == isletmeId &&
                        (t.Durum == TeslimatDurumu.Planlandi ||
                         t.Durum == TeslimatDurumu.Yuklendi ||
                         t.Durum == TeslimatDurumu.Yolda))
            .GroupBy(t => t.Durum)
            .Select(g => new { Durum = g.Key, Adet = g.Count() })
            .ToListAsync(iptal);

        var gunIciKapanislar = await baglam.Teslimatlar.AsNoTracking()
            .Where(t => t.IsletmeId == isletmeId &&
                        t.KapanisZamani >= baslangic &&
                        t.KapanisZamani < bitis)
            .GroupBy(t => t.Durum)
            .Select(g => new { Durum = g.Key, Adet = g.Count() })
            .ToListAsync(iptal);

        int Say(TeslimatDurumu durum) =>
            durumSayilari.FirstOrDefault(s => s.Durum == durum)?.Adet ?? 0;
        int GunIciSay(TeslimatDurumu durum) =>
            gunIciKapanislar.FirstOrDefault(s => s.Durum == durum)?.Adet ?? 0;

        return new TeslimatGunOzet(
            Say(TeslimatDurumu.Planlandi),
            Say(TeslimatDurumu.Yuklendi),
            Say(TeslimatDurumu.Yolda),
            GunIciSay(TeslimatDurumu.TeslimEdildi),
            GunIciSay(TeslimatDurumu.Basarisiz));
    }

    private DeliveryTenantVeritabaniBaglami BaglamKur(DbConnection baglanti)
    {
        var secenekler = new DbContextOptionsBuilder<DeliveryTenantVeritabaniBaglami>()
            .UseNpgsql(baglanti)
            .Options;
        return new DeliveryTenantVeritabaniBaglami(secenekler, tenantBaglami);
    }
}
