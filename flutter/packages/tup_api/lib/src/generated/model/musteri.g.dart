// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'musteri.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

Musteri _$MusteriFromJson(Map<String, dynamic> json) =>
    $checkedCreate('Musteri', json, ($checkedConvert) {
      $checkKeys(
        json,
        requiredKeys: const [
          'musteriId',
          'turu',
          'ad',
          'telefon',
          'aktifMi',
          'version',
        ],
      );
      final val = Musteri(
        musteriId: $checkedConvert('musteriId', (v) => v as String),
        turu: $checkedConvert(
          'turu',
          (v) => $enumDecode(
            _$MusteriTuruEnumMap,
            v,
            unknownValue: MusteriTuru.unknownDefaultOpenApi,
          ),
        ),
        ad: $checkedConvert('ad', (v) => v as String),
        telefon: $checkedConvert('telefon', (v) => v as String),
        vergiNumarasi: $checkedConvert('vergiNumarasi', (v) => v as String?),
        aktifMi: $checkedConvert('aktifMi', (v) => v as bool),
        version: $checkedConvert('version', (v) => (v as num).toInt()),
      );
      return val;
    });

Map<String, dynamic> _$MusteriToJson(Musteri instance) => <String, dynamic>{
  'musteriId': instance.musteriId,
  'turu': _$MusteriTuruEnumMap[instance.turu]!,
  'ad': instance.ad,
  'telefon': instance.telefon,
  'vergiNumarasi': ?instance.vergiNumarasi,
  'aktifMi': instance.aktifMi,
  'version': instance.version,
};

const _$MusteriTuruEnumMap = {
  MusteriTuru.BIREYSEL: 'BIREYSEL',
  MusteriTuru.TICARI: 'TICARI',
  MusteriTuru.unknownDefaultOpenApi: 'unknown_default_open_api',
};
