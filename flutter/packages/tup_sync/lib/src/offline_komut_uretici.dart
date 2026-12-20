import 'komut_tipi_kumesi.dart';
import 'outbox_deposu.dart';
import 'outbox_zarf.dart';
import 'sync_koordinator.dart';
import 'zarf_dogrulayici.dart';

/// Offline komut uretiminin sonucu (kapali hiyerarsi).
sealed class KomutUretimSonuc {
  const KomutUretimSonuc();
}

/// Komut §3 `Acik` kumesinde; dogrulanmis zarf outbox'a yazildi.
final class KomutKuyrugaAlindi extends KomutUretimSonuc {
  const KomutKuyrugaAlindi(this.zarf, {required this.pendingEtkili});

  final OutboxZarf zarf;

  /// §3 `Pending` etkili alt kume: finansal/stok etkisi server'da
  /// uretilir; istemci pending rozeti gosterir (INV-OFF-004).
  final bool pendingEtkili;
}

/// Komut §3 disi (kapali veya bilinmeyen tip): zarf uretilmez — istemci
/// islemi uretemez, kullaniciya `cevrimdisi` gosterilir; islem ancak
/// online tekrar denenir. Kontrollu offline kapisi (or. tahsilat/kasa
/// komutlari hep bu dali alir).
final class KomutKapali extends KomutUretimSonuc {
  const KomutKapali(this.komutTipi);

  final String komutTipi;
}

/// §3 yetenek matrisinin istemci tarafi uretim kapisindan sorumlu saf
/// servis: acik tip icin dogrulanmis `Pending` zarf uretip outbox'a
/// yazar; kapali tip icin zarf uretmez.
///
/// `idempotencyKey` cagirandan gelir — domain intent'inin anahtaridir;
/// bu sinif yeni anahtar uretmez (§2, §9).
class OfflineKomutUretici {
  const OfflineKomutUretici({
    required this.depo,
    required this.tenantBeyani,
    required this.cihazId,
  });

  final OutboxDeposu depo;

  /// Client tenant beyani — routing authority degildir; server yeniden
  /// dogrular (§2, INV-TEN).
  final String tenantBeyani;

  /// Kayitli cihaz beyani.
  final String cihazId;

  /// `komutTipi` §3 `Acik` kumesindeyse yeni zarf uretip kuyruga yazar.
  ///
  /// `siraCakismasiTekrar`: `(tenant, cihaz, sira)` UNIQUE ihlalinde tek
  /// seferlik sayaci yeniden okuyup tekrar dener; ikinci ihlalde
  /// [OutboxSiraCakismasi] cagirana yayilir.
  Future<KomutUretimSonuc> urete({
    required String komutTipi,
    required String actorKullaniciId,
    required String idempotencyKey,
    required String payloadJson,
    String? oncekiKomutId,
    bool siraCakismasiTekrar = true,
  }) async {
    if (!KomutTipiKumesi.acikMi(komutTipi)) {
      return KomutKapali(komutTipi);
    }
    Future<OutboxZarf> uret() async => ZarfDogrulayici.uret(
      idempotencyKey: idempotencyKey,
      tenantBeyani: tenantBeyani,
      actorKullaniciId: actorKullaniciId,
      cihazId: cihazId,
      cihazSirasi: await depo.sonrakiCihazSirasi(
        tenantId: tenantBeyani,
        cihazId: cihazId,
      ),
      komutTipi: komutTipi,
      payloadJson: payloadJson,
      oncekiKomutId: oncekiKomutId,
    );
    try {
      final zarf = await uret();
      await depo.ekle(zarf);
      return KomutKuyrugaAlindi(
        zarf,
        pendingEtkili: KomutTipiKumesi.pendingEtkiliMi(komutTipi),
      );
    } on OutboxSiraCakismasi {
      if (!siraCakismasiTekrar) rethrow;
      // Danisma sayaci yarisi: iki uretici ayni sirayi okumus — sayaci
      // yeniden okuyup bir kez tekrarla; ihlal tekrarlarsa yayilir.
      final zarf = await uret();
      await depo.ekle(zarf);
      return KomutKuyrugaAlindi(
        zarf,
        pendingEtkili: KomutTipiKumesi.pendingEtkiliMi(komutTipi),
      );
    }
  }
}

/// Senkron baglami: ekranlarin ihtiyac duydugu sinirli yuzey. `uretici`
/// komut uretimini, `depo` rozet/Conflict Review sorgularini tasir.
typedef SenkronBaglami = ({
  OutboxDeposu depo,
  OfflineKomutUretici uretici,
  SyncKoordinator? koordinator,
  String tenantId,
  String cihazId,
});
