using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using TupBayiProje.Moduller.Delivery.Domain;
using TupBayiProje.Moduller.Delivery.Sozlesmeler;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Delivery.Altyapi;

// TBP-184 / SOT-DEL-001 + SOT-DEL-002: ITeslimatPerformansRaporSozlesmesi
// implementasyonu. Yalniz okur — cagiranin baglantisi uzerinde kendi
// baglamini kurar; teslimat state'i degistirilemez.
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

        // Satirlar ve damga iki sorgudur; araya giren kapanis damgayi
        // satirlardan ileri tasimasin.
        await using var islem = await baglam.Database.BeginTransactionAsync(
            IsolationLevel.RepeatableRead, iptal);
        var gunler = await baglam.RaporTeslimatGunler.AsNoTracking()
            .Where(rapor => rapor.IsletmeId == isletmeId &&
                            rapor.IsGunu >= baslangic &&
                            rapor.IsGunu <= bitis)
            .OrderBy(rapor => rapor.IsGunu)
            .ToListAsync(iptal);
        var kaynakVersiyon = await SonKapanisAsync(baglam, isletmeId, iptal);

        return new TeslimatPerformansSonucu(
            gunler.Select(gun => new TeslimatPerformansSatiri(
                gun.IsGunu, gun.TeslimEdilenAdet, gun.BasarisizAdet, gun.AlinanBosToplam)).ToList(),
            gunler.SelectMany(NedenSatirlari).ToList(),
            kaynakVersiyon);
    }

    public async Task<GorevDenemeSonucu> GorevBasarisizDenemeleriAsync(
        DbConnection baglanti,
        Guid isletmeId,
        DateTimeOffset ilk,
        DateTimeOffset son,
        CancellationToken iptal = default)
    {
        ArgumentNullException.ThrowIfNull(baglanti);
        await using var baglam = BaglamKur(baglanti);

        var gorevler = await (
            from deneme in baglam.Denemeler.AsNoTracking()
            join teslimat in baglam.Teslimatlar.AsNoTracking()
                on new { deneme.IsletmeId, deneme.TeslimatId }
                equals new { teslimat.IsletmeId, TeslimatId = teslimat.Id }
            where deneme.IsletmeId == isletmeId &&
                  deneme.Durum == DenemeDurumu.Basarisiz &&
                  deneme.KapanisZamani >= ilk &&
                  deneme.KapanisZamani < son
            group deneme by teslimat.GorevId into gorev
            select new GorevDenemeSatiri(gorev.Key, gorev.Count()))
            .ToListAsync(iptal);

        return new GorevDenemeSonucu(gorevler, await SonKapanisAsync(baglam, isletmeId, iptal));
    }

    private static Task<DateTimeOffset?> SonKapanisAsync(
        DeliveryTenantVeritabaniBaglami baglam, Guid isletmeId, CancellationToken iptal) =>
        baglam.RaporTeslimatGunler.AsNoTracking()
            .Where(rapor => rapor.IsletmeId == isletmeId)
            .MaxAsync(rapor => (DateTimeOffset?)rapor.GuncellemeZamani, iptal);

    private static IEnumerable<TeslimatBasarisizNedenSatiri> NedenSatirlari(RaporTeslimatGun gun) =>
        new TeslimatBasarisizNedenSatiri[]
        {
            new(gun.IsGunu, BasarisizlikNedeni.AdresHatali, gun.AdresHataliAdet),
            new(gun.IsGunu, BasarisizlikNedeni.Diger, gun.DigerAdet),
            new(gun.IsGunu, BasarisizlikNedeni.MusteriYok, gun.MusteriYokAdet),
            new(gun.IsGunu, BasarisizlikNedeni.OdemeReddi, gun.OdemeReddiAdet),
        }.Where(neden => neden.Adet > 0);

    private DeliveryTenantVeritabaniBaglami BaglamKur(DbConnection baglanti)
    {
        var secenekler = new DbContextOptionsBuilder<DeliveryTenantVeritabaniBaglami>()
            .UseNpgsql(baglanti)
            .Options;
        return new DeliveryTenantVeritabaniBaglami(secenekler, tenantBaglami);
    }
}
