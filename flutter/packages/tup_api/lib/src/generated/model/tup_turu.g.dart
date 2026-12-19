// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'tup_turu.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

TupTuru _$TupTuruFromJson(Map<String, dynamic> json) =>
    $checkedCreate('TupTuru', json, ($checkedConvert) {
      $checkKeys(
        json,
        requiredKeys: const ['tupTuruId', 'ad', 'marka', 'kapasiteKg'],
      );
      final val = TupTuru(
        tupTuruId: $checkedConvert('tupTuruId', (v) => v as String),
        ad: $checkedConvert('ad', (v) => v as String),
        marka: $checkedConvert('marka', (v) => v as String),
        kapasiteKg: $checkedConvert('kapasiteKg', (v) => v as num),
      );
      return val;
    });

Map<String, dynamic> _$TupTuruToJson(TupTuru instance) => <String, dynamic>{
  'tupTuruId': instance.tupTuruId,
  'ad': instance.ad,
  'marka': instance.marka,
  'kapasiteKg': instance.kapasiteKg,
};
