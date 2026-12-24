using System.Data.Common;

namespace TupBayiProje.Moduller.Accounting.Sozlesmeler;

// TBP-183 / SOT-ACC-001/002 + SOT-REP-001: cari ve finans raporlarinin
// okuma contract'i — sahiplik Accounting'de kalir. Yalniz okur:
// cagiranin baglantisi uzerinde calisir, domain state'ini degistirmez.
// Gun sonu alanlari sayim yapilmadikca null kalir. KartNet/BankaNet
// yone gore nettir; duzeltmenin dustugu gunde negatif olabilir.
public sealed record KasaGunlukRaporSatiri(
    Guid KasaId,
    string KasaAdi,
    DateOnly IsGunu,
    decimal NakitGiris,
    decimal NakitCikis,
    decimal KartNet,
    decimal BankaNet,
    decimal SayimFarki,
    int HareketSayisi,
    string? GunSonuDurumu,
    decimal? SayilanTutar,
    decimal? BeklenenTutar,
    decimal? Fark);

public sealed record KasaGunlukRaporSonucu(
    IReadOnlyList<KasaGunlukRaporSatiri> Satirlar,
    // Projection'in son beslendigi kaynak satir zamani; tenant'ta hic
    // kova yoksa null (isteyen taraf RAPOR_KAYNAK_YOK'a cevirir).
    DateTimeOffset? KaynakVersiyon);

// Acik borcun vade kirilimi; alti alanin toplami max(0, net bakiye).
// Vadesiz: vade tarihi tasimayan (pesin) borcun acik kalan kismi.
public sealed record CariAcikBorcKirilimi(
    decimal Vadesiz,
    decimal VadesiGelmemis,
    decimal Gecikme1Ve30,
    decimal Gecikme31Ve60,
    decimal Gecikme61Ve90,
    decimal Gecikme90Uzeri);

public sealed record CariBakiyeRaporSatiri(
    Guid MusteriId,
    decimal BorcToplam,
    decimal AlacakToplam,
    decimal NetBakiye,
    CariAcikBorcKirilimi AcikBorc);

public sealed record CariBakiyeRaporSonucu(
    IReadOnlyList<CariBakiyeRaporSatiri> Satirlar,
    int ToplamSatir,
    // Son cari kaydin zamani; tenant'ta hic cari kayit yoksa null.
    DateTimeOffset? KaynakVersiyon);

// Okumalar kendi snapshot transaction'inda yapilir; verilen baglantida
// acik transaction olmamalidir.
public interface IFinansRaporSozlesmesi
{
    // [baslangic, bitis] kapali gun araligi; cagiran aralik sinirini
    // zorlar. Siralama: gun, kasa adi, kasa kimligi.
    Task<KasaGunlukRaporSonucu> KasaGunlukListeAsync(
        DbConnection baglanti,
        Guid isletmeId,
        DateOnly baslangic,
        DateOnly bitis,
        CancellationToken iptal = default);

    // Musteri bazinda bakiye ve acik borcun vade dilimleri. Siralama:
    // net bakiye azalan, musteri kimligi. Mahsup yalniz rapor hesabidir
    // (ledger'a yazilmaz): satis/teslimat aninda alinan odeme once kendi
    // borcunu, kalan alacak en eski vadeli borcu kapatir; vadesiz borc
    // siraya kayit gunuyle girer.
    Task<CariBakiyeRaporSonucu> CariBakiyeListeAsync(
        DbConnection baglanti,
        Guid isletmeId,
        DateOnly hesapGunu,
        int sayfa,
        int sayfaBoyutu,
        CancellationToken iptal = default);
}
