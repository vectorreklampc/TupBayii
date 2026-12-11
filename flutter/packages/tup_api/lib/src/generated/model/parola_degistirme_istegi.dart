//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:json_annotation/json_annotation.dart';

part 'parola_degistirme_istegi.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class ParolaDegistirmeIstegi {
  /// Returns a new [ParolaDegistirmeIstegi] instance.
  ParolaDegistirmeIstegi({
    required this.mevcutParola,

    required this.yeniParola,
  });

  @JsonKey(name: r'mevcutParola', required: true, includeIfNull: false)
  final String mevcutParola;

  @JsonKey(name: r'yeniParola', required: true, includeIfNull: false)
  final String yeniParola;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is ParolaDegistirmeIstegi &&
          other.mevcutParola == mevcutParola &&
          other.yeniParola == yeniParola;

  @override
  int get hashCode => mevcutParola.hashCode + yeniParola.hashCode;

  factory ParolaDegistirmeIstegi.fromJson(Map<String, dynamic> json) =>
      _$ParolaDegistirmeIstegiFromJson(json);

  Map<String, dynamic> toJson() => _$ParolaDegistirmeIstegiToJson(this);

  @override
  String toString() {
    final json = toJson();
    if (json.containsKey(r'mevcutParola')) json[r'mevcutParola'] = '***';
    if (json.containsKey(r'yeniParola')) json[r'yeniParola'] = '***';
    return json.toString();
  }
}
