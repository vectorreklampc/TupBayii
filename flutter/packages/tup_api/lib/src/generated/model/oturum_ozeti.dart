//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:json_annotation/json_annotation.dart';

part 'oturum_ozeti.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class OturumOzeti {
  /// Returns a new [OturumOzeti] instance.
  OturumOzeti({
    required this.oturumId,

    required this.baslangicZamaniUtc,

    required this.sonaErmeZamaniUtc,

    required this.mevcutMu,
  });

  @JsonKey(name: r'oturumId', required: true, includeIfNull: false)
  final String oturumId;

  @JsonKey(name: r'baslangicZamaniUtc', required: true, includeIfNull: false)
  final DateTime baslangicZamaniUtc;

  @JsonKey(name: r'sonaErmeZamaniUtc', required: true, includeIfNull: false)
  final DateTime sonaErmeZamaniUtc;

  /// Bu oturum cagiranin mevcut oturumuysa true.
  @JsonKey(name: r'mevcutMu', required: true, includeIfNull: false)
  final bool mevcutMu;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is OturumOzeti &&
          other.oturumId == oturumId &&
          other.baslangicZamaniUtc == baslangicZamaniUtc &&
          other.sonaErmeZamaniUtc == sonaErmeZamaniUtc &&
          other.mevcutMu == mevcutMu;

  @override
  int get hashCode =>
      oturumId.hashCode +
      baslangicZamaniUtc.hashCode +
      sonaErmeZamaniUtc.hashCode +
      mevcutMu.hashCode;

  factory OturumOzeti.fromJson(Map<String, dynamic> json) =>
      _$OturumOzetiFromJson(json);

  Map<String, dynamic> toJson() => _$OturumOzetiToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}
