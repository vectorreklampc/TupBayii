using System.Data.Common;

namespace TupBayiProje.Moduller.Delivery.Sozlesmeler;

// TBP-184 / SOT-DEL-001 + SOT-DEL-002 + SOT-REP-001: teslimat
// performans ve kanit raporunun okuma contract'i — sahiplik Delivery'de
// kalir (sozlesme 3.1 domain-ici rapor). Yalniz okur: cagiranin
// baglantisi uzerinde calisir, transaction istemez, teslimat state'ini
// degistirmez. Gun kovasi KapanisZamani'nin UTC gunudur. Kanit satiri
// TeslimEdildi denemesinin kaydettigi alinan bos adettir
// (SOT-DEL-001); neden kirilimi Basarisiz denemelerin kapali-kume
// neden kodundan gelir. Donen satirlar projection'dir; authoritative
// kayit teslimat ve deneme tablolarinda kalir.
public sealed record TeslimatPerformansSatiri(
    DateOnly IsGunu,
    int TeslimEdilenAdet,
    int BasarisizAdet,
    int KanitliTeslimatAdet,
    int AlinanBosToplam);

public sealed record TeslimatBasarisizNedenSatiri(
    DateOnly IsGunu,
    string NedenKodu,
    int Adet);

public sealed record TeslimatPerformansSonucu(
    IReadOnlyList<TeslimatPerformansSatiri> Satirlar,
    IReadOnlyList<TeslimatBasarisizNedenSatiri> Nedenler,
    // Tenant teslimat kaydinin son gecis zamani; tenant'ta hic
    // teslimat yoksa null (isteyen taraf RAPOR_KAYNAK_YOK'a cevirir).
    DateTimeOffset? KaynakVersiyon);

public interface ITeslimatPerformansRaporSozlesmesi
{
    // [baslangic, bitis] kapanisli gun araligi; cagiran aralik
    // sinirini zorlar.
    Task<TeslimatPerformansSonucu> GunlukListeAsync(
        DbConnection baglanti,
        Guid isletmeId,
        DateOnly baslangic,
        DateOnly bitis,
        CancellationToken iptal = default);
}
