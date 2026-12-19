using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using TupBayiProje.Moduller.Cylinders.Sozlesmeler;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Cylinders.Altyapi;

// TBP-123 / SOT-CYL-002 / Satis-POS sozlesmesi 2.5:
// IDegisimPolitikasiSozlesmesi implementasyonu. Cagiranin baglantisi
// ve transaction'ina katilir — yalniz okuma yapar; gecerli-karar
// kurali "sorgunun gordugu committed kabul listesi"dir. Ayni tur
// degisimi implicit izinlidir; capraz turde iade markasi aktif kabul
// listesinde (harf-duyarsiz) ve iade/satis kapasiteleri esit olmalidir.
public sealed class DegisimPolitikasiSozlesmeUyarlayici(DogrulanmisTenantBaglami tenantBaglami)
    : IDegisimPolitikasiSozlesmesi
{
    private readonly DogrulanmisTenantBaglami tenantBaglami =
        tenantBaglami ?? throw new ArgumentNullException(nameof(tenantBaglami));

    public async Task<DegisimKarari> DegerlendirAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid iadeTupTuruId,
        Guid satisTupTuruId,
        CancellationToken iptal = default)
    {
        ArgumentNullException.ThrowIfNull(baglanti);
        ArgumentNullException.ThrowIfNull(islem);
        if (islem.Connection != baglanti)
        {
            throw new ArgumentException(
                "Islem baglantisi verilen baglantiyla ayni olmalidir.", nameof(islem));
        }

        var secenekler = new DbContextOptionsBuilder<CylindersTenantVeritabaniBaglami>()
            .UseNpgsql(baglanti)
            .Options;
        await using var baglam = new CylindersTenantVeritabaniBaglami(secenekler, tenantBaglami);
        await baglam.Database.UseTransactionAsync(islem, iptal);

        var iadeTuru = await baglam.TupTurleri.SingleOrDefaultAsync(
            tur => tur.IsletmeId == isletmeId && tur.Id == iadeTupTuruId, iptal);
        var satisTuru = await baglam.TupTurleri.SingleOrDefaultAsync(
            tur => tur.IsletmeId == isletmeId && tur.Id == satisTupTuruId, iptal);

        if (iadeTuru is null || satisTuru is null)
        {
            return new DegisimKarari(
                false, false, string.Empty, 0m,
                "Iade veya satis tup turu isletmede bulunamadi.");
        }

        // Ayni tur degisimi implicit izinlidir — kabul listesine girmez.
        if (iadeTupTuruId == satisTupTuruId)
        {
            return new DegisimKarari(
                true, true, iadeTuru.Marka, iadeTuru.KapasiteKg, null);
        }

        // Capraz tur: iade markasi aktif kabul listesinde (harf-
        // duyarsiz tam eslesme — ILIKE degil, joker karakter semantigi
        // tasimaz) ve fiziksel degisim icin kapasiteler esit olmalidir.
        // Aktif kabul listesi kucuk tutulur; bellek ici OrdinalIgnoreCase
        // karsilastirmasi kulturden bagimsizdir.
        var aktifMarkalar = await baglam.TupDegisimKabulleri
            .Where(kabul => kabul.IsletmeId == isletmeId && kabul.PasiflestirmeZamani == null)
            .Select(kabul => kabul.Marka)
            .ToListAsync(iptal);
        var kabuldeMi = aktifMarkalar.Any(
            marka => string.Equals(marka, iadeTuru.Marka, StringComparison.OrdinalIgnoreCase));

        if (!kabuldeMi)
        {
            return new DegisimKarari(
                false, false, iadeTuru.Marka, iadeTuru.KapasiteKg,
                $"Iade markasi '{iadeTuru.Marka}' isletmenin aktif degisim kabul listesinde degil.");
        }

        if (iadeTuru.KapasiteKg != satisTuru.KapasiteKg)
        {
            return new DegisimKarari(
                false, false, iadeTuru.Marka, iadeTuru.KapasiteKg,
                $"Kapasiteler esit degil: iade {iadeTuru.KapasiteKg} kg, satis {satisTuru.KapasiteKg} kg.");
        }

        return new DegisimKarari(true, false, iadeTuru.Marka, iadeTuru.KapasiteKg, null);
    }
}
