//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:tup_api/src/generated/model/satis_odeme_turu.dart';
import 'package:tup_api/src/generated/model/para_tutari.dart';
import 'package:json_annotation/json_annotation.dart';

part 'satis_odeme_sonucu.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class SatisOdemeSonucu {
  /// Returns a new [SatisOdemeSonucu] instance.
  SatisOdemeSonucu({
    required this.sira,

    required this.odemeTuru,

    required this.tutar,
  });

  // minimum: 1
  @JsonKey(name: r'sira', required: true, includeIfNull: false)
  final int sira;

  @JsonKey(
    name: r'odemeTuru',
    required: true,
    includeIfNull: false,
    unknownEnumValue: SatisOdemeTuru.unknownDefaultOpenApi,
  )
  final SatisOdemeTuru odemeTuru;

  @JsonKey(name: r'tutar', required: true, includeIfNull: false)
  final ParaTutari tutar;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is SatisOdemeSonucu &&
          other.sira == sira &&
          other.odemeTuru == odemeTuru &&
          other.tutar == tutar;

  @override
  int get hashCode => sira.hashCode + odemeTuru.hashCode + tutar.hashCode;

  factory SatisOdemeSonucu.fromJson(Map<String, dynamic> json) =>
      _$SatisOdemeSonucuFromJson(json);

  Map<String, dynamic> toJson() => _$SatisOdemeSonucuToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}
