// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'satis_kalemi_sonucu.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

SatisKalemiSonucu _$SatisKalemiSonucuFromJson(Map<String, dynamic> json) =>
    $checkedCreate('SatisKalemiSonucu', json, ($checkedConvert) {
      $checkKeys(
        json,
        requiredKeys: const [
          'sira',
          'tupTuruId',
          'miktar',
          'bosIadeMiktari',
          'birimFiyat',
          'tutar',
          'depozitoBirimTutari',
          'depozitoTutari',
        ],
      );
      final val = SatisKalemiSonucu(
        sira: $checkedConvert('sira', (v) => (v as num).toInt()),
        tupTuruId: $checkedConvert('tupTuruId', (v) => v as String),
        miktar: $checkedConvert('miktar', (v) => (v as num).toInt()),
        bosIadeMiktari: $checkedConvert(
          'bosIadeMiktari',
          (v) => (v as num).toInt(),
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
        tutar: $checkedConvert(
          'tutar',
          (v) => ParaTutari.fromJson(v as Map<String, dynamic>),
        ),
        depozitoBirimTutari: $checkedConvert(
          'depozitoBirimTutari',
          (v) => ParaTutari.fromJson(v as Map<String, dynamic>),
        ),
        depozitoTutari: $checkedConvert(
          'depozitoTutari',
          (v) => ParaTutari.fromJson(v as Map<String, dynamic>),
        ),
        iadeMarka: $checkedConvert('iadeMarka', (v) => v as String?),
        iadeKapasiteKg: $checkedConvert('iadeKapasiteKg', (v) => v as num?),
        degisimSonucu: $checkedConvert(
          'degisimSonucu',
          (v) => $enumDecodeNullable(
            _$DegisimIzinSonucuEnumMap,
            v,
            unknownValue: DegisimIzinSonucu.unknownDefaultOpenApi,
          ),
        ),
      );
      return val;
    });

Map<String, dynamic> _$SatisKalemiSonucuToJson(SatisKalemiSonucu instance) =>
    <String, dynamic>{
      'sira': instance.sira,
      'tupTuruId': instance.tupTuruId,
      'miktar': instance.miktar,
      'bosIadeMiktari': instance.bosIadeMiktari,
      'iadeTupTuruId': ?instance.iadeTupTuruId,
      'birimFiyat': instance.birimFiyat.toJson(),
      'listeBirimFiyati': ?instance.listeBirimFiyati?.toJson(),
      'tutar': instance.tutar.toJson(),
      'depozitoBirimTutari': instance.depozitoBirimTutari.toJson(),
      'depozitoTutari': instance.depozitoTutari.toJson(),
      'iadeMarka': ?instance.iadeMarka,
      'iadeKapasiteKg': ?instance.iadeKapasiteKg,
      'degisimSonucu': ?_$DegisimIzinSonucuEnumMap[instance.degisimSonucu],
    };

const _$DegisimIzinSonucuEnumMap = {
  DegisimIzinSonucu.IMPLICIT_IZIN: 'IMPLICIT_IZIN',
  DegisimIzinSonucu.KABUL_IZIN: 'KABUL_IZIN',
  DegisimIzinSonucu.unknownDefaultOpenApi: 'unknown_default_open_api',
};
