//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:json_annotation/json_annotation.dart';

part 'yonetici_dashboard_teslimat.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class YoneticiDashboardTeslimat {
  /// Returns a new [YoneticiDashboardTeslimat] instance.
  YoneticiDashboardTeslimat({
    required this.bekleyenAdet,

    required this.yuklenenAdet,

    required this.yoldaAdet,

    required this.teslimEdilenAdet,

    required this.basarisizAdet,

    required this.uretilmeZamani,
  });

  /// Planlandi durumundaki teslimatlar (anlik).
  @JsonKey(name: r'bekleyenAdet', required: true, includeIfNull: false)
  final int bekleyenAdet;

  @JsonKey(name: r'yuklenenAdet', required: true, includeIfNull: false)
  final int yuklenenAdet;

  @JsonKey(name: r'yoldaAdet', required: true, includeIfNull: false)
  final int yoldaAdet;

  /// KapanisZamani gun icinde dusen TeslimEdildi adedi.
  @JsonKey(name: r'teslimEdilenAdet', required: true, includeIfNull: false)
  final int teslimEdilenAdet;

  /// KapanisZamani gun icinde dusen Basarisiz adedi.
  @JsonKey(name: r'basarisizAdet', required: true, includeIfNull: false)
  final int basarisizAdet;

  @JsonKey(name: r'uretilmeZamani', required: true, includeIfNull: false)
  final DateTime uretilmeZamani;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is YoneticiDashboardTeslimat &&
          other.bekleyenAdet == bekleyenAdet &&
          other.yuklenenAdet == yuklenenAdet &&
          other.yoldaAdet == yoldaAdet &&
          other.teslimEdilenAdet == teslimEdilenAdet &&
          other.basarisizAdet == basarisizAdet &&
          other.uretilmeZamani == uretilmeZamani;

  @override
  int get hashCode =>
      bekleyenAdet.hashCode +
      yuklenenAdet.hashCode +
      yoldaAdet.hashCode +
      teslimEdilenAdet.hashCode +
      basarisizAdet.hashCode +
      uretilmeZamani.hashCode;

  factory YoneticiDashboardTeslimat.fromJson(Map<String, dynamic> json) =>
      _$YoneticiDashboardTeslimatFromJson(json);

  Map<String, dynamic> toJson() => _$YoneticiDashboardTeslimatToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}
