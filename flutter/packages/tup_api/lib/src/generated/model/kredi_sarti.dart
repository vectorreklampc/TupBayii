//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:tup_api/src/generated/model/para_tutari.dart';
import 'package:json_annotation/json_annotation.dart';

part 'kredi_sarti.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class KrediSarti {
  /// Returns a new [KrediSarti] instance.
  KrediSarti({
    required this.musteriId,

    required this.krediLimiti,

    required this.vadeGunu,
  });

  @JsonKey(name: r'musteriId', required: true, includeIfNull: false)
  final String musteriId;

  @JsonKey(name: r'krediLimiti', required: true, includeIfNull: true)
  final ParaTutari? krediLimiti;

  // minimum: 1
  @JsonKey(name: r'vadeGunu', required: true, includeIfNull: true)
  final int? vadeGunu;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is KrediSarti &&
          other.musteriId == musteriId &&
          other.krediLimiti == krediLimiti &&
          other.vadeGunu == vadeGunu;

  @override
  int get hashCode =>
      musteriId.hashCode +
      (krediLimiti == null ? 0 : krediLimiti.hashCode) +
      (vadeGunu == null ? 0 : vadeGunu.hashCode);

  factory KrediSarti.fromJson(Map<String, dynamic> json) =>
      _$KrediSartiFromJson(json);

  Map<String, dynamic> toJson() => _$KrediSartiToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}
