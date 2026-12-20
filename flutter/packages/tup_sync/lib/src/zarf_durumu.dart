/// Sozlesme §2 envelope durum kumesi — kapali. Yeni durum ancak sozlesme
/// degisikligiyle eklenir; bilinmeyen durum degeri sessizce kabul edilmez.
enum ZarfDurumu {
  /// Local outbox'ta, henuz gonderime alinmamis.
  pending('Pending'),

  /// Gonderim denemesi suruyor; kapanista bu durumda kalan zarf
  /// `Pending`'e sifirlanir (ADR-008 kayipsizlik).
  gonderiliyor('Gonderiliyor'),

  /// Server komutu isledi (replay dahil) — terminal.
  kabulEdildi('KabulEdildi'),

  /// Server reddetti veya bagimli cascade — terminal, kullaniciya gorunur.
  rejected('Rejected'),

  /// Cozulemeyen cakisma — terminal, Conflict Review'a gider.
  conflicted('Conflicted');

  const ZarfDurumu(this.dbDegeri);

  /// Local store'da tutulan sozlesme degeri.
  final String dbDegeri;

  static ZarfDurumu dbDegerinden(String deger) => ZarfDurumu.values.firstWhere(
    (d) => d.dbDegeri == deger,
    orElse: () =>
        throw ArgumentError.value(deger, 'deger', 'bilinmeyen zarf durumu'),
  );

  /// Terminal durumlar degistirilemez (sozlesme §6: terminal zarf immutable).
  bool get terminal => switch (this) {
    kabulEdildi || rejected || conflicted => true,
    _ => false,
  };
}
