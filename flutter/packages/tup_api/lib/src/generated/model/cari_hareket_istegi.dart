//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:tup_api/src/generated/model/cari_hareket_turu.dart';
import 'package:tup_api/src/generated/model/para_tutari.dart';
import 'package:json_annotation/json_annotation.dart';

part 'cari_hareket_istegi.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class CariHareketIstegi {
  /// Returns a new [CariHareketIstegi] instance.
  CariHareketIstegi({
    required this.turu,

    required this.tutar,

    this.belgeNo,

    this.aciklama,
  });

  @JsonKey(
    name: r'turu',
    required: true,
    includeIfNull: false,
    unknownEnumValue: CariHareketTuru.unknownDefaultOpenApi,
  )
  final CariHareketTuru turu;

  @JsonKey(name: r'tutar', required: true, includeIfNull: false)
  final ParaTutari tutar;

  @JsonKey(name: r'belgeNo', required: false, includeIfNull: false)
  final String? belgeNo;

  @JsonKey(name: r'aciklama', required: false, includeIfNull: false)
  final String? aciklama;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is CariHareketIstegi &&
          other.turu == turu &&
          other.tutar == tutar &&
          other.belgeNo == belgeNo &&
          other.aciklama == aciklama;

  @override
  int get hashCode =>
      turu.hashCode + tutar.hashCode + belgeNo.hashCode + aciklama.hashCode;

  factory CariHareketIstegi.fromJson(Map<String, dynamic> json) =>
      _$CariHareketIstegiFromJson(json);

  Map<String, dynamic> toJson() => _$CariHareketIstegiToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}
