//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:json_annotation/json_annotation.dart';

part 'yonetici_dashboard_stok.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class YoneticiDashboardStok {
  /// Returns a new [YoneticiDashboardStok] instance.
  YoneticiDashboardStok({
    required this.doluAdet,

    required this.bosAdet,

    required this.uretilmeZamani,
  });

  @JsonKey(name: r'doluAdet', required: true, includeIfNull: false)
  final int doluAdet;

  @JsonKey(name: r'bosAdet', required: true, includeIfNull: false)
  final int bosAdet;

  @JsonKey(name: r'uretilmeZamani', required: true, includeIfNull: false)
  final DateTime uretilmeZamani;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is YoneticiDashboardStok &&
          other.doluAdet == doluAdet &&
          other.bosAdet == bosAdet &&
          other.uretilmeZamani == uretilmeZamani;

  @override
  int get hashCode =>
      doluAdet.hashCode + bosAdet.hashCode + uretilmeZamani.hashCode;

  factory YoneticiDashboardStok.fromJson(Map<String, dynamic> json) =>
      _$YoneticiDashboardStokFromJson(json);

  Map<String, dynamic> toJson() => _$YoneticiDashboardStokToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}
