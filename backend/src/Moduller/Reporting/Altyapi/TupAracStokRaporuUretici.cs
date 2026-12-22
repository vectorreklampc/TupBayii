using System.Data.Common;
using TupBayiProje.Moduller.Cylinders.Sozlesmeler;
using TupBayiProje.Moduller.Inventory.Sozlesmeler;
using TupBayiProje.Moduller.Reporting.Sozlesmeler;

namespace TupBayiProje.Moduller.Reporting.Altyapi;

// TBP-182 / SOT-REP-001: ITupAracStokRaporuSozlesmesi implementasyonu.
// Anlik kompozisyon — Inventory lokasyon-detay bakiyesi ve Cylinders
// Aktif emanet listesi tek baglantida ardisik okunur; sonuc saklanmaz,
// kaynak domain state'i degistirilemez. Emanet adedi musteri
// lokasyonunun ledger-turevli bakiyesinden turetilir; depozito
// toplami birim x adet (SOT-CYL-003 kurali). kaynakVersiyon tum
// satirlarin max guncelleme_zamani'sidir.
public sealed class TupAracStokRaporuUretici(
    TimeProvider zaman,
    IStokLokasyonDetaySozlesmesi stokDetay,
    IMusteriEmanetOzetSozlesmesi emanetOzet)
    : ITupAracStokRaporuSozlesmesi
{
    private readonly TimeProvider zaman = zaman ?? throw new ArgumentNullException(nameof(zaman));
    private readonly IStokLokasyonDetaySozlesmesi stokDetay =
        stokDetay ?? throw new ArgumentNullException(nameof(stokDetay));
    private readonly IMusteriEmanetOzetSozlesmesi emanetOzet =
        emanetOzet ?? throw new ArgumentNullException(nameof(emanetOzet));

    public async Task<TupAracStokRaporu> UretAsync(
        DbConnection baglanti,
        Guid isletmeId,
        CancellationToken iptal = default)
    {
        ArgumentNullException.ThrowIfNull(baglanti);

        var stokSatirlari = await stokDetay.ListeAsync(baglanti, isletmeId, iptal);
        var emanetSatirlari = await emanetOzet.ListeAsync(baglanti, isletmeId, iptal);

        // Musteri lokasyon bakiyesi: (musteri, tup turu) -> dolu+bos.
        var musteriBakiye = stokSatirlari
            .Where(satir =>
                satir.LokasyonTuru == "Musteri" &&
                satir.MusteriId is not null &&
                satir.TupTuruId is not null)
            .GroupBy(satir => (MusteriId: satir.MusteriId!.Value, satir.TupTuruId!.Value))
            .ToDictionary(
                grup => grup.Key,
                grup => grup.Sum(satir => satir.DoluAdet + satir.BosAdet));

        var emanetler = emanetSatirlari
            .Select(emanet =>
            {
                musteriBakiye.TryGetValue(
                    (emanet.MusteriId, emanet.TupTuruId), out var adet);
                return new EmanetRaporSatiri(
                    emanet.MusteriId,
                    emanet.TupTuruId,
                    adet,
                    emanet.DepozitoBirimTutari,
                    emanet.DepozitoBirimTutari * adet);
            })
            .OrderBy(satir => satir.MusteriId)
            .ThenBy(satir => satir.TupTuruId)
            .ToList();

        var lokasyonlar = stokSatirlari
            .Select(satir => new StokRaporSatiri(
                satir.LokasyonId,
                satir.LokasyonTuru,
                satir.DepoId,
                satir.AracId,
                satir.MusteriId,
                satir.TupTuruId,
                satir.DoluAdet,
                satir.BosAdet))
            .OrderBy(satir => satir.LokasyonTuru)
            .ThenBy(satir => satir.LokasyonId)
            .ThenBy(satir => satir.TupTuruId)
            .ToList();

        var kaynakVersiyon = stokSatirlari
            .Select(satir => satir.GuncellemeZamani)
            .Where(damga => damga is not null)
            .Max();

        return new TupAracStokRaporu(
            zaman.GetUtcNow(),
            kaynakVersiyon,
            lokasyonlar,
            emanetler);
    }
}
