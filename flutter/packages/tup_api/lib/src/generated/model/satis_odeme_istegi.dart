//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:tup_api/src/generated/model/satis_odeme_turu.dart';
import 'package:tup_api/src/generated/model/para_tutari.dart';
import 'package:json_annotation/json_annotation.dart';

part 'satis_odeme_istegi.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class SatisOdemeIstegi {
  /// Returns a new [SatisOdemeIstegi] instance.
  SatisOdemeIstegi({required this.odemeTuru, required this.tutar});

  @JsonKey(
    name: r'odemeTuru',
    required: true,
    includeIfNull: false,
    unknownEnumValue: SatisOdemeTuru.unknownDefaultOpenApi,
  )
  final SatisOdemeTuru odemeTuru;

  /// Pozitif tutar; parcali odeme birden cok satir olarak verilir.
  @JsonKey(name: r'tutar', required: true, includeIfNull: false)
  final ParaTutari tutar;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is SatisOdemeIstegi &&
          other.odemeTuru == odemeTuru &&
          other.tutar == tutar;

  @override
  int get hashCode => odemeTuru.hashCode + tutar.hashCode;

  factory SatisOdemeIstegi.fromJson(Map<String, dynamic> json) =>
      _$SatisOdemeIstegiFromJson(json);

  Map<String, dynamic> toJson() => _$SatisOdemeIstegiToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}
