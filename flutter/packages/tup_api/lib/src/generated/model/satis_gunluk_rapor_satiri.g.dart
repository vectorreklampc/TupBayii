// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'satis_gunluk_rapor_satiri.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

SatisGunlukRaporSatiri _$SatisGunlukRaporSatiriFromJson(
  Map<String, dynamic> json,
) => $checkedCreate('SatisGunlukRaporSatiri', json, ($checkedConvert) {
  $checkKeys(
    json,
    requiredKeys: const [
      'isGunu',
      'tamamlananAdet',
      'tamamlananTutar',
      'nakitTutar',
      'kartTutar',
      'bankaTutar',
      'cariTutar',
      'iptalAdet',
      'iptalTutar',
      'tersAdet',
      'tersTutar',
    ],
  );
  final val = SatisGunlukRaporSatiri(
    isGunu: $checkedConvert('isGunu', (v) => DateTime.parse(v as String)),
    tamamlananAdet: $checkedConvert(
      'tamamlananAdet',
      (v) => (v as num).toInt(),
    ),
    tamamlananTutar: $checkedConvert(
      'tamamlananTutar',
      (v) => ParaTutari.fromJson(v as Map<String, dynamic>),
    ),
    nakitTutar: $checkedConvert(
      'nakitTutar',
      (v) => ParaTutari.fromJson(v as Map<String, dynamic>),
    ),
    kartTutar: $checkedConvert(
      'kartTutar',
      (v) => ParaTutari.fromJson(v as Map<String, dynamic>),
    ),
    bankaTutar: $checkedConvert(
      'bankaTutar',
      (v) => ParaTutari.fromJson(v as Map<String, dynamic>),
    ),
    cariTutar: $checkedConvert(
      'cariTutar',
      (v) => ParaTutari.fromJson(v as Map<String, dynamic>),
    ),
    iptalAdet: $checkedConvert('iptalAdet', (v) => (v as num).toInt()),
    iptalTutar: $checkedConvert(
      'iptalTutar',
      (v) => ParaTutari.fromJson(v as Map<String, dynamic>),
    ),
    tersAdet: $checkedConvert('tersAdet', (v) => (v as num).toInt()),
    tersTutar: $checkedConvert(
      'tersTutar',
      (v) => ParaTutari.fromJson(v as Map<String, dynamic>),
    ),
  );
  return val;
});

Map<String, dynamic> _$SatisGunlukRaporSatiriToJson(
  SatisGunlukRaporSatiri instance,
) => <String, dynamic>{
  'isGunu': instance.isGunu.toIso8601String(),
  'tamamlananAdet': instance.tamamlananAdet,
  'tamamlananTutar': instance.tamamlananTutar.toJson(),
  'nakitTutar': instance.nakitTutar.toJson(),
  'kartTutar': instance.kartTutar.toJson(),
  'bankaTutar': instance.bankaTutar.toJson(),
  'cariTutar': instance.cariTutar.toJson(),
  'iptalAdet': instance.iptalAdet,
  'iptalTutar': instance.iptalTutar.toJson(),
  'tersAdet': instance.tersAdet,
  'tersTutar': instance.tersTutar.toJson(),
};
