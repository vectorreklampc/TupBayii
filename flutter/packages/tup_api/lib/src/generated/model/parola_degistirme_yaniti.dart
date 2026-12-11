//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:json_annotation/json_annotation.dart';

part 'parola_degistirme_yaniti.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class ParolaDegistirmeYaniti {
  /// Returns a new [ParolaDegistirmeYaniti] instance.
  ParolaDegistirmeYaniti({required this.degistirmeZamaniUtc});

  @JsonKey(name: r'degistirmeZamaniUtc', required: true, includeIfNull: false)
  final DateTime degistirmeZamaniUtc;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is ParolaDegistirmeYaniti &&
          other.degistirmeZamaniUtc == degistirmeZamaniUtc;

  @override
  int get hashCode => degistirmeZamaniUtc.hashCode;

  factory ParolaDegistirmeYaniti.fromJson(Map<String, dynamic> json) =>
      _$ParolaDegistirmeYanitiFromJson(json);

  Map<String, dynamic> toJson() => _$ParolaDegistirmeYanitiToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}
