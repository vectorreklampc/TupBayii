using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TupBayiProje.Moduller.Delivery.Domain;
using TupBayiProje.Moduller.Delivery.Sozlesmeler;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Delivery.Altyapi;

// TBP-133 / sozlesme 1/2.3/2.5: ITeslimatSozlesmesi implementasyonu.
// Her cagrida baglam cagiranin baglantisi uzerine kurulur ve verilen
// transaction'a enlist edilir — sahip yazilari cagiranin tek commit
// sinirina katilir (StokHareketSozlesmeUyarlayici kalibi).
public sealed class TeslimatSozlesmeUyarlayici(DogrulanmisTenantBaglami tenantBaglami)
    : ITeslimatSozlesmesi
{
    private readonly DogrulanmisTenantBaglami tenantBaglami =
        tenantBaglami ?? throw new ArgumentNullException(nameof(tenantBaglami));

    public async Task<TeslimatOzet> TeslimatiBaslatAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid siparisId,
        Guid gorevId,
        DateTimeOffset simdi,
        CancellationToken iptal = default)
    {
        await using var baglam = BaglamKurAsync(baglanti, islem);
        await baglam.Database.UseTransactionAsync(islem, iptal);

        var mevcut = await baglam.Teslimatlar
            .AsNoTracking()
            .SingleOrDefaultAsync(
                t => t.IsletmeId == isletmeId && t.SiparisId == siparisId, iptal);
        if (mevcut is not null)
        {
            return Ozetle(mevcut);
        }

        var teslimat = Teslimat.PlanlandiOlustur(isletmeId, siparisId, gorevId, simdi);
        baglam.Teslimatlar.Add(teslimat);
        try
        {
            await baglam.SaveChangesAsync(iptal);
        }
        catch (DbUpdateException hata) when (UniqueIhlaliMi(hata, "ux_teslimat_siparis"))
        {
            // Eszamanli baslatma yarisi kaybedeni: kazanan teslimati
            // replay et (teslimat:{siparisId} tek mantiksal kayit).
            baglam.ChangeTracker.Clear();
            var sahiplenen = await baglam.Teslimatlar
                .AsNoTracking()
                .SingleAsync(
                    t => t.IsletmeId == isletmeId && t.SiparisId == siparisId, iptal);
            return Ozetle(sahiplenen);
        }

        return Ozetle(teslimat);
    }

    public async Task<TeslimatOzet> YuklemeyiTamamlaAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid teslimatId,
        DateTimeOffset simdi,
        CancellationToken iptal = default)
    {
        await using var baglam = BaglamKurAsync(baglanti, islem);
        await baglam.Database.UseTransactionAsync(islem, iptal);

        var teslimat = await baglam.Teslimatlar
            .SingleOrDefaultAsync(
                t => t.IsletmeId == isletmeId && t.Id == teslimatId, iptal);
        if (teslimat is null)
        {
            throw new InvalidOperationException(
                $"TESLIMAT_YOK: teslimat bulunamadi ({teslimatId}).");
        }

        if (teslimat.Durum == TeslimatDurumu.Yuklendi)
        {
            // Yukle replay'i — durum bariyeri replay olarak okunur;
            // ikinci yazim no-op degil kararli replay sonucudur.
            return Ozetle(teslimat);
        }

        teslimat.DurumDegistir(TeslimatDurumu.Yuklendi, simdi);
        await baglam.SaveChangesAsync(iptal);
        return Ozetle(teslimat);
    }

    private DeliveryTenantVeritabaniBaglami BaglamKurAsync(
        DbConnection baglanti, DbTransaction islem)
    {
        ArgumentNullException.ThrowIfNull(baglanti);
        ArgumentNullException.ThrowIfNull(islem);
        if (islem.Connection != baglanti)
        {
            throw new ArgumentException(
                "Islem baglantisi verilen baglantiyla ayni olmalidir.", nameof(islem));
        }

        var secenekler = new DbContextOptionsBuilder<DeliveryTenantVeritabaniBaglami>()
            .UseNpgsql(baglanti)
            .Options;
        return new DeliveryTenantVeritabaniBaglami(secenekler, tenantBaglami);
    }

    private static TeslimatOzet Ozetle(Teslimat teslimat) =>
        new(teslimat.Id, teslimat.IsletmeId, teslimat.SiparisId,
            teslimat.GorevId, teslimat.Durum.ToString());

    private static bool UniqueIhlaliMi(DbUpdateException hata, string kisit) =>
        hata.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg &&
        (pg.ConstraintName?.Contains(kisit) == true || pg.Message.Contains(kisit));
}
