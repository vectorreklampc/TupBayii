//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:json_annotation/json_annotation.dart';

/// Kapali musteri turu kumesi (SOT-CUS-001).
enum MusteriTuru {
  /// Kapali musteri turu kumesi (SOT-CUS-001).
  @JsonValue(r'BIREYSEL')
  BIREYSEL(r'BIREYSEL'),

  /// Kapali musteri turu kumesi (SOT-CUS-001).
  @JsonValue(r'TICARI')
  TICARI(r'TICARI'),

  /// Kapali musteri turu kumesi (SOT-CUS-001).
  @JsonValue(r'unknown_default_open_api')
  unknownDefaultOpenApi(r'unknown_default_open_api');

  const MusteriTuru(this.value);

  final String value;

  @override
  String toString() => value;
}
