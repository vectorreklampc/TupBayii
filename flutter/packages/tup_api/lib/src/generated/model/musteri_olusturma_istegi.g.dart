// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'musteri_olusturma_istegi.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

MusteriOlusturmaIstegi _$MusteriOlusturmaIstegiFromJson(
  Map<String, dynamic> json,
) => $checkedCreate('MusteriOlusturmaIstegi', json, ($checkedConvert) {
  $checkKeys(json, requiredKeys: const ['turu', 'ad', 'telefon']);
  final val = MusteriOlusturmaIstegi(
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
  );
  return val;
});

Map<String, dynamic> _$MusteriOlusturmaIstegiToJson(
  MusteriOlusturmaIstegi instance,
) => <String, dynamic>{
  'turu': _$MusteriTuruEnumMap[instance.turu]!,
  'ad': instance.ad,
  'telefon': instance.telefon,
  'vergiNumarasi': ?instance.vergiNumarasi,
};

const _$MusteriTuruEnumMap = {
  MusteriTuru.BIREYSEL: 'BIREYSEL',
  MusteriTuru.TICARI: 'TICARI',
  MusteriTuru.unknownDefaultOpenApi: 'unknown_default_open_api',
};
