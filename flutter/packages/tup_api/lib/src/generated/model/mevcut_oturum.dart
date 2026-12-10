//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:json_annotation/json_annotation.dart';

part 'mevcut_oturum.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class MevcutOturum {
  /// Returns a new [MevcutOturum] instance.
  MevcutOturum({
    required this.oturumId,

    required this.kullaniciId,

    required this.sonaErmeZamaniUtc,
  });

  @JsonKey(name: r'oturumId', required: true, includeIfNull: false)
  final String oturumId;

  @JsonKey(name: r'kullaniciId', required: true, includeIfNull: false)
  final String kullaniciId;

  @JsonKey(name: r'sonaErmeZamaniUtc', required: true, includeIfNull: false)
  final DateTime sonaErmeZamaniUtc;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is MevcutOturum &&
          other.oturumId == oturumId &&
          other.kullaniciId == kullaniciId &&
          other.sonaErmeZamaniUtc == sonaErmeZamaniUtc;

  @override
  int get hashCode =>
      oturumId.hashCode + kullaniciId.hashCode + sonaErmeZamaniUtc.hashCode;

  factory MevcutOturum.fromJson(Map<String, dynamic> json) =>
      _$MevcutOturumFromJson(json);

  Map<String, dynamic> toJson() => _$MevcutOturumToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}
