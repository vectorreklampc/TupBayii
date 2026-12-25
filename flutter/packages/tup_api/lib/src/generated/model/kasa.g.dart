// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'kasa.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

Kasa _$KasaFromJson(Map<String, dynamic> json) => $checkedCreate('Kasa', json, (
  $checkedConvert,
) {
  $checkKeys(json, requiredKeys: const ['kasaId', 'ad', 'subeId', 'subeAdi']);
  final val = Kasa(
    kasaId: $checkedConvert('kasaId', (v) => v as String),
    ad: $checkedConvert('ad', (v) => v as String),
    subeId: $checkedConvert('subeId', (v) => v as String),
    subeAdi: $checkedConvert('subeAdi', (v) => v as String),
  );
  return val;
});

Map<String, dynamic> _$KasaToJson(Kasa instance) => <String, dynamic>{
  'kasaId': instance.kasaId,
  'ad': instance.ad,
  'subeId': instance.subeId,
  'subeAdi': instance.subeAdi,
};
