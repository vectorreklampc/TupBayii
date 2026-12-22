//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:tup_api/src/generated/model/para_tutari.dart';
import 'package:json_annotation/json_annotation.dart';

part 'emanet_rapor_satiri.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class EmanetRaporSatiri {
  /// Returns a new [EmanetRaporSatiri] instance.
  EmanetRaporSatiri({
    required this.musteriId,

    required this.tupTuruId,

    required this.emanetAdet,

    required this.depozitoBirimTutari,

    required this.depozitoToplam,
  });

  @JsonKey(name: r'musteriId', required: true, includeIfNull: false)
  final String musteriId;

  @JsonKey(name: r'tupTuruId', required: true, includeIfNull: false)
  final String tupTuruId;

  @JsonKey(name: r'emanetAdet', required: true, includeIfNull: false)
  final int emanetAdet;

  @JsonKey(name: r'depozitoBirimTutari', required: true, includeIfNull: false)
  final ParaTutari depozitoBirimTutari;

  @JsonKey(name: r'depozitoToplam', required: true, includeIfNull: false)
  final ParaTutari depozitoToplam;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is EmanetRaporSatiri &&
          other.musteriId == musteriId &&
          other.tupTuruId == tupTuruId &&
          other.emanetAdet == emanetAdet &&
          other.depozitoBirimTutari == depozitoBirimTutari &&
          other.depozitoToplam == depozitoToplam;

  @override
  int get hashCode =>
      musteriId.hashCode +
      tupTuruId.hashCode +
      emanetAdet.hashCode +
      depozitoBirimTutari.hashCode +
      depozitoToplam.hashCode;

  factory EmanetRaporSatiri.fromJson(Map<String, dynamic> json) =>
      _$EmanetRaporSatiriFromJson(json);

  Map<String, dynamic> toJson() => _$EmanetRaporSatiriToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}
