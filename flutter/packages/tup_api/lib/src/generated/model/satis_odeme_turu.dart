//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:json_annotation/json_annotation.dart';

/// CARI satiri tahsilat degil borclandirma etkisidir; musteriId zorunlu kilar ve kredi sartini tuketir.
enum SatisOdemeTuru {
  /// CARI satiri tahsilat degil borclandirma etkisidir; musteriId zorunlu kilar ve kredi sartini tuketir.
  @JsonValue(r'NAKIT')
  NAKIT(r'NAKIT'),

  /// CARI satiri tahsilat degil borclandirma etkisidir; musteriId zorunlu kilar ve kredi sartini tuketir.
  @JsonValue(r'KART')
  KART(r'KART'),

  /// CARI satiri tahsilat degil borclandirma etkisidir; musteriId zorunlu kilar ve kredi sartini tuketir.
  @JsonValue(r'BANKA')
  BANKA(r'BANKA'),

  /// CARI satiri tahsilat degil borclandirma etkisidir; musteriId zorunlu kilar ve kredi sartini tuketir.
  @JsonValue(r'CARI')
  CARI(r'CARI'),

  /// CARI satiri tahsilat degil borclandirma etkisidir; musteriId zorunlu kilar ve kredi sartini tuketir.
  @JsonValue(r'unknown_default_open_api')
  unknownDefaultOpenApi(r'unknown_default_open_api');

  const SatisOdemeTuru(this.value);

  final String value;

  @override
  String toString() => value;
}
