// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'yonetici_dashboard_teslimat.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

YoneticiDashboardTeslimat _$YoneticiDashboardTeslimatFromJson(
  Map<String, dynamic> json,
) => $checkedCreate('YoneticiDashboardTeslimat', json, ($checkedConvert) {
  $checkKeys(
    json,
    requiredKeys: const [
      'bekleyenAdet',
      'yuklenenAdet',
      'yoldaAdet',
      'teslimEdilenAdet',
      'basarisizAdet',
      'uretilmeZamani',
    ],
  );
  final val = YoneticiDashboardTeslimat(
    bekleyenAdet: $checkedConvert('bekleyenAdet', (v) => (v as num).toInt()),
    yuklenenAdet: $checkedConvert('yuklenenAdet', (v) => (v as num).toInt()),
    yoldaAdet: $checkedConvert('yoldaAdet', (v) => (v as num).toInt()),
    teslimEdilenAdet: $checkedConvert(
      'teslimEdilenAdet',
      (v) => (v as num).toInt(),
    ),
    basarisizAdet: $checkedConvert('basarisizAdet', (v) => (v as num).toInt()),
    uretilmeZamani: $checkedConvert(
      'uretilmeZamani',
      (v) => DateTime.parse(v as String),
    ),
  );
  return val;
});

Map<String, dynamic> _$YoneticiDashboardTeslimatToJson(
  YoneticiDashboardTeslimat instance,
) => <String, dynamic>{
  'bekleyenAdet': instance.bekleyenAdet,
  'yuklenenAdet': instance.yuklenenAdet,
  'yoldaAdet': instance.yoldaAdet,
  'teslimEdilenAdet': instance.teslimEdilenAdet,
  'basarisizAdet': instance.basarisizAdet,
  'uretilmeZamani': instance.uretilmeZamani.toIso8601String(),
};
