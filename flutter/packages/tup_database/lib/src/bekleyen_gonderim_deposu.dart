import 'package:drift/drift.dart';

import 'tup_yerel_veritabani.dart';

/// Sonucu bilinmeyen cevrimici istegin kalici kaydi (TBP-162). Kullanici
/// basina en fazla bir acik kayit olur; kurali DB index'i zorlar.
class BekleyenGonderimDeposu {
  BekleyenGonderimDeposu(this._db);

  final TupYerelVeritabani _db;

  $BekleyenGonderimlerTable get _tablo => _db.bekleyenGonderimler;

  /// Istek gonderilmeden once yazilir; donmeden once diske islenmistir.
  /// Kullanicinin acik kaydi varken firlatir.
  Future<BekleyenGonderim> ac({
    required String kullaniciId,
    required String idempotencyKey,
    required String istekJson,
  }) => _db
      .into(_tablo)
      .insertReturning(
        BekleyenGonderimlerCompanion.insert(
          idempotencyKey: idempotencyKey,
          kullaniciId: kullaniciId,
          istekJson: istekJson,
          olusturmaZamani: DateTime.now(),
        ),
      );

  Future<BekleyenGonderim?> acikKayit(String kullaniciId) =>
      (_db.select(_tablo)..where(
            (t) => t.kullaniciId.equals(kullaniciId) & t.kapatmaZamani.isNull(),
          ))
          .getSingleOrNull();

  /// Bu cihazda baska kullanicinin sonuclanmamis istegi var mi.
  Future<bool> baskasininAcikKaydiVar(String kullaniciId) async {
    final satirlar =
        await (_db.select(_tablo)
              ..where(
                (t) =>
                    t.kullaniciId.equals(kullaniciId).not() &
                    t.kapatmaZamani.isNull(),
              )
              ..limit(1))
            .get();
    return satirlar.isNotEmpty;
  }

  /// Sunucu sonucu kesinlesti; kayda gerek kalmadi.
  Future<void> sil(String idempotencyKey) => (_db.delete(
    _tablo,
  )..where((t) => t.idempotencyKey.equals(idempotencyKey))).go();

  /// Kullanici sonucu bilinmeyen istegi birakti; satir iz olarak kalir.
  Future<void> kapat(String idempotencyKey) =>
      (_db.update(
        _tablo,
      )..where((t) => t.idempotencyKey.equals(idempotencyKey))).write(
        BekleyenGonderimlerCompanion(kapatmaZamani: Value(DateTime.now())),
      );
}
