using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TupBayiProje.Moduller.Cylinders.Sozlesmeler;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Cylinders.Altyapi;

// TBP-123 / SOT-CYL-002 / Satis-POS sozlesmesi 2.5:
// IDegisimPolitikasiSozlesmesi implementasyonu. Cagiranin baglantisi
// ve transaction'ina katilir — yalniz okuma yapar; gecerli-karar
// kurali "sorgunun gordugu committed kabul listesi"dir. Ayni tur
// degisimi implicit izinlidir; capraz turde isletmenin
// farkli_marka_degisimi_izinli ana anahtari acik, iade markasi aktif
// kabul listesinde (harf-duyarsiz) ve iade/satis kapasiteleri esit
// olmalidir (TBP-124: ana-anahtar kontrolu eklendi).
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

        // Isletme ana anahtari: farkli_marka_degisimi_izinli=false ise
        // capraz degisim kabul listesinden bagimsiz kapalidir (Tenant
        // Operations ayari, cagiranin tx'i icinde okunur — degerlendirme
        // anindaki committed deger gecerlidir; satir yoksa fail-closed
        // kapali sayilir).
        var markaIzinli = await IsletmeMarkaIzniOkuAsync(baglanti, islem, isletmeId, iptal);
        if (!markaIzinli)
        {
            return new DegisimKarari(
                false, false, iadeTuru.Marka, iadeTuru.KapasiteKg,
                "Isletme ayarlarinda farkli marka tup degisimi kapali.");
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

    // Tenant Operations'in isletme politikasini cagiranin tx'i icinde
    // okur — modul sinirinda yalniz okuma; ayar satiri yoksa kisitli
    // varsayilan false doner (fail-closed, Olustur varsayilaniyla ayni).
    private static async Task<bool> IsletmeMarkaIzniOkuAsync(
        DbConnection baglanti, DbTransaction islem, Guid isletmeId, CancellationToken iptal)
    {
        await using var komut = new NpgsqlCommand(
            "SELECT farkli_marka_degisimi_izinli " +
            "FROM tup.isletme_operasyon_ayarlari WHERE isletme_id = @isletme",
            (NpgsqlConnection)baglanti,
            (NpgsqlTransaction)islem);
        komut.Parameters.AddWithValue("isletme", isletmeId);
        var deger = await komut.ExecuteScalarAsync(iptal);
        return deger is bool bayrak && bayrak;
    }
}
