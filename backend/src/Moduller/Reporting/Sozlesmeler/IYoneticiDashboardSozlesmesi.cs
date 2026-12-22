using System.Data.Common;

namespace TupBayiProje.Moduller.Reporting.Sozlesmeler;

// TBP-180 / SOT-REP-001 + Rapor-ve-Bildirim sozlesmesi 2-3-4:
// yonetici dashboard'u Reporting'in cross-domain anlik query response
// kompozisyonudur (sozlesme 3.2-b) — saklanmaz, projection sayilmaz,
// rebuild/uyum sarti uygulanmaz. Her kart uretilmeZamani tasir;
// projection-backed bilesen (finans) ayrica kaynakVersiyon tasir.
// Reporting kaynak domain state'ini degistiremez; kart verisi
// sahip domain query contract'indan gelir.
public sealed record SatisKarti(
    int TamamlananAdet,
    decimal TamamlananTutar,
    int IptalAdet,
    DateTimeOffset UretilmeZamani);

public sealed record StokKarti(
    int DoluAdet,
    int BosAdet,
    DateTimeOffset UretilmeZamani);

public sealed record FinansKarti(
    DateOnly? SonIsGunu,
    decimal NakitGiris,
    decimal NakitCikis,
    decimal KartToplam,
    decimal BankaToplam,
    int KasaGunSatirSayisi,
    decimal CariNetBakiye,
    int CariMusteriSayisi,
    DateTimeOffset UretilmeZamani,
    DateTimeOffset? KaynakVersiyon);

public sealed record TeslimatKarti(
    int BekleyenAdet,
    int YuklenenAdet,
    int YoldaAdet,
    int TeslimEdilenAdet,
    int BasarisizAdet,
    DateTimeOffset UretilmeZamani);

public sealed record YoneticiDashboard(
    DateTimeOffset UretilmeZamani,
    DateOnly Gun,
    SatisKarti Satis,
    StokKarti Stok,
    FinansKarti Finans,
    TeslimatKarti Teslimat);

public interface IYoneticiDashboardSozlesmesi
{
    // gun: dashboard'un raporladigi is gunu; cagiran belirler
    // (uc katmani TimeProvider'dan UTC gunu uretir). Bilesenler
    // tek baglantida ardisik okunur — nokta-anlik snapshot degildir;
    // eventual-tutarlilik damgalari bu sinir icinde raporlanir.
    Task<YoneticiDashboard> DashboardUretAsync(
        DbConnection baglanti,
        Guid isletmeId,
        DateOnly gun,
        CancellationToken iptal = default);
}
