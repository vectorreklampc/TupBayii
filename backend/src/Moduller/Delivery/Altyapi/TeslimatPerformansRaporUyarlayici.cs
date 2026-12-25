using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using TupBayiProje.Moduller.Delivery.Domain;
using TupBayiProje.Moduller.Delivery.Sozlesmeler;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Delivery.Altyapi;

// TBP-184 / SOT-DEL-001 + SOT-DEL-002: ITeslimatPerformansRaporSozlesmesi
// implementasyonu. Yalniz okur — cagiranin baglantisi uzerinde kendi
// baglamini kurar, transaction istemez; teslimat state'i degistirilemez.
// Gun kovasi KapanisZamani'nin UTC gunudur; kaynakVersiyon aralik
// disindaki kayitlar dahil tenant teslimatlarinin son gecis zamanidir.
public sealed class TeslimatPerformansRaporUyarlayici(DogrulanmisTenantBaglami tenantBaglami)
    : ITeslimatPerformansRaporSozlesmesi
{
    private readonly DogrulanmisTenantBaglami tenantBaglami =
        tenantBaglami ?? throw new ArgumentNullException(nameof(tenantBaglami));

    public async Task<TeslimatPerformansSonucu> GunlukListeAsync(
        DbConnection baglanti,
        Guid isletmeId,
        DateOnly baslangic,
        DateOnly bitis,
        CancellationToken iptal = default)
    {
        ArgumentNullException.ThrowIfNull(baglanti);
        await using var baglam = BaglamKur(baglanti);

        var ilk = new DateTimeOffset(baslangic.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        var son = new DateTimeOffset(bitis.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));

        var kapananlar = await baglam.Teslimatlar.AsNoTracking()
            .Where(t => t.IsletmeId == isletmeId &&
                        t.KapanisZamani >= ilk &&
                        t.KapanisZamani < son)
            .Select(t => new { t.Id, t.Durum, Kapanis = t.KapanisZamani!.Value })
            .ToListAsync(iptal);

        var kanitlar = await (
            from deneme in baglam.Denemeler.AsNoTracking()
            join teslimat in baglam.Teslimatlar.AsNoTracking()
                on new { deneme.IsletmeId, deneme.TeslimatId }
                equals new { teslimat.IsletmeId, TeslimatId = teslimat.Id }
            where teslimat.IsletmeId == isletmeId &&
                  teslimat.Durum == TeslimatDurumu.TeslimEdildi &&
                  teslimat.KapanisZamani >= ilk &&
                  teslimat.KapanisZamani < son &&
                  deneme.Durum == DenemeDurumu.TeslimEdildi &&
                  deneme.AlinanBosAdet != null
            select new
            {
                teslimat.Id,
                Kapanis = teslimat.KapanisZamani!.Value,
                AlinanBos = deneme.AlinanBosAdet!.Value,
            })
            .ToListAsync(iptal);

        var nedenler = await (
            from deneme in baglam.Denemeler.AsNoTracking()
            where deneme.IsletmeId == isletmeId &&
                  deneme.Durum == DenemeDurumu.Basarisiz &&
                  deneme.KapanisZamani >= ilk &&
                  deneme.KapanisZamani < son
            select new { deneme.NedenKodu, Kapanis = deneme.KapanisZamani!.Value })
            .ToListAsync(iptal);

        static DateTime GunOf(DateTimeOffset zaman) => zaman.UtcDateTime.Date;

        var gunler = kapananlar.Select(k => GunOf(k.Kapanis)).Distinct().Order().ToList();
        var satirlar = gunler
            .Select(gun =>
            {
                var gunKapanan = kapananlar.Where(k => GunOf(k.Kapanis) == gun).ToList();
                var gunKanit = kanitlar.Where(k => GunOf(k.Kapanis) == gun).ToList();
                return new TeslimatPerformansSatiri(
                    DateOnly.FromDateTime(gun),
                    gunKapanan.Count(k => k.Durum == TeslimatDurumu.TeslimEdildi),
                    gunKapanan.Count(k => k.Durum == TeslimatDurumu.Basarisiz),
                    gunKanit.Select(k => k.Id).Distinct().Count(),
                    gunKanit.Sum(k => k.AlinanBos));
            })
            .ToList();

        var nedenSatirlari = nedenler
            .Where(n => n.NedenKodu is not null)
            .GroupBy(n => (Gun: GunOf(n.Kapanis), NedenKodu: n.NedenKodu!))
            .OrderBy(g => g.Key.Gun)
            .ThenBy(g => g.Key.NedenKodu, StringComparer.Ordinal)
            .Select(g => new TeslimatBasarisizNedenSatiri(
                DateOnly.FromDateTime(g.Key.Gun), g.Key.NedenKodu, g.Count()))
            .ToList();

        var kaynakVersiyon = await baglam.Teslimatlar.AsNoTracking()
            .Where(t => t.IsletmeId == isletmeId)
            .MaxAsync(t => (DateTimeOffset?)t.GuncellemeZamani, iptal);

        return new TeslimatPerformansSonucu(satirlar, nedenSatirlari, kaynakVersiyon);
    }

    private DeliveryTenantVeritabaniBaglami BaglamKur(DbConnection baglanti)
    {
        var secenekler = new DbContextOptionsBuilder<DeliveryTenantVeritabaniBaglami>()
            .UseNpgsql(baglanti)
            .Options;
        return new DeliveryTenantVeritabaniBaglami(secenekler, tenantBaglami);
    }
}
