using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using TupBayiProje.Moduller.Cylinders.Sozlesmeler;
using TupBayiProje.Moduller.Inventory.Domain;
using TupBayiProje.Moduller.Inventory.Sozlesmeler;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Inventory.Altyapi;

// TBP-119 / Satis-POS sozlesmesi 2.3: IStokHareketSozlesmesi
// implementasyonu. Her cagrida baglam cagiranin baglantisi uzerine
// kurulur ve verilen transaction'a enlist edilir — sahip yazilari
// cagiranin tek commit sinirina katilir. Hareket turu ve taraf
// durumlari Inventory'nin kapali kuralidir (StokHareketYazici).
public sealed class StokHareketSozlesmeUyarlayici(DogrulanmisTenantBaglami tenantBaglami)
    : IStokHareketSozlesmesi
{
    private readonly DogrulanmisTenantBaglami tenantBaglami =
        tenantBaglami ?? throw new ArgumentNullException(nameof(tenantBaglami));

    public async Task<Guid> TeslimYazAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid tupTuruId,
        Guid aracLokasyonId,
        Guid musteriLokasyonId,
        int miktar,
        string hareketAnahtari,
        CancellationToken iptal = default)
    {
        ArgumentNullException.ThrowIfNull(baglanti);
        ArgumentNullException.ThrowIfNull(islem);
        if (islem.Connection != baglanti)
        {
            throw new ArgumentException(
                "Islem baglantisi verilen baglantiyla ayni olmalidir.", nameof(islem));
        }

        // Cagiranin baglantisini/transaction'ini kullanan tek-adimlik
        // baglam — disaridan verilen baglanti bu baglamca kapatilmaz.
        var secenekler = new DbContextOptionsBuilder<InventoryTenantVeritabaniBaglami>()
            .UseNpgsql(baglanti)
            .Options;
        await using var baglam = new InventoryTenantVeritabaniBaglami(secenekler, tenantBaglami);
        await baglam.Database.UseTransactionAsync(islem, iptal);

        var hareket = await new StokHareketYazici(baglam).YazAsync(
            isletmeId,
            tupTuruId,
            HareketTuru.AractanMusteriyeTeslim,
            aracLokasyonId,
            StokDurumu.Dolu,
            musteriLokasyonId,
            StokDurumu.Dolu,
            miktar,
            hareketAnahtari,
            tersKayitId: null,
            iptal);
        return hareket.Id;
    }

    public async Task<Guid> BosIadeYazAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid tupTuruId,
        Guid musteriLokasyonId,
        Guid aracLokasyonId,
        int miktar,
        string hareketAnahtari,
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

        var hareket = await new StokHareketYazici(baglam).YazAsync(
            isletmeId,
            tupTuruId,
            HareketTuru.MusteridenBosAlim,
            musteriLokasyonId,
            StokDurumu.Dolu,
            aracLokasyonId,
            StokDurumu.Bos,
            miktar,
            hareketAnahtari,
            tersKayitId: null,
            iptal);
        return hareket.Id;
    }

    public async Task<Guid> YuklemeYazAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid tupTuruId,
        Guid depoLokasyonId,
        Guid aracLokasyonId,
        bool doluMu,
        int miktar,
        string hareketAnahtari,
        CancellationToken iptal = default) =>
        await TransferYazAsync(
            baglanti, islem, isletmeId, tupTuruId,
            HareketTuru.DepodanAraca,
            depoLokasyonId, aracLokasyonId, doluMu, miktar, hareketAnahtari, iptal);

    public async Task<Guid> BosaltmaYazAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid tupTuruId,
        Guid aracLokasyonId,
        Guid depoLokasyonId,
        bool doluMu,
        int miktar,
        string hareketAnahtari,
        CancellationToken iptal = default) =>
        await TransferYazAsync(
            baglanti, islem, isletmeId, tupTuruId,
            HareketTuru.AractanDepoya,
            aracLokasyonId, depoLokasyonId, doluMu, miktar, hareketAnahtari, iptal);

    // Depo<->arac transferlerinin ortak govdesi: iki tarafta durum
    // doluMu ile aynidir (StokHareketYazici AyniDurum kurali);
    // kaynak bakiyesi sahip kisitla zorlanir.
    private async Task<Guid> TransferYazAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid tupTuruId,
        HareketTuru turu,
        Guid kaynakLokasyonId,
        Guid hedefLokasyonId,
        bool doluMu,
        int miktar,
        string hareketAnahtari,
        CancellationToken iptal)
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

        var durum = doluMu ? StokDurumu.Dolu : StokDurumu.Bos;
        var hareket = await new StokHareketYazici(baglam).YazAsync(
            isletmeId,
            tupTuruId,
            turu,
            kaynakLokasyonId,
            durum,
            hedefLokasyonId,
            durum,
            miktar,
            hareketAnahtari,
            tersKayitId: null,
            iptal);
        return hareket.Id;
    }

    public async Task<Guid> TersHareketYazAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        string orijinalHareketAnahtari,
        string tersAnahtari,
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

        var orijinal = await baglam.StokHareketler
            .SingleOrDefaultAsync(
                hareket => hareket.IsletmeId == isletmeId &&
                    hareket.HareketAnahtari == orijinalHareketAnahtari,
                iptal);
        if (orijinal is null)
        {
            throw new InvalidOperationException(
                $"STOK_TERS: '{orijinalHareketAnahtari}' anahtarli hareket bulunamadi.");
        }

        // Ters-in-tersi yasak: ters kaydin kendisi terslenemez;
        // orijinalin ikinci tersi ux_hareket_ters_tek ile engellenir.
        if (orijinal.TersKayitId.HasValue)
        {
            throw new InvalidOperationException(
                $"STOK_TERS: '{orijinalHareketAnahtari}' zaten bir ters kayittir.");
        }

        // Taraflar yer degistirir — bakiye tetikleyicisi kaynak-/hedef+
        // uyguladigindan ters satir orijinal etkiyi geri alir.
        var ters = await new StokHareketYazici(baglam).YazAsync(
            isletmeId,
            orijinal.TupTuruId,
            HareketTuru.TersKayit,
            orijinal.HedefLokasyonId,
            orijinal.HedefDurumu,
            orijinal.KaynakLokasyonId,
            orijinal.KaynakDurumu,
            orijinal.Miktar,
            tersAnahtari,
            tersKayitId: orijinal.Id,
            iptal);
        return ters.Id;
    }
}
