//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:json_annotation/json_annotation.dart';

enum SatisDurumu {
  @JsonValue(r'TASLAK')
  TASLAK(r'TASLAK'),
  @JsonValue(r'TAMAMLANDI')
  TAMAMLANDI(r'TAMAMLANDI'),
  @JsonValue(r'IPTAL')
  IPTAL(r'IPTAL'),
  @JsonValue(r'TERS')
  TERS(r'TERS'),
  @JsonValue(r'unknown_default_open_api')
  unknownDefaultOpenApi(r'unknown_default_open_api');

  const SatisDurumu(this.value);

  final String value;

  @override
  String toString() => value;
}
