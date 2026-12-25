//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:json_annotation/json_annotation.dart';

part 'kurye_dispatch_kaynak_versiyonlari.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class KuryeDispatchKaynakVersiyonlari {
  /// Returns a new [KuryeDispatchKaynakVersiyonlari] instance.
  KuryeDispatchKaynakVersiyonlari({required this.dispatch, required this.filo});

  /// Orders gorev kaydinin son gecis zamani; hic gorev yoksa null.
  @JsonKey(name: r'dispatch', required: true, includeIfNull: true)
  final DateTime? dispatch;

  /// Fleet arac kaydinin son guncelleme zamani; hic arac yoksa null.
  @JsonKey(name: r'filo', required: true, includeIfNull: true)
  final DateTime? filo;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is KuryeDispatchKaynakVersiyonlari &&
          other.dispatch == dispatch &&
          other.filo == filo;

  @override
  int get hashCode =>
      (dispatch == null ? 0 : dispatch.hashCode) +
      (filo == null ? 0 : filo.hashCode);

  factory KuryeDispatchKaynakVersiyonlari.fromJson(Map<String, dynamic> json) =>
      _$KuryeDispatchKaynakVersiyonlariFromJson(json);

  Map<String, dynamic> toJson() =>
      _$KuryeDispatchKaynakVersiyonlariToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}
