//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:tup_api/src/generated/model/para_tutari.dart';
import 'package:json_annotation/json_annotation.dart';

part 'kredi_sarti_istegi.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class KrediSartiIstegi {
  /// Returns a new [KrediSartiIstegi] instance.
  KrediSartiIstegi({required this.krediLimiti, required this.vadeGunu});

  @JsonKey(name: r'krediLimiti', required: true, includeIfNull: true)
  final ParaTutari? krediLimiti;

  /// null = pesin (vadesiz).
  // minimum: 1
  @JsonKey(name: r'vadeGunu', required: true, includeIfNull: true)
  final int? vadeGunu;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is KrediSartiIstegi &&
          other.krediLimiti == krediLimiti &&
          other.vadeGunu == vadeGunu;

  @override
  int get hashCode =>
      (krediLimiti == null ? 0 : krediLimiti.hashCode) +
      (vadeGunu == null ? 0 : vadeGunu.hashCode);

  factory KrediSartiIstegi.fromJson(Map<String, dynamic> json) =>
      _$KrediSartiIstegiFromJson(json);

  Map<String, dynamic> toJson() => _$KrediSartiIstegiToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}
