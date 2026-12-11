// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'adres_olusturma_istegi.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

AdresOlusturmaIstegi _$AdresOlusturmaIstegiFromJson(
  Map<String, dynamic> json,
) => $checkedCreate('AdresOlusturmaIstegi', json, ($checkedConvert) {
  $checkKeys(json, requiredKeys: const ['baslik', 'adresSatiri']);
  final val = AdresOlusturmaIstegi(
    baslik: $checkedConvert('baslik', (v) => v as String),
    mahalle: $checkedConvert('mahalle', (v) => v as String?),
    adresSatiri: $checkedConvert('adresSatiri', (v) => v as String),
    ilce: $checkedConvert('ilce', (v) => v as String?),
    il: $checkedConvert('il', (v) => v as String?),
    teslimatNotu: $checkedConvert('teslimatNotu', (v) => v as String?),
    birincilMi: $checkedConvert('birincilMi', (v) => v as bool?),
  );
  return val;
});

Map<String, dynamic> _$AdresOlusturmaIstegiToJson(
  AdresOlusturmaIstegi instance,
) => <String, dynamic>{
  'baslik': instance.baslik,
  'mahalle': ?instance.mahalle,
  'adresSatiri': instance.adresSatiri,
  'ilce': ?instance.ilce,
  'il': ?instance.il,
  'teslimatNotu': ?instance.teslimatNotu,
  'birincilMi': ?instance.birincilMi,
};
