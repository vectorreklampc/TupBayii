using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using TupBayiProje.Moduller.Accounting.Sozlesmeler;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Accounting.Altyapi;

// TBP-180 / SOT-ACC-001/002: IFinansOzetSozlesmesi implementasyonu.
// Dashboard ozeti mevcut RaporKasaGun ve RaporCariBakiye
// projection'larindan okunur — ledger yeniden hesaplanmaz, yeni
// authoritative kaynak uretilmez. kaynakZamani iki projection'in
// damgalarinin en yenisi olarak raporlanir.
public sealed class FinansOzetUyarlayici(DogrulanmisTenantBaglami tenantBaglami)
    : IFinansOzetSozlesmesi
{
    private readonly DogrulanmisTenantBaglami tenantBaglami =
        tenantBaglami ?? throw new ArgumentNullException(nameof(tenantBaglami));

    public async Task<FinansOzet> OzetAsync(
        DbConnection baglanti,
        Guid isletmeId,
        CancellationToken iptal = default)
    {
        ArgumentNullException.ThrowIfNull(baglanti);
        await using var baglam = BaglamKur(baglanti);

        var sonKasaGunleri = await baglam.RaporKasaGunler.AsNoTracking()
            .Where(r => r.IsletmeId == isletmeId)
            .GroupBy(r => r.IsGunu)
            .Select(g => new
            {
                IsGunu = g.Key,
                NakitGiris = g.Sum(r => r.NakitGiris),
                NakitCikis = g.Sum(r => r.NakitCikis),
                KartToplam = g.Sum(r => r.KartToplam),
                BankaToplam = g.Sum(r => r.BankaToplam),
                SatirSayisi = g.Sum(r => r.SatirSayisi),
                GuncellemeZamani = g.Max(r => r.GuncellemeZamani),
            })
            .OrderByDescending(g => g.IsGunu)
            .FirstOrDefaultAsync(iptal);

        var cariOzet = await baglam.RaporCariBakiyeler.AsNoTracking()
            .Where(r => r.IsletmeId == isletmeId)
            .GroupBy(_ => 1)
            .Select(g => new
            {
                NetBakiye = g.Sum(r => r.BorcToplam - r.AlacakToplam),
                MusteriSayisi = g.Count(),
                SonKayitZamani = g.Max(r => r.SonKayitZamani),
            })
            .SingleOrDefaultAsync(iptal);

        DateTimeOffset? kaynakZamani = (sonKasaGunleri?.GuncellemeZamani, cariOzet?.SonKayitZamani) switch
        {
            (DateTimeOffset kasa, DateTimeOffset cari) => kasa > cari ? kasa : cari,
            (DateTimeOffset kasa, null) => kasa,
            (null, DateTimeOffset cari) => cari,
            _ => null,
        };

        return new FinansOzet(
            sonKasaGunleri?.IsGunu,
            sonKasaGunleri?.NakitGiris ?? 0m,
            sonKasaGunleri?.NakitCikis ?? 0m,
            sonKasaGunleri?.KartToplam ?? 0m,
            sonKasaGunleri?.BankaToplam ?? 0m,
            sonKasaGunleri?.SatirSayisi ?? 0,
            cariOzet?.NetBakiye ?? 0m,
            cariOzet?.MusteriSayisi ?? 0,
            kaynakZamani);
    }

    private AccountingTenantVeritabaniBaglami BaglamKur(DbConnection baglanti)
    {
        var secenekler = new DbContextOptionsBuilder<AccountingTenantVeritabaniBaglami>()
            .UseNpgsql(baglanti)
            .Options;
        return new AccountingTenantVeritabaniBaglami(secenekler, tenantBaglami);
    }
}
