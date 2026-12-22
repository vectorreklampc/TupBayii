//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:tup_api/src/generated/model/para_tutari.dart';
import 'package:json_annotation/json_annotation.dart';

part 'yonetici_dashboard_satis.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class YoneticiDashboardSatis {
  /// Returns a new [YoneticiDashboardSatis] instance.
  YoneticiDashboardSatis({
    required this.tamamlananAdet,

    required this.tamamlananTutar,

    required this.iptalAdet,

    required this.uretilmeZamani,
  });

  /// Gun icinde TamamlanmaZamani dusen satis adedi.
  @JsonKey(name: r'tamamlananAdet', required: true, includeIfNull: false)
  final int tamamlananAdet;

  @JsonKey(name: r'tamamlananTutar', required: true, includeIfNull: false)
  final ParaTutari tamamlananTutar;

  /// Gun icinde IptalZamani dusen iptal adedi.
  @JsonKey(name: r'iptalAdet', required: true, includeIfNull: false)
  final int iptalAdet;

  @JsonKey(name: r'uretilmeZamani', required: true, includeIfNull: false)
  final DateTime uretilmeZamani;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is YoneticiDashboardSatis &&
          other.tamamlananAdet == tamamlananAdet &&
          other.tamamlananTutar == tamamlananTutar &&
          other.iptalAdet == iptalAdet &&
          other.uretilmeZamani == uretilmeZamani;

  @override
  int get hashCode =>
      tamamlananAdet.hashCode +
      tamamlananTutar.hashCode +
      iptalAdet.hashCode +
      uretilmeZamani.hashCode;

  factory YoneticiDashboardSatis.fromJson(Map<String, dynamic> json) =>
      _$YoneticiDashboardSatisFromJson(json);

  Map<String, dynamic> toJson() => _$YoneticiDashboardSatisToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}
