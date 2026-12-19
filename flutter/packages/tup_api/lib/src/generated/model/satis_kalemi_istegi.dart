//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:tup_api/src/generated/model/para_tutari.dart';
import 'package:json_annotation/json_annotation.dart';

part 'satis_kalemi_istegi.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class SatisKalemiIstegi {
  /// Returns a new [SatisKalemiIstegi] instance.
  SatisKalemiIstegi({
    required this.tupTuruId,

    required this.miktar,

    this.bosIadeMiktari = 0,

    this.iadeTupTuruId,

    required this.birimFiyat,

    this.listeBirimFiyati,

    this.depozitoBirimTutari,
  });

  /// Satilan dolu tupun turu (Cylinders tup_turu).
  @JsonKey(name: r'tupTuruId', required: true, includeIfNull: false)
  final String tupTuruId;

  /// Satilan dolu adet.
  // minimum: 1
  @JsonKey(name: r'miktar', required: true, includeIfNull: false)
  final int miktar;

  /// Iade alinan bos adet; miktar'i asamaz.
  // minimum: 0
  @JsonKey(
    defaultValue: 0,
    name: r'bosIadeMiktari',
    required: false,
    includeIfNull: false,
  )
  final int? bosIadeMiktari;

  /// Iade edilen bos tupun turu; verilmezse tupTuruId ile ayni sayilir (capraz-tur degisim policy degerlendirmesine girer).
  @JsonKey(name: r'iadeTupTuruId', required: false, includeIfNull: false)
  final String? iadeTupTuruId;

  @JsonKey(name: r'birimFiyat', required: true, includeIfNull: false)
  final ParaTutari birimFiyat;

  /// Cagiranin Pricing'den cozdugu liste fiyati snapshot'i; birimFiyat'tan farkliysa fiyat override sayilir.
  @JsonKey(name: r'listeBirimFiyati', required: false, includeIfNull: false)
  final ParaTutari? listeBirimFiyati;

  /// Cagiranin beyan ettigi depozito birim tutari; kalem depozitosu (miktar - bosIadeMiktari) x birim olarak yazilir.
  @JsonKey(name: r'depozitoBirimTutari', required: false, includeIfNull: false)
  final ParaTutari? depozitoBirimTutari;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is SatisKalemiIstegi &&
          other.tupTuruId == tupTuruId &&
          other.miktar == miktar &&
          other.bosIadeMiktari == bosIadeMiktari &&
          other.iadeTupTuruId == iadeTupTuruId &&
          other.birimFiyat == birimFiyat &&
          other.listeBirimFiyati == listeBirimFiyati &&
          other.depozitoBirimTutari == depozitoBirimTutari;

  @override
  int get hashCode =>
      tupTuruId.hashCode +
      miktar.hashCode +
      bosIadeMiktari.hashCode +
      iadeTupTuruId.hashCode +
      birimFiyat.hashCode +
      listeBirimFiyati.hashCode +
      depozitoBirimTutari.hashCode;

  factory SatisKalemiIstegi.fromJson(Map<String, dynamic> json) =>
      _$SatisKalemiIstegiFromJson(json);

  Map<String, dynamic> toJson() => _$SatisKalemiIstegiToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}
