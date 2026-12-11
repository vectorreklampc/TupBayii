//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:tup_api/src/generated/model/musteri_turu.dart';
import 'package:json_annotation/json_annotation.dart';

part 'musteri_olusturma_istegi.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class MusteriOlusturmaIstegi {
  /// Returns a new [MusteriOlusturmaIstegi] instance.
  MusteriOlusturmaIstegi({
    required this.turu,

    required this.ad,

    required this.telefon,

    this.vergiNumarasi,
  });

  @JsonKey(
    name: r'turu',
    required: true,
    includeIfNull: false,
    unknownEnumValue: MusteriTuru.unknownDefaultOpenApi,
  )
  final MusteriTuru turu;

  @JsonKey(name: r'ad', required: true, includeIfNull: false)
  final String ad;

  /// Kanonik rakamlara normalize edilir (10-15 rakam).
  @JsonKey(name: r'telefon', required: true, includeIfNull: false)
  final String telefon;

  @JsonKey(name: r'vergiNumarasi', required: false, includeIfNull: false)
  final String? vergiNumarasi;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is MusteriOlusturmaIstegi &&
          other.turu == turu &&
          other.ad == ad &&
          other.telefon == telefon &&
          other.vergiNumarasi == vergiNumarasi;

  @override
  int get hashCode =>
      turu.hashCode + ad.hashCode + telefon.hashCode + vergiNumarasi.hashCode;

  factory MusteriOlusturmaIstegi.fromJson(Map<String, dynamic> json) =>
      _$MusteriOlusturmaIstegiFromJson(json);

  Map<String, dynamic> toJson() => _$MusteriOlusturmaIstegiToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}
