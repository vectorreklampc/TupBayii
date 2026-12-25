import 'package:drift/drift.dart';

/// Sunucuya gonderilmeden once yazilan cevrimici istek kaydi (TBP-162).
/// Offline zarf degildir: cihaz sirasi tuketmez ve kendiliginden
/// gonderilmez. Sonucu bilinmeyen istek, uygulama kapansa da ayni anahtar
/// ve govdeyle yeniden gonderilebilsin diye durur (§9).
@DataClassName('BekleyenGonderim')
@TableIndex.sql(
  'CREATE UNIQUE INDEX IF NOT EXISTS uq_bekleyen_acik ON bekleyen_gonderimler '
  '(kullanici_id) WHERE kapatma_zamani IS NULL',
)
class BekleyenGonderimler extends Table {
  /// Istegin intent anahtari; yeniden gonderim yeni anahtar uretmez.
  TextColumn get idempotencyKey => text()();

  /// Istegi gonderen kullanici; kaydi yalniz o gorur ve sonuclandirir.
  TextColumn get kullaniciId => text()();

  /// Gonderilen istek govdesi (JSON), aynen.
  TextColumn get istekJson => text()();

  DateTimeColumn get olusturmaZamani => dateTime()();

  /// Kullanicinin sonucu beklemeden kapattigi an; satir silinmez.
  DateTimeColumn get kapatmaZamani => dateTime().nullable()();

  @override
  Set<Column> get primaryKey => {idempotencyKey};
}
