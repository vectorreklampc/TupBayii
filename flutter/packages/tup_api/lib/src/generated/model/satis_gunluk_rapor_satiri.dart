//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:tup_api/src/generated/model/para_tutari.dart';
import 'package:json_annotation/json_annotation.dart';

part 'satis_gunluk_rapor_satiri.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class SatisGunlukRaporSatiri {
  /// Returns a new [SatisGunlukRaporSatiri] instance.
  SatisGunlukRaporSatiri({
    required this.isGunu,

    required this.tamamlananAdet,

    required this.tamamlananTutar,

    required this.nakitTutar,

    required this.kartTutar,

    required this.bankaTutar,

    required this.cariTutar,

    required this.iptalAdet,

    required this.iptalTutar,

    required this.tersAdet,

    required this.tersTutar,
  });

  @JsonKey(name: r'isGunu', required: true, includeIfNull: false)
  final DateTime isGunu;

  @JsonKey(name: r'tamamlananAdet', required: true, includeIfNull: false)
  final int tamamlananAdet;

  @JsonKey(name: r'tamamlananTutar', required: true, includeIfNull: false)
  final ParaTutari tamamlananTutar;

  @JsonKey(name: r'nakitTutar', required: true, includeIfNull: false)
  final ParaTutari nakitTutar;

  @JsonKey(name: r'kartTutar', required: true, includeIfNull: false)
  final ParaTutari kartTutar;

  @JsonKey(name: r'bankaTutar', required: true, includeIfNull: false)
  final ParaTutari bankaTutar;

  @JsonKey(name: r'cariTutar', required: true, includeIfNull: false)
  final ParaTutari cariTutar;

  @JsonKey(name: r'iptalAdet', required: true, includeIfNull: false)
  final int iptalAdet;

  @JsonKey(name: r'iptalTutar', required: true, includeIfNull: false)
  final ParaTutari iptalTutar;

  @JsonKey(name: r'tersAdet', required: true, includeIfNull: false)
  final int tersAdet;

  @JsonKey(name: r'tersTutar', required: true, includeIfNull: false)
  final ParaTutari tersTutar;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is SatisGunlukRaporSatiri &&
          other.isGunu == isGunu &&
          other.tamamlananAdet == tamamlananAdet &&
          other.tamamlananTutar == tamamlananTutar &&
          other.nakitTutar == nakitTutar &&
          other.kartTutar == kartTutar &&
          other.bankaTutar == bankaTutar &&
          other.cariTutar == cariTutar &&
          other.iptalAdet == iptalAdet &&
          other.iptalTutar == iptalTutar &&
          other.tersAdet == tersAdet &&
          other.tersTutar == tersTutar;

  @override
  int get hashCode =>
      isGunu.hashCode +
      tamamlananAdet.hashCode +
      tamamlananTutar.hashCode +
      nakitTutar.hashCode +
      kartTutar.hashCode +
      bankaTutar.hashCode +
      cariTutar.hashCode +
      iptalAdet.hashCode +
      iptalTutar.hashCode +
      tersAdet.hashCode +
      tersTutar.hashCode;

  factory SatisGunlukRaporSatiri.fromJson(Map<String, dynamic> json) =>
      _$SatisGunlukRaporSatiriFromJson(json);

  Map<String, dynamic> toJson() => _$SatisGunlukRaporSatiriToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}
