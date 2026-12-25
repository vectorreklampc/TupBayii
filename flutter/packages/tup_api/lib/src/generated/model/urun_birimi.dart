//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:json_annotation/json_annotation.dart';

/// Urunun satis birimi (TBP-270).
enum UrunBirimi {
  /// Urunun satis birimi (TBP-270).
  @JsonValue(r'ADET')
  ADET(r'ADET'),

  /// Urunun satis birimi (TBP-270).
  @JsonValue(r'KILOGRAM')
  KILOGRAM(r'KILOGRAM'),

  /// Urunun satis birimi (TBP-270).
  @JsonValue(r'METRE')
  METRE(r'METRE'),

  /// Urunun satis birimi (TBP-270).
  @JsonValue(r'LITRE')
  LITRE(r'LITRE'),

  /// Urunun satis birimi (TBP-270).
  @JsonValue(r'PAKET')
  PAKET(r'PAKET'),

  /// Urunun satis birimi (TBP-270).
  @JsonValue(r'unknown_default_open_api')
  unknownDefaultOpenApi(r'unknown_default_open_api');

  const UrunBirimi(this.value);

  final String value;

  @override
  String toString() => value;
}
