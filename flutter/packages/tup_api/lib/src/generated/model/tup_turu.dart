//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:json_annotation/json_annotation.dart';

part 'tup_turu.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class TupTuru {
  /// Returns a new [TupTuru] instance.
  TupTuru({
    required this.tupTuruId,

    required this.ad,

    required this.marka,

    required this.kapasiteKg,
  });

  @JsonKey(name: r'tupTuruId', required: true, includeIfNull: false)
  final String tupTuruId;

  @JsonKey(name: r'ad', required: true, includeIfNull: false)
  final String ad;

  @JsonKey(name: r'marka', required: true, includeIfNull: false)
  final String marka;

  @JsonKey(name: r'kapasiteKg', required: true, includeIfNull: false)
  final num kapasiteKg;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is TupTuru &&
          other.tupTuruId == tupTuruId &&
          other.ad == ad &&
          other.marka == marka &&
          other.kapasiteKg == kapasiteKg;

  @override
  int get hashCode =>
      tupTuruId.hashCode + ad.hashCode + marka.hashCode + kapasiteKg.hashCode;

  factory TupTuru.fromJson(Map<String, dynamic> json) =>
      _$TupTuruFromJson(json);

  Map<String, dynamic> toJson() => _$TupTuruToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}
