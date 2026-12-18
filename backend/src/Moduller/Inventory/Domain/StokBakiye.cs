namespace TupBayiProje.Moduller.Inventory.Domain;

// SOT-INV-003 / ADR-005: hareket defterinden uretilen stok projection'i.
// Authoritative degildir ve ledger'dan deterministik olarak yeniden
// kurulabilir; dogrudan yazim veri katmaninda engellidir — miktar
// yalnizca hareket trigger'iyla degisir.
public sealed class StokBakiye
{
    // EF materialization baglamasi; dogrudan uretim yoktur.
    private StokBakiye(
        Guid isletmeId,
        Guid lokasyonId,
        Guid tupTuruId,
        StokDurumu stokDurumu,
        int miktar,
        DateTimeOffset guncellemeZamani)
    {
        IsletmeId = isletmeId;
        LokasyonId = lokasyonId;
        TupTuruId = tupTuruId;
        StokDurumu = stokDurumu;
        Miktar = miktar;
        GuncellemeZamani = guncellemeZamani;
    }

    public Guid IsletmeId { get; private set; }

    public Guid LokasyonId { get; private set; }

    public Guid TupTuruId { get; private set; }

    public StokDurumu StokDurumu { get; private set; }

    public int Miktar { get; private set; }

    public DateTimeOffset GuncellemeZamani { get; private set; }
}
