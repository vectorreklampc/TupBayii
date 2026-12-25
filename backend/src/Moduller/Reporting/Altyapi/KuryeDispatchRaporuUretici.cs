using System.Data.Common;
using TupBayiProje.Moduller.Fleet.Sozlesmeler;
using TupBayiProje.Moduller.Orders.Sozlesmeler;
using TupBayiProje.Moduller.Reporting.Sozlesmeler;

namespace TupBayiProje.Moduller.Reporting.Altyapi;

// TBP-184 / SOT-REP-001: IKuryeDispatchRaporuSozlesmesi implementasyonu.
// Anlik kompozisyon — Orders gorev ozeti ve Fleet arac listesi tek
// baglantida ardisik okunur; sonuc saklanmaz, kaynak domain state'i
// degistirilemez. Arac satiri Fleet olgularini (kapasite, aktiflik)
// Orders'in aktif gorev olgulariyla birlestirir; uygunluk karari
// burada verilmez (sozlesme 3.4). Gorevi olmayan arac 0/0 ile listelenir.
public sealed class KuryeDispatchRaporuUretici(
    TimeProvider zaman,
    IDispatchGorevOzetSozlesmesi gorevOzet,
    IAracRaporSozlesmesi aracRapor)
    : IKuryeDispatchRaporuSozlesmesi
{
    private readonly TimeProvider zaman = zaman ?? throw new ArgumentNullException(nameof(zaman));
    private readonly IDispatchGorevOzetSozlesmesi gorevOzet =
        gorevOzet ?? throw new ArgumentNullException(nameof(gorevOzet));
    private readonly IAracRaporSozlesmesi aracRapor =
        aracRapor ?? throw new ArgumentNullException(nameof(aracRapor));

    public async Task<KuryeDispatchRaporu> UretAsync(
        DbConnection baglanti,
        Guid isletmeId,
        CancellationToken iptal = default)
    {
        ArgumentNullException.ThrowIfNull(baglanti);

        var gorevler = await gorevOzet.OzetAsync(baglanti, isletmeId, iptal);
        var filo = await aracRapor.ListeAsync(baglanti, isletmeId, iptal);

        var aktifGorevler = gorevler.Araclar.ToDictionary(a => a.AracId);
        var araclar = filo.Araclar
            .Select(arac =>
            {
                aktifGorevler.TryGetValue(arac.AracId, out var gorev);
                return new AracDispatchSatiri(
                    arac.AracId,
                    arac.Plaka,
                    arac.KapasiteKg,
                    arac.AktifMi,
                    gorev?.AktifGorevAdedi ?? 0,
                    gorev?.AktifGerekliKapasiteKg ?? 0m);
            })
            .ToList();

        var kuryeler = gorevler.Kuryeler
            .Select(k => new KuryeDispatchSatiri(
                k.KuryeId, k.AtanmisAdet, k.TamamlananAdet, k.IptalAdet, k.BasarisizAdet))
            .ToList();

        return new KuryeDispatchRaporu(
            zaman.GetUtcNow(),
            gorevler.KaynakVersiyon,
            filo.KaynakVersiyon,
            gorevler.BekleyenGorevAdedi,
            kuryeler,
            araclar);
    }
}
