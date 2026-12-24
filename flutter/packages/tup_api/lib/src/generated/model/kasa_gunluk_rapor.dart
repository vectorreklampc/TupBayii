//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:tup_api/src/generated/model/kasa_gunluk_rapor_satiri.dart';
import 'package:json_annotation/json_annotation.dart';

part 'kasa_gunluk_rapor.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class KasaGunlukRapor {
  /// Returns a new [KasaGunlukRapor] instance.
  KasaGunlukRapor({
    required this.uretilmeZamani,

    required this.kaynakVersiyon,

    required this.baslangic,

    required this.bitis,

    required this.satirlar,
  });

  @JsonKey(name: r'uretilmeZamani', required: true, includeIfNull: false)
  final DateTime uretilmeZamani;

  /// Projectionin en son kaynak gecis zamani; araliktan bagimsizdir.
  @JsonKey(name: r'kaynakVersiyon', required: true, includeIfNull: false)
  final DateTime kaynakVersiyon;

  @JsonKey(name: r'baslangic', required: true, includeIfNull: false)
  final DateTime baslangic;

  @JsonKey(name: r'bitis', required: true, includeIfNull: false)
  final DateTime bitis;

  @JsonKey(name: r'satirlar', required: true, includeIfNull: false)
  final List<KasaGunlukRaporSatiri> satirlar;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is KasaGunlukRapor &&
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

  factory KasaGunlukRapor.fromJson(Map<String, dynamic> json) =>
      _$KasaGunlukRaporFromJson(json);

  Map<String, dynamic> toJson() => _$KasaGunlukRaporToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}
