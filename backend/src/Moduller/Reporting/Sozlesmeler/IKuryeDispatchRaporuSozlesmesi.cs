using System.Data.Common;

namespace TupBayiProje.Moduller.Reporting.Sozlesmeler;

// TBP-184 / SOT-REP-001 + Rapor-ve-Bildirim sozlesmesi 2-3-4: kurye,
// dispatch ve arac uygunluk raporu Reporting'in cross-domain anlik
// kompozisyonudur (sozlesme 3.2-b) — saklanmaz, projection sayilmaz,
// rebuild/uyum sarti uygulanmaz. Gorev sayilari Orders'in
// (SOT-ORD-002), arac kapasite/aktiflik Fleet'in (SOT-FLT-001)
// contract'indan gelir; kaynak basina damga ayri tasinir (sozlesme 4).
// Uygunluk kurali burada yeniden hesaplanmaz (sozlesme 3.4): arac
// satiri yalniz sahip domainlerin olgularini birlestirir.
// Her iki kaynak damgasi da null ise uc katmani RAPOR_KAYNAK_YOK ile
// fail-closed reddeder.
public sealed record KuryeDispatchSatiri(
    Guid KuryeId,
    int AtanmisAdet,
    int TamamlananAdet,
    int IptalAdet,
    int BasarisizAdet);

public sealed record AracDispatchSatiri(
    Guid AracId,
    string Plaka,
    decimal KapasiteKg,
    bool AktifMi,
    int AktifGorevAdedi,
    decimal AktifGerekliKapasiteKg);

public sealed record KuryeDispatchRaporu(
    DateTimeOffset UretilmeZamani,
    DateTimeOffset? SiparisKaynakVersiyonu,
    DateTimeOffset? FiloKaynakVersiyonu,
    int BekleyenGorevAdedi,
    IReadOnlyList<KuryeDispatchSatiri> Kuryeler,
    IReadOnlyList<AracDispatchSatiri> Araclar);

public interface IKuryeDispatchRaporuSozlesmesi
{
    Task<KuryeDispatchRaporu> UretAsync(
        DbConnection baglanti,
        Guid isletmeId,
        CancellationToken iptal = default);
}
