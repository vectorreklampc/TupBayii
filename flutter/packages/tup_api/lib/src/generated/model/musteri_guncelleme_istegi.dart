//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:tup_api/src/generated/model/musteri_turu.dart';
import 'package:json_annotation/json_annotation.dart';

part 'musteri_guncelleme_istegi.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class MusteriGuncellemeIstegi {
  /// Returns a new [MusteriGuncellemeIstegi] instance.
  MusteriGuncellemeIstegi({
    required this.version,

    this.turu,

    this.ad,

    this.telefon,

    this.vergiNumarasi,
  });

  /// Beklenen version; stale ise 409 CONCURRENCY_CONFLICT.
  // minimum: 1
  @JsonKey(name: r'version', required: true, includeIfNull: false)
  final int version;

  @JsonKey(
    name: r'turu',
    required: false,
    includeIfNull: false,
    unknownEnumValue: MusteriTuru.unknownDefaultOpenApi,
  )
  final MusteriTuru? turu;

  @JsonKey(name: r'ad', required: false, includeIfNull: false)
  final String? ad;

  @JsonKey(name: r'telefon', required: false, includeIfNull: false)
  final String? telefon;

  @JsonKey(name: r'vergiNumarasi', required: false, includeIfNull: false)
  final String? vergiNumarasi;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is MusteriGuncellemeIstegi &&
          other.version == version &&
          other.turu == turu &&
          other.ad == ad &&
          other.telefon == telefon &&
          other.vergiNumarasi == vergiNumarasi;

  @override
  int get hashCode =>
      version.hashCode +
      turu.hashCode +
      ad.hashCode +
      telefon.hashCode +
      vergiNumarasi.hashCode;

  factory MusteriGuncellemeIstegi.fromJson(Map<String, dynamic> json) =>
      _$MusteriGuncellemeIstegiFromJson(json);

  Map<String, dynamic> toJson() => _$MusteriGuncellemeIstegiToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}
