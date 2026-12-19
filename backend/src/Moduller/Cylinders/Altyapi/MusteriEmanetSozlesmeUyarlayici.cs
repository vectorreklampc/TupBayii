using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TupBayiProje.Moduller.Cylinders.Domain;
using TupBayiProje.Moduller.Cylinders.Sozlesmeler;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Cylinders.Altyapi;

// TBP-122 / SOT-CYL-003 / Satis-POS sozlesmesi 2.3 adim 4:
// IMusteriEmanetSozlesmesi implementasyonu. Cagiranin baglantisi ve
// transaction'ina katilir — emanet yazimi cagiranin tek commit
// sinirina katilir; kismi commit gorunmez. Aktif emanet yoksa acilir,
// varsa depozito birim tutari son anlasmaya guncellenir (idempotent
// upsert; ayni girdi tekrarinda durum degismez).
// Serilestirme: okuma-yazma ikilisi (musteri, tup turu) bazinda
// transaction-scoped advisory lock ile korunur — eszamanli iki ilk
// acilisin ux_emanet_aktif uzerinde 23505'e dusmesi (ve tx'in abort
// olmasi) kilit siralamasiyla onlenir.
public sealed class MusteriEmanetSozlesmeUyarlayici(DogrulanmisTenantBaglami tenantBaglami)
    : IMusteriEmanetSozlesmesi
{
    // Emanet serilestirmesinin advisory-lock namespace'i — cari
    // posting'in 20261214'uyle cakismaz; ayri anahtar alanidir.
    private const int EmanetKilitNamespace = 20261222;

    private readonly DogrulanmisTenantBaglami tenantBaglami =
        tenantBaglami ?? throw new ArgumentNullException(nameof(tenantBaglami));

    public async Task<Guid> EmanetIsleAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid musteriId,
        Guid tupTuruId,
        decimal depozitoBirimTutari,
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

        // Okuma-ilkacilis yarisi onden serilestirilir — tx-scoped kilit,
        // commit/rollback'te otomatik birakilir (MusteriCariUclari
        // kalibi; namespace cari'ninkinden farkli).
        await using (var kilitKomutu = new NpgsqlCommand(
            $"SELECT pg_advisory_xact_lock({EmanetKilitNamespace}, " +
            $"hashtext('{musteriId:D}:{tupTuruId:D}'))",
            (NpgsqlConnection)baglanti,
            (NpgsqlTransaction)islem))
        {
            await kilitKomutu.ExecuteNonQueryAsync(iptal);
        }

        var secenekler = new DbContextOptionsBuilder<CylindersTenantVeritabaniBaglami>()
            .UseNpgsql(baglanti)
            .Options;
        await using var baglam = new CylindersTenantVeritabaniBaglami(secenekler, tenantBaglami);
        await baglam.Database.UseTransactionAsync(islem, iptal);

        var mevcut = await baglam.MusteriTupEmanetleri.SingleOrDefaultAsync(
            emanet =>
                emanet.IsletmeId == isletmeId &&
                emanet.MusteriId == musteriId &&
                emanet.TupTuruId == tupTuruId &&
                emanet.Durum == EmanetDurumu.Aktif,
            iptal);

        if (mevcut is not null)
        {
            if (mevcut.DepozitoBirimTutari != depozitoBirimTutari)
            {
                mevcut.DepozitoGuncelle(depozitoBirimTutari);
                await baglam.SaveChangesAsync(iptal);
            }

            return mevcut.Id;
        }

        var emanet = MusteriTupEmaneti.Olustur(
            isletmeId, musteriId, tupTuruId, depozitoBirimTutari, simdi);
        baglam.MusteriTupEmanetleri.Add(emanet);
        await baglam.SaveChangesAsync(iptal);
        return emanet.Id;
    }
}
