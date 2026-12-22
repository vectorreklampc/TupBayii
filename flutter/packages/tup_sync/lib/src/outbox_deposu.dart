import 'outbox_zarf.dart';
import 'zarf_durumu.dart';

/// Outbox hata tabani — siniflar kararli `kod` tasir.
sealed class OutboxHatasi implements Exception {
  const OutboxHatasi(this.kod, this.mesaj);
  final String kod;
  final String mesaj;

  @override
  String toString() => '$kod: $mesaj';
}

final class ZarfBulunamadiHatasi extends OutboxHatasi {
  const ZarfBulunamadiHatasi(String komutId)
    : super('ZARF_BULUNAMADI', 'outbox zarfi yok: $komutId');
}

final class OutboxZarfCakismasi extends OutboxHatasi {
  const OutboxZarfCakismasi(String komutId)
    : super('ZARF_DEDUPE', 'komutId zaten outbox\'ta: $komutId');
}

final class GecersizZarfGecisiHatasi extends OutboxHatasi {
  const GecersizZarfGecisiHatasi(String onceki, String sonraki)
    : super('ZARF_GECIS', 'gecersiz durum gecisi: $onceki -> $sonraki');
}

final class OutboxSiraCakismasi extends OutboxHatasi {
  const OutboxSiraCakismasi(String cihazId, BigInt sira)
    : super('SIRA_DEDUPE', 'cihaz sira cakismasi: $cihazId / $sira');
}

/// §6 tek-retry tekilligi: ayni terminal zarf icin ikinci yerine-gecen
/// denemesi — dedupe'siz cift etkiyi engelleyen son bariyer.
final class OutboxTekrarCakismasi extends OutboxHatasi {
  const OutboxTekrarCakismasi(String komutId)
    : super('TEKRAR_DEDUPE', 'zarf icin tekrar denemesi zaten var: $komutId');
}

final class DiscardGecersizHatasi extends OutboxHatasi {
  const DiscardGecersizHatasi(String durum)
    : super('ZARF_DISCARD', 'discard yalniz Rejected/Conflicted icin: $durum');
}

/// Sozlesme §2 kapali durum kumesi icin gecis kurallari. Terminal zarf
/// immutable'dir (§6): terminalden hicbir gecis yok.
abstract final class ZarfDurumGecisi {
  static bool gecerliMi(ZarfDurumu onceki, ZarfDurumu sonraki) =>
      switch ((onceki, sonraki)) {
        (ZarfDurumu.pending, ZarfDurumu.gonderiliyor) => true,
        // Gonderim basarisiz -> retry icin kuyruga doner.
        (ZarfDurumu.gonderiliyor, ZarfDurumu.pending) => true,
        (ZarfDurumu.gonderiliyor, ZarfDurumu.kabulEdildi) => true,
        (ZarfDurumu.gonderiliyor, ZarfDurumu.rejected) => true,
        (ZarfDurumu.gonderiliyor, ZarfDurumu.conflicted) => true,
        // §4 BAGIMLI_REDDEDILDI cascade: gonderilmeden reddedilir.
        (ZarfDurumu.pending, ZarfDurumu.rejected) => true,
        _ => false,
      };

  static void dogrula(ZarfDurumu onceki, ZarfDurumu sonraki) {
    if (!gecerliMi(onceki, sonraki)) {
      throw GecersizZarfGecisiHatasi(onceki.dbDegeri, sonraki.dbDegeri);
    }
  }
}

/// Durable offline outbox portu (ADR-008 + sozlesme §2). Kalicilik
/// implementasyonu `tup_database`'dedir; bu sinir state machine ve
/// orkestrasyon sozlesmesini tasir.
abstract interface class OutboxDeposu {
  /// Zarfi `Pending` olarak kuyruga yazar. `komutId` unique claim'dir;
  /// ayni kimlikle ikinci yazim [OutboxZarfCakismasi] uretir.
  Future<void> ekle(OutboxZarf zarf);

  Future<OutboxZarf?> zarfBul(String komutId);

  /// §6 retry zinciri: `komutId`'li zarfin yerine uretilen tekrar
  /// denemesi (`tekrarDenenenKomutId == komutId`). Birden fazlaysa en
  /// buyuk `cihazSirasi`'li (en son) zarf doner.
  Future<OutboxZarf?> tekrarBul(String komutId);

  /// §5 bosluk-recovery: `(tenant, cihaz, cihazSirasi)` tekil
  /// kombinasyonundaki zarf — server'in `eksikSiralar` bildirdigi
  /// siranin yerel karsiligini cozumler. `(tenant,cihaz,sira)`
  /// unique oldugundan en fazla tek satir doner.
  Future<OutboxZarf?> siraIleZarfBul({
    required String tenantId,
    required String cihazId,
    required BigInt cihazSirasi,
  });

  /// `(tenant, cihaz)` kapsaminda sonraki cihaz sirasi (max + 1; yoksa 1).
  /// Danisma degeridir — teknik tekillik `(tenantBeyani, cihazId,
  /// cihazSirasi)` unique kisitiyla garanti edilir.
  Future<BigInt> sonrakiCihazSirasi({
    required String tenantId,
    required String cihazId,
  });

  /// Gonderime hazir zarf listesi: `Pending` ve discard edilmemis,
  /// `cihazSirasi` sirali.
  Future<List<OutboxZarf>> gonderimKuyrugu({
    required String tenantId,
    required String cihazId,
  });

  /// Pending rozeti icin sayac — bekleyen + gonderimde olan aktif zarf.
  Future<int> bekleyenSayisi({
    required String tenantId,
    required String cihazId,
  });

  /// Conflict Review rozet akisi: `Rejected`/`Conflicted` ve discard
  /// edilmemis terminal zarf listesi (sozlesme §2 gorunurluk).
  Future<List<OutboxZarf>> aksiyonBekleyenler({
    required String tenantId,
    required String cihazId,
  });

  Future<void> gonderiliyorIsaretle(String komutId);

  /// Server kabulu/replay'i — terminal.
  Future<void> kabulEdildiIsaretle(String komutId);

  /// Terminal ret. Bagli (`oncekiKomutId`) bekleyen zarflar da
  /// `Rejected`/`BAGIMLI_REDDEDILDI` ile cascad'lenir (§4).
  Future<void> reddet(String komutId, {required String kod, String? mesaj});

  /// Terminal conflict — cascade [reddet] ile ayni.
  Future<void> conflictIsaretle(
    String komutId, {
    required String kod,
    String? mesaj,
  });

  /// Basarisiz gonderim denemesi: `Gonderiliyor` -> `Pending`,
  /// `denemeSayisi` artar.
  Future<void> denemeBasarisiz(String komutId);

  /// TBP-174 gecici lisans beklemesi: `Gonderiliyor` -> `Pending`,
  /// `denemeSayisi` DEGISMEZ (askida gecirilen sure retry butcesini
  /// harcamaz); `sonDenemeZamani` guncellenir.
  Future<void> lisansBeklet(String komutId);

  /// §6 discard: yalniz `Rejected`/`Conflicted` icinde; kayit korunur,
  /// `discardZamani` yazilir, zarf aksiyon listesinden cikar.
  Future<void> discard(String komutId);

  /// Kayipsizlik recovery'si: `Gonderiliyor`'da kalan ve son denemesi
  /// `esik`'ten eski olan zarf `Pending`'e sifirlanir. Ucusta olan
  /// gonderim geri alinamaz; uygulama acilisinda koordinator baslamadan
  /// `esik: Duration.zero` ile, calisma aninda pozitif esik ile cagrilir.
  /// Etkilenen satir sayisini doner.
  Future<int> staleGonderimleriSifirla({
    required String tenantId,
    required String cihazId,
    required Duration esik,
  });
}
