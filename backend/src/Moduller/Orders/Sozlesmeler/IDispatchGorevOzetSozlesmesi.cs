using System.Data.Common;

namespace TupBayiProje.Moduller.Orders.Sozlesmeler;

// TBP-184 / SOT-ORD-002 + SOT-REP-001: dispatch gorevlerinin salt-okunur
// ozet contract'i — gorev state'inin sahibi Orders'tir; Reporting
// kurye+dispatch kompozisyonunu yalniz bu contract'tan besler. Kurye
// ve arac kimlikleri atama anindaki snapshot'tir (teslimat_gorev).
// Yalniz okur: cagiranin baglantisi ve varsa transaction'i uzerinde
// calisir, gorev state'ini degistirmez.
public sealed record KuryeGorevSatiri(
    Guid KuryeId,
    // Atandi durumundaki gorevler; araliktan bagimsiz anlik sayim.
    int AtanmisAdet,
    // Asagidaki uc sayi aralikta kapanan gorevlerdir.
    int TamamlananAdet,
    int IptalAdet,
    int BasarisizAdet);

public sealed record AracGorevSatiri(
    Guid AracId,
    int AktifGorevAdedi,
    decimal AktifGerekliKapasiteKg);

public sealed record DispatchGorevOzeti(
    int BekleyenGorevAdedi,
    // Yalniz aktif gorevi veya aralikta kapanan gorevi olan kuryeler.
    IReadOnlyList<KuryeGorevSatiri> Kuryeler,
    IReadOnlyList<AracGorevSatiri> Araclar,
    // Tenant gorev kaydinin son gecis zamani; tenant'ta hic gorev
    // yoksa null.
    DateTimeOffset? KaynakVersiyon);

public interface IDispatchGorevOzetSozlesmesi
{
    // [ilk, son) gorev kapanis araligidir.
    Task<DispatchGorevOzeti> OzetAsync(
        DbConnection baglanti,
        Guid isletmeId,
        DateTimeOffset ilk,
        DateTimeOffset son,
        CancellationToken iptal = default);

    // Verilen gorevlerin atanmis kuryeleri; atanmamis gorev sonuca girmez.
    Task<IReadOnlyDictionary<Guid, Guid>> GorevKuryeleriAsync(
        DbConnection baglanti,
        Guid isletmeId,
        IReadOnlyCollection<Guid> gorevIdler,
        CancellationToken iptal = default);
}
