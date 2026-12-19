// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'satis_odeme_sonucu.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

SatisOdemeSonucu _$SatisOdemeSonucuFromJson(Map<String, dynamic> json) =>
    $checkedCreate('SatisOdemeSonucu', json, ($checkedConvert) {
      $checkKeys(json, requiredKeys: const ['sira', 'odemeTuru', 'tutar']);
      final val = SatisOdemeSonucu(
        sira: $checkedConvert('sira', (v) => (v as num).toInt()),
        odemeTuru: $checkedConvert(
          'odemeTuru',
          (v) => $enumDecode(
            _$SatisOdemeTuruEnumMap,
            v,
            unknownValue: SatisOdemeTuru.unknownDefaultOpenApi,
          ),
        ),
        tutar: $checkedConvert(
          'tutar',
          (v) => ParaTutari.fromJson(v as Map<String, dynamic>),
        ),
      );
      return val;
    });

Map<String, dynamic> _$SatisOdemeSonucuToJson(SatisOdemeSonucu instance) =>
    <String, dynamic>{
      'sira': instance.sira,
      'odemeTuru': _$SatisOdemeTuruEnumMap[instance.odemeTuru]!,
      'tutar': instance.tutar.toJson(),
    };

const _$SatisOdemeTuruEnumMap = {
  SatisOdemeTuru.NAKIT: 'NAKIT',
  SatisOdemeTuru.KART: 'KART',
  SatisOdemeTuru.BANKA: 'BANKA',
  SatisOdemeTuru.CARI: 'CARI',
  SatisOdemeTuru.unknownDefaultOpenApi: 'unknown_default_open_api',
};
