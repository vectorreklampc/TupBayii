// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'kurye_dispatch_satiri.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

KuryeDispatchSatiri _$KuryeDispatchSatiriFromJson(Map<String, dynamic> json) =>
    $checkedCreate('KuryeDispatchSatiri', json, ($checkedConvert) {
      $checkKeys(
        json,
        requiredKeys: const [
          'kuryeId',
          'atanmisAdet',
          'tamamlananAdet',
          'iptalAdet',
          'basarisizAdet',
          'basarisizDenemeAdet',
        ],
      );
      final val = KuryeDispatchSatiri(
        kuryeId: $checkedConvert('kuryeId', (v) => v as String),
        atanmisAdet: $checkedConvert('atanmisAdet', (v) => (v as num).toInt()),
        tamamlananAdet: $checkedConvert(
          'tamamlananAdet',
          (v) => (v as num).toInt(),
        ),
        iptalAdet: $checkedConvert('iptalAdet', (v) => (v as num).toInt()),
        basarisizAdet: $checkedConvert(
          'basarisizAdet',
          (v) => (v as num).toInt(),
        ),
        basarisizDenemeAdet: $checkedConvert(
          'basarisizDenemeAdet',
          (v) => (v as num).toInt(),
        ),
      );
      return val;
    });

Map<String, dynamic> _$KuryeDispatchSatiriToJson(
  KuryeDispatchSatiri instance,
) => <String, dynamic>{
  'kuryeId': instance.kuryeId,
  'atanmisAdet': instance.atanmisAdet,
  'tamamlananAdet': instance.tamamlananAdet,
  'iptalAdet': instance.iptalAdet,
  'basarisizAdet': instance.basarisizAdet,
  'basarisizDenemeAdet': instance.basarisizDenemeAdet,
};
