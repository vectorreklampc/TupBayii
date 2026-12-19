//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:tup_api/src/generated/model/para_tutari.dart';
import 'package:json_annotation/json_annotation.dart';

part 'satis_taslak_tamamlama_istegi.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class SatisTaslakTamamlamaIstegi {
  /// Returns a new [SatisTaslakTamamlamaIstegi] instance.
  SatisTaslakTamamlamaIstegi({
    required this.aracLokasyonId,

    required this.musteriLokasyonId,

    this.indirimTutari,

    this.indirimGerekcesi,

    this.fiyatOnayKullaniciId,
  });

  @JsonKey(name: r'aracLokasyonId', required: true, includeIfNull: false)
  final String aracLokasyonId;

  @JsonKey(name: r'musteriLokasyonId', required: true, includeIfNull: false)
  final String musteriLokasyonId;

  @JsonKey(name: r'indirimTutari', required: false, includeIfNull: false)
  final ParaTutari? indirimTutari;

  @JsonKey(name: r'indirimGerekcesi', required: false, includeIfNull: false)
  final String? indirimGerekcesi;

  @JsonKey(name: r'fiyatOnayKullaniciId', required: false, includeIfNull: false)
  final String? fiyatOnayKullaniciId;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is SatisTaslakTamamlamaIstegi &&
          other.aracLokasyonId == aracLokasyonId &&
          other.musteriLokasyonId == musteriLokasyonId &&
          other.indirimTutari == indirimTutari &&
          other.indirimGerekcesi == indirimGerekcesi &&
          other.fiyatOnayKullaniciId == fiyatOnayKullaniciId;

  @override
  int get hashCode =>
      aracLokasyonId.hashCode +
      musteriLokasyonId.hashCode +
      indirimTutari.hashCode +
      indirimGerekcesi.hashCode +
      fiyatOnayKullaniciId.hashCode;

  factory SatisTaslakTamamlamaIstegi.fromJson(Map<String, dynamic> json) =>
      _$SatisTaslakTamamlamaIstegiFromJson(json);

  Map<String, dynamic> toJson() => _$SatisTaslakTamamlamaIstegiToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}
