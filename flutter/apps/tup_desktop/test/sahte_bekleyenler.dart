import 'dart:async';

import 'package:tup_database/tup_database.dart';

/// Bellek ici gonderim kaydi deposu; ornegi yeni bir ekrana vermek
/// uygulamanin yeniden acilmasini temsil eder. Gercek SQLite davranisi
/// `tup_database` testlerindedir: `flutter test` native kutuphaneyi yuklemez.
class SahteBekleyenler implements BekleyenGonderimDeposu {
  final satirlar = <String, BekleyenGonderim>{};

  /// Yerel depo hatasi verecek islemler.
  var okunamaz = false;
  var yazilamaz = false;
  var silinemez = false;

  /// Kayit acma ve kapatma yazimlari bunlar tamamlanana kadar surer.
  var acBekletme = Completer<void>()..complete();
  var kapatBekletme = Completer<void>()..complete();

  Iterable<BekleyenGonderim> get _acik =>
      satirlar.values.where((k) => k.kapatmaZamani == null);

  @override
  Future<BekleyenGonderim> ac({
    required String kullaniciId,
    required String idempotencyKey,
    required String istekJson,
  }) async {
    await acBekletme.future;
    if (yazilamaz) throw StateError('yerel depo yazilamadi');
    // Tablodaki iki tekillik: anahtar ve kullanici basina tek acik kayit.
    if (satirlar.containsKey(idempotencyKey) ||
        _acik.any((k) => k.kullaniciId == kullaniciId)) {
      throw StateError('UNIQUE constraint failed');
    }
    return satirlar[idempotencyKey] = BekleyenGonderim(
      idempotencyKey: idempotencyKey,
      kullaniciId: kullaniciId,
      istekJson: istekJson,
      olusturmaZamani: DateTime(2026, 12, 25, 14, 32),
    );
  }

  @override
  Future<BekleyenGonderim?> acikKayit(String kullaniciId) async {
    if (okunamaz) throw StateError('yerel depo okunamadi');
    return _acik.where((k) => k.kullaniciId == kullaniciId).firstOrNull;
  }

  @override
  Future<bool> baskasininAcikKaydiVar(String kullaniciId) async =>
      _acik.any((k) => k.kullaniciId != kullaniciId);

  @override
  Future<void> sil(String idempotencyKey) async {
    if (silinemez) throw StateError('yerel depo yazilamadi');
    satirlar.remove(idempotencyKey);
  }

  @override
  Future<void> kapat(String idempotencyKey) async {
    await kapatBekletme.future;
    if (yazilamaz) throw StateError('yerel depo yazilamadi');
    final kayit = satirlar[idempotencyKey]!;
    satirlar[idempotencyKey] = BekleyenGonderim(
      idempotencyKey: idempotencyKey,
      kullaniciId: kayit.kullaniciId,
      istekJson: kayit.istekJson,
      olusturmaZamani: kayit.olusturmaZamani,
      kapatmaZamani: DateTime(2026, 12, 25, 15),
    );
  }

  @override
  dynamic noSuchMethod(Invocation invocation) =>
      throw UnimplementedError('${invocation.memberName}');
}
