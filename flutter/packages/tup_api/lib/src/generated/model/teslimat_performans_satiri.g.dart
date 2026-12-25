// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'teslimat_performans_satiri.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

TeslimatPerformansSatiri _$TeslimatPerformansSatiriFromJson(
  Map<String, dynamic> json,
) => $checkedCreate('TeslimatPerformansSatiri', json, ($checkedConvert) {
  $checkKeys(
    json,
    requiredKeys: const [
      'isGunu',
      'teslimEdilenAdet',
      'basarisizAdet',
      'kanitliTeslimatAdet',
      'alinanBosToplam',
    ],
  );
  final val = TeslimatPerformansSatiri(
    isGunu: $checkedConvert('isGunu', (v) => DateTime.parse(v as String)),
    teslimEdilenAdet: $checkedConvert(
      'teslimEdilenAdet',
      (v) => (v as num).toInt(),
    ),
    basarisizAdet: $checkedConvert('basarisizAdet', (v) => (v as num).toInt()),
    kanitliTeslimatAdet: $checkedConvert(
      'kanitliTeslimatAdet',
      (v) => (v as num).toInt(),
    ),
    alinanBosToplam: $checkedConvert(
      'alinanBosToplam',
      (v) => (v as num).toInt(),
    ),
  );
  return val;
});

Map<String, dynamic> _$TeslimatPerformansSatiriToJson(
  TeslimatPerformansSatiri instance,
) => <String, dynamic>{
  'isGunu': instance.isGunu.toIso8601String(),
  'teslimEdilenAdet': instance.teslimEdilenAdet,
  'basarisizAdet': instance.basarisizAdet,
  'kanitliTeslimatAdet': instance.kanitliTeslimatAdet,
  'alinanBosToplam': instance.alinanBosToplam,
};
