// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'satis_odeme_istegi.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

SatisOdemeIstegi _$SatisOdemeIstegiFromJson(Map<String, dynamic> json) =>
    $checkedCreate('SatisOdemeIstegi', json, ($checkedConvert) {
      $checkKeys(json, requiredKeys: const ['odemeTuru', 'tutar']);
      final val = SatisOdemeIstegi(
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

Map<String, dynamic> _$SatisOdemeIstegiToJson(SatisOdemeIstegi instance) =>
    <String, dynamic>{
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
