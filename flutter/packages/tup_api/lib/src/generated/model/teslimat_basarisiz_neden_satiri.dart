//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:json_annotation/json_annotation.dart';

part 'teslimat_basarisiz_neden_satiri.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class TeslimatBasarisizNedenSatiri {
  /// Returns a new [TeslimatBasarisizNedenSatiri] instance.
  TeslimatBasarisizNedenSatiri({
    required this.isGunu,

    required this.nedenKodu,

    required this.adet,
  });

  @JsonKey(name: r'isGunu', required: true, includeIfNull: false)
  final DateTime isGunu;

  @JsonKey(
    name: r'nedenKodu',
    required: true,
    includeIfNull: false,
    unknownEnumValue:
        TeslimatBasarisizNedenSatiriNedenKoduEnum.unknownDefaultOpenApi,
  )
  final TeslimatBasarisizNedenSatiriNedenKoduEnum nedenKodu;

  /// Basarisiz kapanan deneme sayisi (teslimat Yolda'da kalip yeniden denenebilir).
  @JsonKey(name: r'adet', required: true, includeIfNull: false)
  final int adet;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is TeslimatBasarisizNedenSatiri &&
          other.isGunu == isGunu &&
          other.nedenKodu == nedenKodu &&
          other.adet == adet;

  @override
  int get hashCode => isGunu.hashCode + nedenKodu.hashCode + adet.hashCode;

  factory TeslimatBasarisizNedenSatiri.fromJson(Map<String, dynamic> json) =>
      _$TeslimatBasarisizNedenSatiriFromJson(json);

  Map<String, dynamic> toJson() => _$TeslimatBasarisizNedenSatiriToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}

enum TeslimatBasarisizNedenSatiriNedenKoduEnum {
  @JsonValue(r'MUSTERI_YOK')
  MUSTERI_YOK(r'MUSTERI_YOK'),
  @JsonValue(r'ADRES_HATALI')
  ADRES_HATALI(r'ADRES_HATALI'),
  @JsonValue(r'ODEME_REDDI')
  ODEME_REDDI(r'ODEME_REDDI'),
  @JsonValue(r'DIGER')
  DIGER(r'DIGER'),
  @JsonValue(r'unknown_default_open_api')
  unknownDefaultOpenApi(r'unknown_default_open_api');

  const TeslimatBasarisizNedenSatiriNedenKoduEnum(this.value);

  final String value;

  @override
  String toString() => value;
}
