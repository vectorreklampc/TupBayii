//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:tup_api/src/generated/model/degisim_izin_sonucu.dart';
import 'package:tup_api/src/generated/model/para_tutari.dart';
import 'package:json_annotation/json_annotation.dart';

part 'satis_kalemi_sonucu.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class SatisKalemiSonucu {
  /// Returns a new [SatisKalemiSonucu] instance.
  SatisKalemiSonucu({
    required this.sira,

    required this.tupTuruId,

    required this.miktar,

    required this.bosIadeMiktari,

    this.iadeTupTuruId,

    required this.birimFiyat,

    this.listeBirimFiyati,

    required this.tutar,

    required this.depozitoBirimTutari,

    required this.depozitoTutari,

    this.iadeMarka,

    this.iadeKapasiteKg,

    this.degisimSonucu,
  });

  // minimum: 1
  @JsonKey(name: r'sira', required: true, includeIfNull: false)
  final int sira;

  @JsonKey(name: r'tupTuruId', required: true, includeIfNull: false)
  final String tupTuruId;

  // minimum: 1
  @JsonKey(name: r'miktar', required: true, includeIfNull: false)
  final int miktar;

  // minimum: 0
  @JsonKey(name: r'bosIadeMiktari', required: true, includeIfNull: false)
  final int bosIadeMiktari;

  @JsonKey(name: r'iadeTupTuruId', required: false, includeIfNull: false)
  final String? iadeTupTuruId;

  @JsonKey(name: r'birimFiyat', required: true, includeIfNull: false)
  final ParaTutari birimFiyat;

  @JsonKey(name: r'listeBirimFiyati', required: false, includeIfNull: false)
  final ParaTutari? listeBirimFiyati;

  @JsonKey(name: r'tutar', required: true, includeIfNull: false)
  final ParaTutari tutar;

  @JsonKey(name: r'depozitoBirimTutari', required: true, includeIfNull: false)
  final ParaTutari depozitoBirimTutari;

  @JsonKey(name: r'depozitoTutari', required: true, includeIfNull: false)
  final ParaTutari depozitoTutari;

  @JsonKey(name: r'iadeMarka', required: false, includeIfNull: false)
  final String? iadeMarka;

  @JsonKey(name: r'iadeKapasiteKg', required: false, includeIfNull: false)
  final num? iadeKapasiteKg;

  @JsonKey(
    name: r'degisimSonucu',
    required: false,
    includeIfNull: false,
    unknownEnumValue: DegisimIzinSonucu.unknownDefaultOpenApi,
  )
  final DegisimIzinSonucu? degisimSonucu;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is SatisKalemiSonucu &&
          other.sira == sira &&
          other.tupTuruId == tupTuruId &&
          other.miktar == miktar &&
          other.bosIadeMiktari == bosIadeMiktari &&
          other.iadeTupTuruId == iadeTupTuruId &&
          other.birimFiyat == birimFiyat &&
          other.listeBirimFiyati == listeBirimFiyati &&
          other.tutar == tutar &&
          other.depozitoBirimTutari == depozitoBirimTutari &&
          other.depozitoTutari == depozitoTutari &&
          other.iadeMarka == iadeMarka &&
          other.iadeKapasiteKg == iadeKapasiteKg &&
          other.degisimSonucu == degisimSonucu;

  @override
  int get hashCode =>
      sira.hashCode +
      tupTuruId.hashCode +
      miktar.hashCode +
      bosIadeMiktari.hashCode +
      (iadeTupTuruId == null ? 0 : iadeTupTuruId.hashCode) +
      birimFiyat.hashCode +
      (listeBirimFiyati == null ? 0 : listeBirimFiyati.hashCode) +
      tutar.hashCode +
      depozitoBirimTutari.hashCode +
      depozitoTutari.hashCode +
      (iadeMarka == null ? 0 : iadeMarka.hashCode) +
      (iadeKapasiteKg == null ? 0 : iadeKapasiteKg.hashCode) +
      (degisimSonucu == null ? 0 : degisimSonucu.hashCode);

  factory SatisKalemiSonucu.fromJson(Map<String, dynamic> json) =>
      _$SatisKalemiSonucuFromJson(json);

  Map<String, dynamic> toJson() => _$SatisKalemiSonucuToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}
