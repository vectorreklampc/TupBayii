// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'arac_dispatch_satiri.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

AracDispatchSatiri _$AracDispatchSatiriFromJson(Map<String, dynamic> json) =>
    $checkedCreate('AracDispatchSatiri', json, ($checkedConvert) {
      $checkKeys(
        json,
        requiredKeys: const [
          'aracId',
          'plaka',
          'kapasiteKg',
          'aktifMi',
          'aktifGorevAdedi',
          'aktifGerekliKapasiteKg',
        ],
      );
      final val = AracDispatchSatiri(
        aracId: $checkedConvert('aracId', (v) => v as String),
        plaka: $checkedConvert('plaka', (v) => v as String),
        kapasiteKg: $checkedConvert('kapasiteKg', (v) => v as num),
        aktifMi: $checkedConvert('aktifMi', (v) => v as bool),
        aktifGorevAdedi: $checkedConvert(
          'aktifGorevAdedi',
          (v) => (v as num).toInt(),
        ),
        aktifGerekliKapasiteKg: $checkedConvert(
          'aktifGerekliKapasiteKg',
          (v) => v as num,
        ),
      );
      return val;
    });

Map<String, dynamic> _$AracDispatchSatiriToJson(AracDispatchSatiri instance) =>
    <String, dynamic>{
      'aracId': instance.aracId,
      'plaka': instance.plaka,
      'kapasiteKg': instance.kapasiteKg,
      'aktifMi': instance.aktifMi,
      'aktifGorevAdedi': instance.aktifGorevAdedi,
      'aktifGerekliKapasiteKg': instance.aktifGerekliKapasiteKg,
    };
