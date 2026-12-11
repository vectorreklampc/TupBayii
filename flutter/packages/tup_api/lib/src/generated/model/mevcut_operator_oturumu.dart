//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:json_annotation/json_annotation.dart';

part 'mevcut_operator_oturumu.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class MevcutOperatorOturumu {
  /// Returns a new [MevcutOperatorOturumu] instance.
  MevcutOperatorOturumu({
    required this.oturumId,

    required this.operatorId,

    required this.sonaErmeZamaniUtc,
  });

  @JsonKey(name: r'oturumId', required: true, includeIfNull: false)
  final String oturumId;

  @JsonKey(name: r'operatorId', required: true, includeIfNull: false)
  final String operatorId;

  @JsonKey(name: r'sonaErmeZamaniUtc', required: true, includeIfNull: false)
  final DateTime sonaErmeZamaniUtc;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is MevcutOperatorOturumu &&
          other.oturumId == oturumId &&
          other.operatorId == operatorId &&
          other.sonaErmeZamaniUtc == sonaErmeZamaniUtc;

  @override
  int get hashCode =>
      oturumId.hashCode + operatorId.hashCode + sonaErmeZamaniUtc.hashCode;

  factory MevcutOperatorOturumu.fromJson(Map<String, dynamic> json) =>
      _$MevcutOperatorOturumuFromJson(json);

  Map<String, dynamic> toJson() => _$MevcutOperatorOturumuToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}
