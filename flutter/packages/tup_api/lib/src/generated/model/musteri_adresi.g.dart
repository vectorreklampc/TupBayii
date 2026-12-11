// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'musteri_adresi.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

MusteriAdresi _$MusteriAdresiFromJson(Map<String, dynamic> json) =>
    $checkedCreate('MusteriAdresi', json, ($checkedConvert) {
      $checkKeys(
        json,
        requiredKeys: const [
          'adresId',
          'musteriId',
          'baslik',
          'adresSatiri',
          'birincilMi',
        ],
      );
      final val = MusteriAdresi(
        adresId: $checkedConvert('adresId', (v) => v as String),
        musteriId: $checkedConvert('musteriId', (v) => v as String),
        baslik: $checkedConvert('baslik', (v) => v as String),
        mahalle: $checkedConvert('mahalle', (v) => v as String?),
        adresSatiri: $checkedConvert('adresSatiri', (v) => v as String),
        ilce: $checkedConvert('ilce', (v) => v as String?),
        il: $checkedConvert('il', (v) => v as String?),
        teslimatNotu: $checkedConvert('teslimatNotu', (v) => v as String?),
        birincilMi: $checkedConvert('birincilMi', (v) => v as bool),
      );
      return val;
    });

Map<String, dynamic> _$MusteriAdresiToJson(MusteriAdresi instance) =>
    <String, dynamic>{
      'adresId': instance.adresId,
      'musteriId': instance.musteriId,
      'baslik': instance.baslik,
      'mahalle': ?instance.mahalle,
      'adresSatiri': instance.adresSatiri,
      'ilce': ?instance.ilce,
      'il': ?instance.il,
      'teslimatNotu': ?instance.teslimatNotu,
      'birincilMi': instance.birincilMi,
    };
