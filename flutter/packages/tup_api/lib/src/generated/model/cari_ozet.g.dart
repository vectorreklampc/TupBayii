// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'cari_ozet.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

CariOzet _$CariOzetFromJson(Map<String, dynamic> json) =>
    $checkedCreate('CariOzet', json, ($checkedConvert) {
      $checkKeys(
        json,
        requiredKeys: const ['musteriId', 'acikBakiye', 'krediDurumu'],
      );
      final val = CariOzet(
        musteriId: $checkedConvert('musteriId', (v) => v as String),
        acikBakiye: $checkedConvert(
          'acikBakiye',
          (v) => ParaTutari.fromJson(v as Map<String, dynamic>),
        ),
        krediLimiti: $checkedConvert(
          'krediLimiti',
          (v) =>
              v == null ? null : ParaTutari.fromJson(v as Map<String, dynamic>),
        ),
        vadeGunu: $checkedConvert('vadeGunu', (v) => (v as num?)?.toInt()),
        krediDurumu: $checkedConvert(
          'krediDurumu',
          (v) => $enumDecode(
            _$KrediDurumuEnumMap,
            v,
            unknownValue: KrediDurumu.unknownDefaultOpenApi,
          ),
        ),
      );
      return val;
    });

Map<String, dynamic> _$CariOzetToJson(CariOzet instance) => <String, dynamic>{
  'musteriId': instance.musteriId,
  'acikBakiye': instance.acikBakiye.toJson(),
  'krediLimiti': ?instance.krediLimiti?.toJson(),
  'vadeGunu': ?instance.vadeGunu,
  'krediDurumu': _$KrediDurumuEnumMap[instance.krediDurumu]!,
};

const _$KrediDurumuEnumMap = {
  KrediDurumu.LIMIT_TANIMLI_DEGIL: 'LIMIT_TANIMLI_DEGIL',
  KrediDurumu.LIMIT_DAHILINDE: 'LIMIT_DAHILINDE',
  KrediDurumu.LIMIT_ASIMINDA: 'LIMIT_ASIMINDA',
  KrediDurumu.unknownDefaultOpenApi: 'unknown_default_open_api',
};
