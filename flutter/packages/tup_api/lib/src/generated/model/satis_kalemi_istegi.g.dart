// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'satis_kalemi_istegi.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

SatisKalemiIstegi _$SatisKalemiIstegiFromJson(Map<String, dynamic> json) =>
    $checkedCreate('SatisKalemiIstegi', json, ($checkedConvert) {
      $checkKeys(
        json,
        requiredKeys: const ['tupTuruId', 'miktar', 'birimFiyat'],
      );
      final val = SatisKalemiIstegi(
        tupTuruId: $checkedConvert('tupTuruId', (v) => v as String),
        miktar: $checkedConvert('miktar', (v) => (v as num).toInt()),
        bosIadeMiktari: $checkedConvert(
          'bosIadeMiktari',
          (v) => (v as num?)?.toInt() ?? 0,
        ),
        iadeTupTuruId: $checkedConvert('iadeTupTuruId', (v) => v as String?),
        birimFiyat: $checkedConvert(
          'birimFiyat',
          (v) => ParaTutari.fromJson(v as Map<String, dynamic>),
        ),
        listeBirimFiyati: $checkedConvert(
          'listeBirimFiyati',
          (v) =>
              v == null ? null : ParaTutari.fromJson(v as Map<String, dynamic>),
        ),
        depozitoBirimTutari: $checkedConvert(
          'depozitoBirimTutari',
          (v) =>
              v == null ? null : ParaTutari.fromJson(v as Map<String, dynamic>),
        ),
      );
      return val;
    });

Map<String, dynamic> _$SatisKalemiIstegiToJson(SatisKalemiIstegi instance) =>
    <String, dynamic>{
      'tupTuruId': instance.tupTuruId,
      'miktar': instance.miktar,
      'bosIadeMiktari': ?instance.bosIadeMiktari,
      'iadeTupTuruId': ?instance.iadeTupTuruId,
      'birimFiyat': instance.birimFiyat.toJson(),
      'listeBirimFiyati': ?instance.listeBirimFiyati?.toJson(),
      'depozitoBirimTutari': ?instance.depozitoBirimTutari?.toJson(),
    };
