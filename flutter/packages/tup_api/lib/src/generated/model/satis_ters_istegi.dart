//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:json_annotation/json_annotation.dart';

part 'satis_ters_istegi.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class SatisTersIstegi {
  /// Returns a new [SatisTersIstegi] instance.
  SatisTersIstegi({this.fiyatOnayKullaniciId});

  /// Verilirse reversal belgesine orijinalin onayinin yerine yazilir.
  @JsonKey(name: r'fiyatOnayKullaniciId', required: false, includeIfNull: false)
  final String? fiyatOnayKullaniciId;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is SatisTersIstegi &&
          other.fiyatOnayKullaniciId == fiyatOnayKullaniciId;

  @override
  int get hashCode => fiyatOnayKullaniciId.hashCode;

  factory SatisTersIstegi.fromJson(Map<String, dynamic> json) =>
      _$SatisTersIstegiFromJson(json);

  Map<String, dynamic> toJson() => _$SatisTersIstegiToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}
