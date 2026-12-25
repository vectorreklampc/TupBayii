using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using TupBayiProje.Moduller.Orders.Domain;
using TupBayiProje.Moduller.Orders.Sozlesmeler;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Orders.Altyapi;

// TBP-184 / SOT-ORD-002: IDispatchGorevOzetSozlesmesi implementasyonu.
// Yalniz okur — cagiranin baglantisi uzerinde kendi baglamini kurar;
// gorev state'i degistirilemez. Arac satiri yalniz aktif gorevi olan
// araclari listeler.
public sealed class DispatchGorevOzetUyarlayici(DogrulanmisTenantBaglami tenantBaglami)
    : IDispatchGorevOzetSozlesmesi
{
    private sealed record KuryeDurumSayisi(Guid KuryeId, GorevDurumu Durum, int Adet);

    private readonly DogrulanmisTenantBaglami tenantBaglami =
        tenantBaglami ?? throw new ArgumentNullException(nameof(tenantBaglami));

    public async Task<DispatchGorevOzeti> OzetAsync(
        DbConnection baglanti,
        Guid isletmeId,
        DateTimeOffset ilk,
        DateTimeOffset son,
        CancellationToken iptal = default)
    {
        ArgumentNullException.ThrowIfNull(baglanti);
        await using var baglam = BaglamKur(baglanti);

        var bekleyen = await baglam.TeslimatGorevleri.AsNoTracking()
            .CountAsync(g => g.IsletmeId == isletmeId && g.Durum == GorevDurumu.Bekliyor, iptal);

        var kuryeGruplari = await baglam.TeslimatGorevleri.AsNoTracking()
            .Where(g => g.IsletmeId == isletmeId && g.KuryeId != null &&
                        (g.Durum == GorevDurumu.Atandi ||
                         (g.KapanisZamani >= ilk && g.KapanisZamani < son)))
            .GroupBy(g => new { KuryeId = g.KuryeId!.Value, g.Durum })
            .Select(g => new { g.Key.KuryeId, g.Key.Durum, Adet = g.Count() })
            .ToListAsync(iptal);

        var kuryeler = kuryeGruplari
            .Select(g => new KuryeDurumSayisi(g.KuryeId, g.Durum, g.Adet))
            .GroupBy(g => g.KuryeId)
            .OrderBy(g => g.Key)
            .Select(g => new KuryeGorevSatiri(
                g.Key,
                Say(g, GorevDurumu.Atandi),
                Say(g, GorevDurumu.Tamamlandi),
                Say(g, GorevDurumu.Iptal),
                Say(g, GorevDurumu.Basarisiz)))
            .ToList();

        // Aktif gorev kurye/arac basina tektir (ux_gorev_arac_aktif);
        // satir sayisi filo buyuklugu ile sinirlidir.
        var aktifGorevler = await baglam.TeslimatGorevleri.AsNoTracking()
            .Where(g => g.IsletmeId == isletmeId &&
                        g.Durum == GorevDurumu.Atandi &&
                        g.AracId != null)
            .Select(g => new { AracId = g.AracId!.Value, g.GerekliKapasiteKg })
            .ToListAsync(iptal);
        var araclar = aktifGorevler
            .GroupBy(g => g.AracId)
            .OrderBy(g => g.Key)
            .Select(g => new AracGorevSatiri(
                g.Key, g.Count(), g.Sum(x => x.GerekliKapasiteKg ?? 0m)))
            .ToList();

        var kaynakVersiyon = await baglam.TeslimatGorevleri.AsNoTracking()
            .Where(g => g.IsletmeId == isletmeId)
            .MaxAsync(g => (DateTimeOffset?)g.GuncellemeZamani, iptal);

        return new DispatchGorevOzeti(bekleyen, kuryeler, araclar, kaynakVersiyon);
    }

    public async Task<IReadOnlyDictionary<Guid, Guid>> GorevKuryeleriAsync(
        DbConnection baglanti,
        Guid isletmeId,
        IReadOnlyCollection<Guid> gorevIdler,
        CancellationToken iptal = default)
    {
        ArgumentNullException.ThrowIfNull(baglanti);
        ArgumentNullException.ThrowIfNull(gorevIdler);
        await using var baglam = BaglamKur(baglanti);

        return await baglam.TeslimatGorevleri.AsNoTracking()
            .Where(g => g.IsletmeId == isletmeId && g.KuryeId != null && gorevIdler.Contains(g.Id))
            .ToDictionaryAsync(g => g.Id, g => g.KuryeId!.Value, iptal);
    }

    private static int Say(IEnumerable<KuryeDurumSayisi> gruplar, GorevDurumu durum) =>
        gruplar.Where(g => g.Durum == durum).Sum(g => g.Adet);

    private OrdersTenantVeritabaniBaglami BaglamKur(DbConnection baglanti)
    {
        var secenekler = new DbContextOptionsBuilder<OrdersTenantVeritabaniBaglami>()
            .UseNpgsql(baglanti)
            .Options;
        return new OrdersTenantVeritabaniBaglami(secenekler, tenantBaglami);
    }
}
