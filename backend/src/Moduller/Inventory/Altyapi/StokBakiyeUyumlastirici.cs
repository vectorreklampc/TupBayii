using Microsoft.EntityFrameworkCore;
using TupBayiProje.Moduller.Inventory.Domain;

namespace TupBayiProje.Moduller.Inventory.Altyapi;

// SOT-INV-003 / ADR-005: Inventory'nin drift tespit ve onarim sahipligi.
// Ledger'dan bagimsiz hesaplanan net bakiye projection'la karsilastirilir;
// her calisma stok_uyum'a gorunur kayit birakir. Duzeltme yalnizca
// tup.stok_bakiye_rebuild ile yapilir — rebuild deterministik olarak
// ayni ledger'dan ayni projection'i uretir. Hesap, onarim ve uyum
// kaydi tek transaction sinirindadir (INV-STK-005).
public sealed class StokBakiyeUyumlastirici(InventoryTenantVeritabaniBaglami baglam)
{
    public sealed record UyumKalemi(
        Guid LokasyonId, Guid TupTuruId, StokDurumu Durum, int DefterDegeri, int ProjectionDegeri);

    public sealed record UyumSonucu(
        Guid UyumId, bool DriftVar, IReadOnlyList<UyumKalemi> Farklar, bool Onarildi);

    // onar=true iken drift varsa projection rebuild edilir; aksi
    // halde yalniz tespit ve kayit yapilir.
    public async Task<UyumSonucu> UyumlaAsync(
        Guid isletmeId, bool onar, CancellationToken cancellationToken = default)
    {
        await using var islem = await baglam.Database.BeginTransactionAsync(cancellationToken);

        // Ledger'i calisma boyunca dondur: hareket INSERT'i (ROW
        // EXCLUSIVE) bu kilitle cakisir, okuma ile rebuild arasinda
        // yeni hareket commit'lenemez — rapor ile rebuild ayni
        // ledger'i gorur. Kilit ilk is oldugundan uyum beklerken
        // hicbir kilit tutmaz; eszamanli hareketle deadlock olusmaz.
        await baglam.Database.ExecuteSqlAsync(
            $"LOCK TABLE tup.stok_hareket IN SHARE ROW EXCLUSIVE MODE", cancellationToken);

        // Ledger'dan bagimsiz net hesap — rebuild fonksiyonunun
        // mantiginin C# karsiligi; iki hesap birbirini dogrular.
        var defterNet = await baglam.Database
            .SqlQuery<DefterSatiri>($"""
                SELECT lokasyon_id AS "LokasyonId", tup_turu_id AS "TupTuruId",
                       stok_durumu AS "Durum", sum(delta) AS "Miktar"
                FROM (
                    SELECT kaynak_lokasyon_id AS lokasyon_id, tup_turu_id,
                           kaynak_durumu AS stok_durumu, -miktar AS delta
                    FROM tup.stok_hareket
                    WHERE isletme_id = {isletmeId} AND kaynak_lokasyon_id IS NOT NULL
                    UNION ALL
                    SELECT hedef_lokasyon_id, tup_turu_id, hedef_durumu, miktar
                    FROM tup.stok_hareket
                    WHERE isletme_id = {isletmeId} AND hedef_lokasyon_id IS NOT NULL
                ) h
                GROUP BY lokasyon_id, tup_turu_id, stok_durumu
                """)
            .ToListAsync(cancellationToken);

        var bakiyeler = await baglam.StokBakiyeler
            .Where(b => b.IsletmeId == isletmeId)
            .ToListAsync(cancellationToken);

        var defterHarita = defterNet
            .ToDictionary(d => (d.LokasyonId, d.TupTuruId, Durum: Enum.Parse<StokDurumu>(d.Durum)), d => d.Miktar);
        var farklar = new List<UyumKalemi>();

        foreach (var bakiye in bakiyeler)
        {
            var anahtar = (bakiye.LokasyonId, bakiye.TupTuruId, bakiye.StokDurumu);
            var defterDegeri = defterHarita.GetValueOrDefault(anahtar, 0);
            if (defterDegeri != bakiye.Miktar)
            {
                farklar.Add(new UyumKalemi(
                    bakiye.LokasyonId, bakiye.TupTuruId, bakiye.StokDurumu,
                    defterDegeri, bakiye.Miktar));
            }

            defterHarita.Remove(anahtar);
        }

        // Ledger'da izi olup projection'da satiri olmayanlar.
        foreach (var (anahtar, miktar) in defterHarita)
        {
            farklar.Add(new UyumKalemi(anahtar.LokasyonId, anahtar.TupTuruId, anahtar.Durum, miktar, 0));
        }

        var onarildi = onar && farklar.Count > 0;
        if (onarildi)
        {
            await baglam.Database.ExecuteSqlAsync(
                $"SELECT tup.stok_bakiye_rebuild({isletmeId})", cancellationToken);
        }

        var uyum = StokUyum.Olustur(
            isletmeId,
            farklar.Count > 0,
            farklar.Count,
            onarildi,
            farklar.Count == 0 ? "drift yok" : DetayMetni(farklar),
            DateTimeOffset.UtcNow);
        baglam.StokUyumlar.Add(uyum);
        await baglam.SaveChangesAsync(cancellationToken);
        await islem.CommitAsync(cancellationToken);

        return new UyumSonucu(uyum.Id, farklar.Count > 0, farklar, onarildi);
    }

    // Fark sayisi sinirsizken detay 4000 char'dir — kalan farklar
    // sayiyla isaretlenir; kayit buyuk drift'te de duser.
    private static string DetayMetni(List<UyumKalemi> farklar)
    {
        var parcalar = farklar.Select(f =>
            $"{f.LokasyonId}:{f.TupTuruId}:{f.Durum} {f.ProjectionDegeri}->{f.DefterDegeri}").ToList();
        var detay = string.Join("; ", parcalar);
        if (detay.Length <= 4000)
        {
            return detay;
        }

        var eklenen = 0;
        var uzunluk = 0;
        foreach (var parca in parcalar)
        {
            uzunluk += parca.Length + (eklenen > 0 ? 2 : 0);
            if (uzunluk > 3900)
            {
                break;
            }

            eklenen++;
        }

        return string.Join("; ", parcalar.Take(eklenen)) + $"; ... (+{farklar.Count - eklenen} fark daha)";
    }

    private sealed class DefterSatiri
    {
        public Guid LokasyonId { get; set; }

        public Guid TupTuruId { get; set; }

        public string Durum { get; set; } = string.Empty;

        public int Miktar { get; set; }
    }
}
