//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:tup_api/src/generated/model/para_tutari.dart';
import 'package:json_annotation/json_annotation.dart';

part 'cari_acik_borc_kirilimi.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class CariAcikBorcKirilimi {
  /// Returns a new [CariAcikBorcKirilimi] instance.
  CariAcikBorcKirilimi({
    required this.vadesiz,

    required this.vadesiGelmemis,

    required this.gecikme1Ve30,

    required this.gecikme31Ve60,

    required this.gecikme61Ve90,

    required this.gecikme90Uzeri,
  });

  /// Vade tarihi tasimayan borcun acik kalan kismi.
  @JsonKey(name: r'vadesiz', required: true, includeIfNull: false)
  final ParaTutari vadesiz;

  @JsonKey(name: r'vadesiGelmemis', required: true, includeIfNull: false)
  final ParaTutari vadesiGelmemis;

  @JsonKey(name: r'gecikme1Ve30', required: true, includeIfNull: false)
  final ParaTutari gecikme1Ve30;

  @JsonKey(name: r'gecikme31Ve60', required: true, includeIfNull: false)
  final ParaTutari gecikme31Ve60;

  @JsonKey(name: r'gecikme61Ve90', required: true, includeIfNull: false)
  final ParaTutari gecikme61Ve90;

  @JsonKey(name: r'gecikme90Uzeri', required: true, includeIfNull: false)
  final ParaTutari gecikme90Uzeri;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is CariAcikBorcKirilimi &&
          other.vadesiz == vadesiz &&
          other.vadesiGelmemis == vadesiGelmemis &&
          other.gecikme1Ve30 == gecikme1Ve30 &&
          other.gecikme31Ve60 == gecikme31Ve60 &&
          other.gecikme61Ve90 == gecikme61Ve90 &&
          other.gecikme90Uzeri == gecikme90Uzeri;

  @override
  int get hashCode =>
      vadesiz.hashCode +
      vadesiGelmemis.hashCode +
      gecikme1Ve30.hashCode +
      gecikme31Ve60.hashCode +
      gecikme61Ve90.hashCode +
      gecikme90Uzeri.hashCode;

  factory CariAcikBorcKirilimi.fromJson(Map<String, dynamic> json) =>
      _$CariAcikBorcKirilimiFromJson(json);

  Map<String, dynamic> toJson() => _$CariAcikBorcKirilimiToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}
