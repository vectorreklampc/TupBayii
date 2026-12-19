using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using TupBayiProje.Moduller.Inventory.Domain;
using TupBayiProje.Moduller.Inventory.Sozlesmeler;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Inventory.Altyapi;

// TBP-138 / sozlesme 2.5 + SOT-INV-004: IStokSayimSozlesmesi
// implementasyonu. Baglam cagiranin baglantisi uzerine kurulur ve
// verilen transaction'a enlist edilir (StokHareketSozlesmeUyarlayici
// kalibi) — tutanak acilisi cagiranin tek commit sinirina katilir.
public sealed class StokSayimSozlesmeUyarlayici(DogrulanmisTenantBaglami tenantBaglami)
    : IStokSayimSozlesmesi
{
    private readonly DogrulanmisTenantBaglami tenantBaglami =
        tenantBaglami ?? throw new ArgumentNullException(nameof(tenantBaglami));

    public async Task<Guid?> IadeSayimiKaydetAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid lokasyonId,
        IReadOnlyList<IStokSayimSozlesmesi.IadeSayimKalemi> kalemler,
        string? gerekce,
        CancellationToken iptal = default)
    {
        ArgumentNullException.ThrowIfNull(baglanti);
        ArgumentNullException.ThrowIfNull(islem);
        if (islem.Connection != baglanti)
        {
            throw new ArgumentException(
                "Islem baglantisi verilen baglantiyla ayni olmalidir.", nameof(islem));
        }

        if (isletmeId == Guid.Empty)
        {
            throw new ArgumentException("Isletme kimligi bos olamaz.", nameof(isletmeId));
        }

        if (lokasyonId == Guid.Empty)
        {
            throw new ArgumentException("Lokasyon kimligi bos olamaz.", nameof(lokasyonId));
        }

        ArgumentNullException.ThrowIfNull(kalemler);
        if (kalemler.Count == 0)
        {
            throw new ArgumentException(
                "Iade sayimi en az bir kalem gerektirir.", nameof(kalemler));
        }

        if (kalemler.Any(kalem => kalem.TupTuruId == Guid.Empty))
        {
            throw new ArgumentException(
                "Sayim kalemi tup turu kimligi bos olamaz.", nameof(kalemler));
        }

        if (kalemler.Any(kalem => kalem.SayilanMiktar < 0))
        {
            throw new ArgumentException(
                "Sayilan miktar negatif olamaz.", nameof(kalemler));
        }

        if (kalemler
            .GroupBy(kalem => (kalem.TupTuruId, kalem.DoluMu))
            .Any(grup => grup.Count() > 1))
        {
            throw new ArgumentException(
                "SAYIM_KALEM: ayni tup turu ve durum icin ikinci kalem eklenemez.",
                nameof(kalemler));
        }

        var secenekler = new DbContextOptionsBuilder<InventoryTenantVeritabaniBaglami>()
            .UseNpgsql(baglanti)
            .Options;
        await using var baglam = new InventoryTenantVeritabaniBaglami(secenekler, tenantBaglami);
        await baglam.Database.UseTransactionAsync(islem, iptal);

        var lokasyonAktif = await baglam.StokLokasyonlar.AnyAsync(
            lokasyon => lokasyon.Id == lokasyonId
                && lokasyon.IsletmeId == isletmeId
                && lokasyon.PasiflestirmeZamani == null,
            iptal);
        if (!lokasyonAktif)
        {
            throw new InvalidOperationException(
                "STOK_LOKASYON: sayim lokasyonu bulunamadi veya pasif.");
        }

        // Sistem miktari cagiranin tx'indeki projection snapshot'idir —
        // iade hareketleri henuz yazilmadigindan sayilan ile sistem
        // ayni an uzerinden kiyaslanir.
        var tupTurleri = kalemler.Select(kalem => kalem.TupTuruId).ToList();
        var bakiyeler = await baglam.StokBakiyeler
            .Where(bakiye => bakiye.IsletmeId == isletmeId
                && bakiye.LokasyonId == lokasyonId
                && tupTurleri.Contains(bakiye.TupTuruId))
            .ToListAsync(iptal);
        var bakiyeEslemi = bakiyeler.ToDictionary(
            bakiye => (bakiye.TupTuruId, bakiye.StokDurumu),
            bakiye => bakiye.Miktar);

        var farkliKalemler = new List<SayimKalemiGirdisi>();
        foreach (var kalem in kalemler)
        {
            var durum = kalem.DoluMu ? StokDurumu.Dolu : StokDurumu.Bos;
            bakiyeEslemi.TryGetValue((kalem.TupTuruId, durum), out var sistem);
            if (kalem.SayilanMiktar != sistem)
            {
                farkliKalemler.Add(new SayimKalemiGirdisi(
                    kalem.TupTuruId, durum, kalem.SayilanMiktar, sistem));
            }
        }

        if (farkliKalemler.Count == 0)
        {
            return null;
        }

        var sayim = await new StokSayimServisi(baglam).KaydetAsync(
            isletmeId, lokasyonId, farkliKalemler, gerekce, iptal);
        return sayim.Id;
    }
}
