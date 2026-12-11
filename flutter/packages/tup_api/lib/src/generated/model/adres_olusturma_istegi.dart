//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:json_annotation/json_annotation.dart';

part 'adres_olusturma_istegi.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class AdresOlusturmaIstegi {
  /// Returns a new [AdresOlusturmaIstegi] instance.
  AdresOlusturmaIstegi({
    required this.baslik,

    this.mahalle,

    required this.adresSatiri,

    this.ilce,

    this.il,

    this.teslimatNotu,

    this.birincilMi,
  });

  @JsonKey(name: r'baslik', required: true, includeIfNull: false)
  final String baslik;

  @JsonKey(name: r'mahalle', required: false, includeIfNull: false)
  final String? mahalle;

  @JsonKey(name: r'adresSatiri', required: true, includeIfNull: false)
  final String adresSatiri;

  @JsonKey(name: r'ilce', required: false, includeIfNull: false)
  final String? ilce;

  @JsonKey(name: r'il', required: false, includeIfNull: false)
  final String? il;

  @JsonKey(name: r'teslimatNotu', required: false, includeIfNull: false)
  final String? teslimatNotu;

  /// true ise onceki aktif birincil adres ayni transaction icinde indirilir.
  @JsonKey(name: r'birincilMi', required: false, includeIfNull: false)
  final bool? birincilMi;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is AdresOlusturmaIstegi &&
          other.baslik == baslik &&
          other.mahalle == mahalle &&
          other.adresSatiri == adresSatiri &&
          other.ilce == ilce &&
          other.il == il &&
          other.teslimatNotu == teslimatNotu &&
          other.birincilMi == birincilMi;

  @override
  int get hashCode =>
      baslik.hashCode +
      mahalle.hashCode +
      adresSatiri.hashCode +
      ilce.hashCode +
      il.hashCode +
      teslimatNotu.hashCode +
      birincilMi.hashCode;

  factory AdresOlusturmaIstegi.fromJson(Map<String, dynamic> json) =>
      _$AdresOlusturmaIstegiFromJson(json);

  Map<String, dynamic> toJson() => _$AdresOlusturmaIstegiToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}
