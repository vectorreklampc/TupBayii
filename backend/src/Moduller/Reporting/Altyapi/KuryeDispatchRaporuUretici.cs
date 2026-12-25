using System.Data;
using System.Data.Common;
using TupBayiProje.Moduller.Delivery.Sozlesmeler;
using TupBayiProje.Moduller.Fleet.Sozlesmeler;
using TupBayiProje.Moduller.Orders.Sozlesmeler;
using TupBayiProje.Moduller.Reporting.Sozlesmeler;

namespace TupBayiProje.Moduller.Reporting.Altyapi;

// TBP-184 / SOT-REP-001: IKuryeDispatchRaporuSozlesmesi implementasyonu.
// Anlik kompozisyon — Orders gorev ozeti, Delivery denemeleri ve Fleet
// arac listesi tek snapshot'tan okunur; sonuc saklanmaz, kaynak domain
// state'i degistirilemez. Arac satiri Fleet olgularini (kapasite, aktiflik)
// Orders'in aktif gorev olgulariyla birlestirir; uygunluk karari
// burada verilmez (sozlesme 3.4). Gorevi olmayan arac 0/0 ile listelenir.
public sealed class KuryeDispatchRaporuUretici(
    TimeProvider zaman,
    IDispatchGorevOzetSozlesmesi gorevOzet,
    ITeslimatPerformansRaporSozlesmesi teslimatRapor,
    IAracRaporSozlesmesi aracRapor)
    : IKuryeDispatchRaporuSozlesmesi
{
    private readonly TimeProvider zaman = zaman ?? throw new ArgumentNullException(nameof(zaman));
    private readonly IDispatchGorevOzetSozlesmesi gorevOzet =
        gorevOzet ?? throw new ArgumentNullException(nameof(gorevOzet));
    private readonly ITeslimatPerformansRaporSozlesmesi teslimatRapor =
        teslimatRapor ?? throw new ArgumentNullException(nameof(teslimatRapor));
    private readonly IAracRaporSozlesmesi aracRapor =
        aracRapor ?? throw new ArgumentNullException(nameof(aracRapor));

    public async Task<KuryeDispatchRaporu> UretAsync(
        DbConnection baglanti,
        Guid isletmeId,
        DateOnly baslangic,
        DateOnly bitis,
        CancellationToken iptal = default)
    {
        ArgumentNullException.ThrowIfNull(baglanti);
        var (ilk, son) = IsGunu.Aralik(baslangic, bitis);

        await using var islem = await baglanti.BeginTransactionAsync(
            IsolationLevel.RepeatableRead, iptal);
        var gorevler = await gorevOzet.OzetAsync(baglanti, isletmeId, ilk, son, iptal);
        var denemeler = await teslimatRapor.GorevBasarisizDenemeleriAsync(
            baglanti, isletmeId, ilk, son, iptal);
        var gorevKuryeleri = await gorevOzet.GorevKuryeleriAsync(
            baglanti, isletmeId, denemeler.Gorevler.Select(d => d.GorevId).ToList(), iptal);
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

        // Kuryesi cozulemeyen deneme veri bozuklugudur; indeksleyici hata
        // verir, deneme rapordan sessizce dusmez.
        var kuryeDenemeleri = denemeler.Gorevler
            .GroupBy(d => gorevKuryeleri[d.GorevId])
            .ToDictionary(g => g.Key, g => g.Sum(d => d.BasarisizDenemeAdet));
        var kuryeGorevleri = gorevler.Kuryeler.ToDictionary(k => k.KuryeId);
        // Denemesi aralikta, gorev kapanisi aralik disinda olan kurye de listelenir.
        var kuryeler = kuryeGorevleri.Keys.Union(kuryeDenemeleri.Keys).Order()
            .Select(kuryeId =>
            {
                kuryeGorevleri.TryGetValue(kuryeId, out var gorev);
                return new KuryeDispatchSatiri(
                    kuryeId,
                    gorev?.AtanmisAdet ?? 0,
                    gorev?.TamamlananAdet ?? 0,
                    gorev?.IptalAdet ?? 0,
                    gorev?.BasarisizAdet ?? 0,
                    kuryeDenemeleri.GetValueOrDefault(kuryeId));
            })
            .ToList();

        return new KuryeDispatchRaporu(
            zaman.GetUtcNow(),
            baslangic,
            bitis,
            gorevler.KaynakVersiyon,
            filo.KaynakVersiyon,
            denemeler.KaynakVersiyon,
            gorevler.BekleyenGorevAdedi,
            kuryeler,
            araclar);
    }
}
