using System.Data.Common;

namespace TupBayiProje.Moduller.Delivery.Sozlesmeler;

// TBP-184 / SOT-DEL-001 + SOT-DEL-002 + SOT-REP-001: teslimat performans
// raporunun okuma contract'i — sahiplik Delivery'de kalir (sozlesme 3.1
// domain-ici rapor). Gunluk satirlar rapor_teslimat_gun projection'indan
// gelir; is gunu kapanis zamaninin Europe/Istanbul gunudur. Yalniz okur,
// teslimat state'ini degistirmez.
public sealed record TeslimatPerformansSatiri(
    DateOnly IsGunu,
    int TeslimEdilenAdet,
    int BasarisizAdet,
    int AlinanBosToplam);

public sealed record TeslimatBasarisizNedenSatiri(
    DateOnly IsGunu,
    string NedenKodu,
    int Adet);

public sealed record TeslimatPerformansSonucu(
    IReadOnlyList<TeslimatPerformansSatiri> Satirlar,
    IReadOnlyList<TeslimatBasarisizNedenSatiri> Nedenler,
    // Tenant'in son teslimat veya deneme kapanisi; hic kapanis yoksa
    // null (isteyen taraf RAPOR_KAYNAK_YOK'a cevirir).
    DateTimeOffset? KaynakVersiyon);

public sealed record GorevDenemeSatiri(Guid GorevId, int BasarisizDenemeAdet);

public sealed record GorevDenemeSonucu(
    IReadOnlyList<GorevDenemeSatiri> Gorevler,
    DateTimeOffset? KaynakVersiyon);

public interface ITeslimatPerformansRaporSozlesmesi
{
    // [baslangic, bitis] kapanisli gun araligi; cagiran aralik
    // sinirini zorlar. Satirlar ve damga tek snapshot'tan okunur;
    // baglantida acik transaction olmamalidir.
    Task<TeslimatPerformansSonucu> GunlukListeAsync(
        DbConnection baglanti,
        Guid isletmeId,
        DateOnly baslangic,
        DateOnly bitis,
        CancellationToken iptal = default);

    // [ilk, son) araliginda basarisiz kapanan denemelerin gorev bazinda
    // sayisi. Basarisiz denemeden sonra teslimat Yolda kalir ve gorevi
    // artik degisemez; teslimatin gorevi denemeyi yapan gorevdir.
    Task<GorevDenemeSonucu> GorevBasarisizDenemeleriAsync(
        DbConnection baglanti,
        Guid isletmeId,
        DateTimeOffset ilk,
        DateTimeOffset son,
        CancellationToken iptal = default);
}
