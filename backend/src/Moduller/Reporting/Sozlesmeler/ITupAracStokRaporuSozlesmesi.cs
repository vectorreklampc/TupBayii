using System.Data.Common;

namespace TupBayiProje.Moduller.Reporting.Sozlesmeler;

// TBP-182 / SOT-REP-001 + Rapor-ve-Bildirim sozlesmesi 2-3-4: tup+arac
// stok raporu Reporting'in cross-domain anlik query response
// kompozisyonudur (sozlesme 3.2-b) — saklanmaz, projection sayilmaz,
// rebuild/uyum sarti uygulanmaz. Stok satirlari Inventory'nin
// ledger-turevli StokBakiye projection'indan (SOT-INV-003), emanet
// ozeti Cylinders'in Aktif emanet kayitlarindan (SOT-CYL-003) gelir;
// emanet fiziksel adedi musteri lokasyon bakiyesinden turetilir
// (paralel bakiye yok — SOT-CYL-003 sinir kurali).
// kaynakVersiyon = projection'in son kaynak damgasi (stok_bakiye
// guncelleme_zamani max'i); hic stok izi yoksa null — uc katmani
// bu durumda RAPOR_KAYNAK_YOK ile fail-closed reddeder.
public sealed record StokRaporSatiri(
    Guid LokasyonId,
    string LokasyonTuru,
    Guid? DepoId,
    Guid? AracId,
    Guid? MusteriId,
    Guid? TupTuruId,
    int DoluAdet,
    int BosAdet);

public sealed record EmanetRaporSatiri(
    Guid MusteriId,
    Guid TupTuruId,
    int EmanetAdet,
    decimal DepozitoBirimTutari,
    decimal DepozitoToplam);

public sealed record TupAracStokRaporu(
    DateTimeOffset UretilmeZamani,
    DateTimeOffset? KaynakVersiyon,
    IReadOnlyList<StokRaporSatiri> Lokasyonlar,
    IReadOnlyList<EmanetRaporSatiri> Emanetler);

public interface ITupAracStokRaporuSozlesmesi
{
    Task<TupAracStokRaporu> UretAsync(
        DbConnection baglanti,
        Guid isletmeId,
        CancellationToken iptal = default);
}
