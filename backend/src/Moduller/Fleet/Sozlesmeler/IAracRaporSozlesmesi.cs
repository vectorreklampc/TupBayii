using System.Data.Common;

namespace TupBayiProje.Moduller.Fleet.Sozlesmeler;

// TBP-184 / SOT-FLT-001 + SOT-FLT-002 + SOT-REP-001: arac kimligi,
// kapasite ve aktiflik bilgisinin salt-okunur rapor contract'i — arac
// kaydinin sahibi Fleet'tir. Gorevde olma durumu Fleet'te tutulmaz
// (SOT-ORD-002); Reporting bunu Orders contract'indan birlestirir.
// Yalniz okur: cagiranin baglantisi uzerinde calisir, transaction
// istemez, arac state'ini degistirmez.
public sealed record AracRaporSatiri(
    Guid AracId,
    string Plaka,
    decimal KapasiteKg,
    bool AktifMi);

public sealed record AracRaporSonucu(
    IReadOnlyList<AracRaporSatiri> Araclar,
    // Tenant arac kaydinin son guncelleme zamani; arac yoksa null.
    DateTimeOffset? KaynakVersiyon);

public interface IAracRaporSozlesmesi
{
    Task<AracRaporSonucu> ListeAsync(
        DbConnection baglanti,
        Guid isletmeId,
        CancellationToken iptal = default);
}
