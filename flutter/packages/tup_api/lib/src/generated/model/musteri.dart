//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:tup_api/src/generated/model/musteri_turu.dart';
import 'package:json_annotation/json_annotation.dart';

part 'musteri.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class Musteri {
  /// Returns a new [Musteri] instance.
  Musteri({
    required this.musteriId,

    required this.turu,

    required this.ad,

    required this.telefon,

    this.vergiNumarasi,

    required this.aktifMi,

    required this.version,
  });

  @JsonKey(name: r'musteriId', required: true, includeIfNull: false)
  final String musteriId;

  @JsonKey(
    name: r'turu',
    required: true,
    includeIfNull: false,
    unknownEnumValue: MusteriTuru.unknownDefaultOpenApi,
  )
  final MusteriTuru turu;

  @JsonKey(name: r'ad', required: true, includeIfNull: false)
  final String ad;

  /// Kanonik rakam bicimi (10-15 rakam).
  @JsonKey(name: r'telefon', required: true, includeIfNull: false)
  final String telefon;

  @JsonKey(name: r'vergiNumarasi', required: false, includeIfNull: false)
  final String? vergiNumarasi;

  @JsonKey(name: r'aktifMi', required: true, includeIfNull: false)
  final bool aktifMi;

  // minimum: 1
  @JsonKey(name: r'version', required: true, includeIfNull: false)
  final int version;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is Musteri &&
          other.musteriId == musteriId &&
          other.turu == turu &&
          other.ad == ad &&
          other.telefon == telefon &&
          other.vergiNumarasi == vergiNumarasi &&
          other.aktifMi == aktifMi &&
          other.version == version;

  @override
  int get hashCode =>
      musteriId.hashCode +
      turu.hashCode +
      ad.hashCode +
      telefon.hashCode +
      (vergiNumarasi == null ? 0 : vergiNumarasi.hashCode) +
      aktifMi.hashCode +
      version.hashCode;

  factory Musteri.fromJson(Map<String, dynamic> json) =>
      _$MusteriFromJson(json);

  Map<String, dynamic> toJson() => _$MusteriToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}
