//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:json_annotation/json_annotation.dart';

part 'musteri_adresi.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class MusteriAdresi {
  /// Returns a new [MusteriAdresi] instance.
  MusteriAdresi({
    required this.adresId,

    required this.musteriId,

    required this.baslik,

    this.mahalle,

    required this.adresSatiri,

    this.ilce,

    this.il,

    this.teslimatNotu,

    required this.birincilMi,
  });

  @JsonKey(name: r'adresId', required: true, includeIfNull: false)
  final String adresId;

  @JsonKey(name: r'musteriId', required: true, includeIfNull: false)
  final String musteriId;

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

  @JsonKey(name: r'birincilMi', required: true, includeIfNull: false)
  final bool birincilMi;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is MusteriAdresi &&
          other.adresId == adresId &&
          other.musteriId == musteriId &&
          other.baslik == baslik &&
          other.mahalle == mahalle &&
          other.adresSatiri == adresSatiri &&
          other.ilce == ilce &&
          other.il == il &&
          other.teslimatNotu == teslimatNotu &&
          other.birincilMi == birincilMi;

  @override
  int get hashCode =>
      adresId.hashCode +
      musteriId.hashCode +
      baslik.hashCode +
      (mahalle == null ? 0 : mahalle.hashCode) +
      adresSatiri.hashCode +
      (ilce == null ? 0 : ilce.hashCode) +
      (il == null ? 0 : il.hashCode) +
      (teslimatNotu == null ? 0 : teslimatNotu.hashCode) +
      birincilMi.hashCode;

  factory MusteriAdresi.fromJson(Map<String, dynamic> json) =>
      _$MusteriAdresiFromJson(json);

  Map<String, dynamic> toJson() => _$MusteriAdresiToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}
