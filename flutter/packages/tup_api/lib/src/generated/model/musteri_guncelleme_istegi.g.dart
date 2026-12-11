// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'musteri_guncelleme_istegi.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

MusteriGuncellemeIstegi _$MusteriGuncellemeIstegiFromJson(
  Map<String, dynamic> json,
) => $checkedCreate('MusteriGuncellemeIstegi', json, ($checkedConvert) {
  $checkKeys(json, requiredKeys: const ['version']);
  final val = MusteriGuncellemeIstegi(
    version: $checkedConvert('version', (v) => (v as num).toInt()),
    turu: $checkedConvert(
      'turu',
      (v) => $enumDecodeNullable(
        _$MusteriTuruEnumMap,
        v,
        unknownValue: MusteriTuru.unknownDefaultOpenApi,
      ),
    ),
    ad: $checkedConvert('ad', (v) => v as String?),
    telefon: $checkedConvert('telefon', (v) => v as String?),
    vergiNumarasi: $checkedConvert('vergiNumarasi', (v) => v as String?),
  );
  return val;
});

Map<String, dynamic> _$MusteriGuncellemeIstegiToJson(
  MusteriGuncellemeIstegi instance,
) => <String, dynamic>{
  'version': instance.version,
  'turu': ?_$MusteriTuruEnumMap[instance.turu],
  'ad': ?instance.ad,
  'telefon': ?instance.telefon,
  'vergiNumarasi': ?instance.vergiNumarasi,
};

const _$MusteriTuruEnumMap = {
  MusteriTuru.BIREYSEL: 'BIREYSEL',
  MusteriTuru.TICARI: 'TICARI',
  MusteriTuru.unknownDefaultOpenApi: 'unknown_default_open_api',
};
