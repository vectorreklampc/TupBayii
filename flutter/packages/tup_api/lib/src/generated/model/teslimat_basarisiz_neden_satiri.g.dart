// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'teslimat_basarisiz_neden_satiri.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

TeslimatBasarisizNedenSatiri _$TeslimatBasarisizNedenSatiriFromJson(
  Map<String, dynamic> json,
) => $checkedCreate('TeslimatBasarisizNedenSatiri', json, ($checkedConvert) {
  $checkKeys(json, requiredKeys: const ['isGunu', 'nedenKodu', 'adet']);
  final val = TeslimatBasarisizNedenSatiri(
    isGunu: $checkedConvert('isGunu', (v) => DateTime.parse(v as String)),
    nedenKodu: $checkedConvert(
      'nedenKodu',
      (v) => $enumDecode(
        _$TeslimatBasarisizNedenSatiriNedenKoduEnumEnumMap,
        v,
        unknownValue:
            TeslimatBasarisizNedenSatiriNedenKoduEnum.unknownDefaultOpenApi,
      ),
    ),
    adet: $checkedConvert('adet', (v) => (v as num).toInt()),
  );
  return val;
});

Map<String, dynamic> _$TeslimatBasarisizNedenSatiriToJson(
  TeslimatBasarisizNedenSatiri instance,
) => <String, dynamic>{
  'isGunu': instance.isGunu.toIso8601String(),
  'nedenKodu':
      _$TeslimatBasarisizNedenSatiriNedenKoduEnumEnumMap[instance.nedenKodu]!,
  'adet': instance.adet,
};

const _$TeslimatBasarisizNedenSatiriNedenKoduEnumEnumMap = {
  TeslimatBasarisizNedenSatiriNedenKoduEnum.MUSTERI_YOK: 'MUSTERI_YOK',
  TeslimatBasarisizNedenSatiriNedenKoduEnum.ADRES_HATALI: 'ADRES_HATALI',
  TeslimatBasarisizNedenSatiriNedenKoduEnum.ODEME_REDDI: 'ODEME_REDDI',
  TeslimatBasarisizNedenSatiriNedenKoduEnum.DIGER: 'DIGER',
  TeslimatBasarisizNedenSatiriNedenKoduEnum.unknownDefaultOpenApi:
      'unknown_default_open_api',
};
