//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:tup_api/src/generated/model/satis_gunluk_rapor_satiri.dart';
import 'package:json_annotation/json_annotation.dart';

part 'satis_gunluk_rapor.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class SatisGunlukRapor {
  /// Returns a new [SatisGunlukRapor] instance.
  SatisGunlukRapor({
    required this.uretilmeZamani,

    required this.kaynakVersiyon,

    required this.baslangic,

    required this.bitis,

    required this.satirlar,
  });

  @JsonKey(name: r'uretilmeZamani', required: true, includeIfNull: false)
  final DateTime uretilmeZamani;

  /// Projectionin en son kaynak gecis zamani (rapor_satis_gun.guncelleme_zamani max).
  @JsonKey(name: r'kaynakVersiyon', required: true, includeIfNull: false)
  final DateTime kaynakVersiyon;

  @JsonKey(name: r'baslangic', required: true, includeIfNull: false)
  final DateTime baslangic;

  @JsonKey(name: r'bitis', required: true, includeIfNull: false)
  final DateTime bitis;

  @JsonKey(name: r'satirlar', required: true, includeIfNull: false)
  final List<SatisGunlukRaporSatiri> satirlar;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is SatisGunlukRapor &&
          other.uretilmeZamani == uretilmeZamani &&
          other.kaynakVersiyon == kaynakVersiyon &&
          other.baslangic == baslangic &&
          other.bitis == bitis &&
          other.satirlar == satirlar;

  @override
  int get hashCode =>
      uretilmeZamani.hashCode +
      kaynakVersiyon.hashCode +
      baslangic.hashCode +
      bitis.hashCode +
      satirlar.hashCode;

  factory SatisGunlukRapor.fromJson(Map<String, dynamic> json) =>
      _$SatisGunlukRaporFromJson(json);

  Map<String, dynamic> toJson() => _$SatisGunlukRaporToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}
