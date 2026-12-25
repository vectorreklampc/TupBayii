//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:tup_api/src/generated/model/yonetici_dashboard_satis.dart';
import 'package:tup_api/src/generated/model/yonetici_dashboard_stok.dart';
import 'package:tup_api/src/generated/model/yonetici_dashboard_finans.dart';
import 'package:tup_api/src/generated/model/yonetici_dashboard_teslimat.dart';
import 'package:json_annotation/json_annotation.dart';

part 'yonetici_dashboard.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class YoneticiDashboard {
  /// Returns a new [YoneticiDashboard] instance.
  YoneticiDashboard({
    required this.uretilmeZamani,

    required this.gun,

    required this.satis,

    required this.stok,

    required this.finans,

    required this.teslimat,
  });

  @JsonKey(name: r'uretilmeZamani', required: true, includeIfNull: false)
  final DateTime uretilmeZamani;

  /// Dashboardun raporladigi is gunu (Europe/Istanbul).
  @JsonKey(name: r'gun', required: true, includeIfNull: false)
  final DateTime gun;

  @JsonKey(name: r'satis', required: true, includeIfNull: false)
  final YoneticiDashboardSatis satis;

  @JsonKey(name: r'stok', required: true, includeIfNull: false)
  final YoneticiDashboardStok stok;

  @JsonKey(name: r'finans', required: true, includeIfNull: false)
  final YoneticiDashboardFinans finans;

  @JsonKey(name: r'teslimat', required: true, includeIfNull: false)
  final YoneticiDashboardTeslimat teslimat;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is YoneticiDashboard &&
          other.uretilmeZamani == uretilmeZamani &&
          other.gun == gun &&
          other.satis == satis &&
          other.stok == stok &&
          other.finans == finans &&
          other.teslimat == teslimat;

  @override
  int get hashCode =>
      uretilmeZamani.hashCode +
      gun.hashCode +
      satis.hashCode +
      stok.hashCode +
      finans.hashCode +
      teslimat.hashCode;

  factory YoneticiDashboard.fromJson(Map<String, dynamic> json) =>
      _$YoneticiDashboardFromJson(json);

  Map<String, dynamic> toJson() => _$YoneticiDashboardToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}
