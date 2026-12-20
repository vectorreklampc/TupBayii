import 'dart:convert';
import 'dart:math';

import 'komut_tipi_kumesi.dart';
import 'outbox_zarf.dart';
import 'zarf_durumu.dart';

/// Zarf dogrulama hatasi — kararli `kod` + `alan` tasir.
final class ZarfDogrulamaHatasi implements Exception {
  const ZarfDogrulamaHatasi(this.kod, this.alan, this.mesaj);

  /// Kapali hata kumesi: KOMUT_TIPI_BILINMIYOR, ZARF_REVIZYON, ZARF_ALAN.
  final String kod;
  final String alan;
  final String mesaj;

  @override
  String toString() => '$kod [$alan]: $mesaj';
}

/// Sozlesme §2 envelope modeli: kapali alan kumesi, revizyon ve komut tip
/// kumesi dogrulamasi + zarf uretimi. Kapali komut tipleri (§3 `Kapali`
/// satirlari) dogrulamayi gecmez — zarfa hic giremez.
abstract final class ZarfDogrulayici {
  /// Bilinen envelope sema revizyonlari; bilinmeyen revizyon `ZARF_REVIZYON`.
  static const Set<int> bilinenRevizyonlar = {1};

  static final _uuidV7 = RegExp(
    '^[0-9a-f]{8}-[0-9a-f]{4}-7[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}\$',
    caseSensitive: false,
  );
  static final _uuid = RegExp(
    '^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}\$',
    caseSensitive: false,
  );

  /// Zarf outbox'a alinmadan once cagrilir; kural disi ilk alanda
  /// [ZarfDogrulamaHatasi] firlatir.
  static void dogrula(OutboxZarf zarf) {
    if (!_uuidV7.hasMatch(zarf.komutId)) {
      throw _hata('komutId', 'uuidv7 bicimi bekleniyor');
    }
    _uuidAlan('tenantBeyani', zarf.tenantBeyani);
    _uuidAlan('actorKullaniciId', zarf.actorKullaniciId);
    _uuidAlan('cihazId', zarf.cihazId);
    if (zarf.oncekiKomutId != null) {
      if (!_uuidV7.hasMatch(zarf.oncekiKomutId!)) {
        throw _hata('oncekiKomutId', 'uuidv7 bicimi bekleniyor');
      }
      if (zarf.oncekiKomutId == zarf.komutId) {
        throw _hata('oncekiKomutId', 'zarf kendine baglanamaz');
      }
    }
    if (zarf.idempotencyKey.isEmpty) {
      throw _hata('idempotencyKey', 'bos olamaz');
    }
    if (zarf.cihazSirasi <= BigInt.zero) {
      throw _hata('cihazSirasi', 'pozitif olmali');
    }
    if (!KomutTipiKumesi.acikMi(zarf.komutTipi)) {
      throw const ZarfDogrulamaHatasi(
        'KOMUT_TIPI_BILINMIYOR',
        'komutTipi',
        'matris disi veya kapali komut tipi zarfa alinamaz',
      );
    }
    if (!bilinenRevizyonlar.contains(zarf.zarfRevizyonu)) {
      throw const ZarfDogrulamaHatasi(
        'ZARF_REVIZYON',
        'zarfRevizyonu',
        'bilinmeyen envelope revizyonu',
      );
    }
    if (zarf.tekrarDenenenKomutId != null) {
      if (!_uuidV7.hasMatch(zarf.tekrarDenenenKomutId!)) {
        throw _hata('tekrarDenenenKomutId', 'uuidv7 bicimi bekleniyor');
      }
      if (zarf.tekrarDenenenKomutId == zarf.komutId) {
        throw _hata('tekrarDenenenKomutId', 'zarf kendisinin tekrari olamaz');
      }
    }
    try {
      final govde = jsonDecode(zarf.payloadJson);
      if (govde is! Map<String, dynamic>) {
        throw _hata('payloadJson', 'JSON nesnesi bekleniyor');
      }
    } on ZarfDogrulamaHatasi {
      rethrow;
    } on FormatException {
      throw _hata('payloadJson', 'gecerli JSON degil');
    }
    if (zarf.durum != ZarfDurumu.pending) {
      throw _hata('durum', 'yeni zarf Pending olmali');
    }
  }

  static void _uuidAlan(String alan, String deger) {
    if (!_uuid.hasMatch(deger)) {
      throw _hata(alan, 'uuid bicimi bekleniyor');
    }
  }

  static ZarfDogrulamaHatasi _hata(String alan, String mesaj) =>
      ZarfDogrulamaHatasi('ZARF_ALAN', alan, mesaj);

  /// uuidv7 uretimi (RFC 9562): 48 bit ms epoch + 74 bit rastgele.
  static String yeniKomutId([Random? rastgele]) {
    final r = rastgele ?? Random.secure();
    final ms = DateTime.now().millisecondsSinceEpoch & ((1 << 48) - 1);
    final b = List<int>.generate(16, (i) {
      if (i < 6) return (ms >> (8 * (5 - i))) & 0xff;
      return r.nextInt(256);
    });
    b[6] = (b[6] & 0x0f) | 0x70; // version 7
    b[8] = (b[8] & 0x3f) | 0x80; // variant 10xx
    String h(int i) => b[i].toRadixString(16).padLeft(2, '0');
    return '${h(0)}${h(1)}${h(2)}${h(3)}-${h(4)}${h(5)}-${h(6)}${h(7)}'
        '-${h(8)}${h(9)}-${h(10)}${h(11)}${h(12)}${h(13)}${h(14)}${h(15)}';
  }

  /// Dogrulanmis `Pending` zarf uretir; `komutId` verilmezse uuidv7
  /// uretilir. `cihazSirasi` icin sonraki degeri `OutboxDeposu`'ndaki
  /// monoton sayactan alinir — bu fonksiyon sira uretmez.
  static OutboxZarf uret({
    required String idempotencyKey,
    required String tenantBeyani,
    required String actorKullaniciId,
    required String cihazId,
    required BigInt cihazSirasi,
    required String komutTipi,
    required String payloadJson,
    String? komutId,
    String? oncekiKomutId,
    String? tekrarDenenenKomutId,
    int zarfRevizyonu = 1,
    DateTime? olusturmaZamaniClient,
    Random? rastgele,
  }) {
    final zarf = OutboxZarf(
      komutId: komutId ?? yeniKomutId(rastgele),
      idempotencyKey: idempotencyKey,
      tenantBeyani: tenantBeyani,
      actorKullaniciId: actorKullaniciId,
      cihazId: cihazId,
      cihazSirasi: cihazSirasi,
      komutTipi: komutTipi,
      payloadJson: payloadJson,
      olusturmaZamaniClient: olusturmaZamaniClient ?? DateTime.now(),
      oncekiKomutId: oncekiKomutId,
      tekrarDenenenKomutId: tekrarDenenenKomutId,
      zarfRevizyonu: zarfRevizyonu,
      durum: ZarfDurumu.pending,
    );
    dogrula(zarf);
    return zarf;
  }
}
