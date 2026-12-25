using System.Data.Common;

namespace TupBayiProje.Moduller.Orders.Sozlesmeler;

// TBP-184 / SOT-ORD-002 + SOT-REP-001: dispatch gorevlerinin salt-okunur
// ozet contract'i — gorev state'inin sahibi Orders'tir; Reporting
// kurye+dispatch kompozisyonunu yalniz bu contract'tan besler. Kurye
// ve arac kimlikleri atama anindaki snapshot'tir (teslimat_gorev).
// Yalniz okur: cagiranin baglantisi uzerinde calisir, transaction
// istemez, gorev state'ini degistirmez.
public sealed record KuryeGorevSatiri(
    Guid KuryeId,
    int AtanmisAdet,
    int TamamlananAdet,
    int IptalAdet,
    int BasarisizAdet);

public sealed record AracGorevSatiri(
    Guid AracId,
    int AktifGorevAdedi,
    decimal AktifGerekliKapasiteKg);

public sealed record DispatchGorevOzeti(
    int BekleyenGorevAdedi,
    IReadOnlyList<KuryeGorevSatiri> Kuryeler,
    IReadOnlyList<AracGorevSatiri> Araclar,
    // Tenant gorev kaydinin son gecis zamani; tenant'ta hic gorev
    // yoksa null.
    DateTimeOffset? KaynakVersiyon);

public interface IDispatchGorevOzetSozlesmesi
{
    Task<DispatchGorevOzeti> OzetAsync(
        DbConnection baglanti,
        Guid isletmeId,
        CancellationToken iptal = default);
}
