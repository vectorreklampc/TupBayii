using TupBayiProje.Moduller.Sync.Domain;
using TupBayiProje.Moduller.Sync.Sozlesmeler;

namespace TupBayiProje.Moduller.Sync.Altyapi;

// TBP-160 / sozlesme §4: cozumleyici kutugunun kapali-kume
// implementasyonu. Yalniz §3 Acik matrisindeki komut tipleri kaydedilebilir
// — matris disi tip veya cift kayit kurulum hatasidir (sessiz overlay yok).
public sealed class SenkronKomutCozumKutugu : ISenkronKomutCozumleyiciKutugu
{
    private readonly IReadOnlyDictionary<string, ISenkronKomutCozumleyici> _harita;

    public SenkronKomutCozumKutugu(
        IReadOnlyDictionary<string, ISenkronKomutCozumleyici> kayitlar)
    {
        ArgumentNullException.ThrowIfNull(kayitlar);
        var harita = new Dictionary<string, ISenkronKomutCozumleyici>(StringComparer.Ordinal);
        foreach (var (tip, cozumleyici) in kayitlar)
        {
            if (!KomutTipiKumesi.AcikMi(tip))
            {
                throw new ArgumentException(
                    $"COZUMLEYICI_KOMUT_TIPI: matris disi tip kaydedilemez: {tip}",
                    nameof(kayitlar));
            }
            ArgumentNullException.ThrowIfNull(cozumleyici);
            if (!harita.TryAdd(tip, cozumleyici))
            {
                throw new ArgumentException(
                    $"COZUMLEYICI_CAKISMA: tip icin cift kayit: {tip}",
                    nameof(kayitlar));
            }
        }
        _harita = harita;
    }

    public ISenkronKomutCozumleyici? Bul(string komutTipi) =>
        _harita.GetValueOrDefault(komutTipi);
}
