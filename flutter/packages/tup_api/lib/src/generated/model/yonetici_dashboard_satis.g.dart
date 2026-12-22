// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'yonetici_dashboard_satis.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

YoneticiDashboardSatis _$YoneticiDashboardSatisFromJson(
  Map<String, dynamic> json,
) => $checkedCreate('YoneticiDashboardSatis', json, ($checkedConvert) {
  $checkKeys(
    json,
    requiredKeys: const [
      'tamamlananAdet',
      'tamamlananTutar',
      'iptalAdet',
      'uretilmeZamani',
    ],
  );
  final val = YoneticiDashboardSatis(
    tamamlananAdet: $checkedConvert(
      'tamamlananAdet',
      (v) => (v as num).toInt(),
    ),
    tamamlananTutar: $checkedConvert(
      'tamamlananTutar',
      (v) => ParaTutari.fromJson(v as Map<String, dynamic>),
    ),
    iptalAdet: $checkedConvert('iptalAdet', (v) => (v as num).toInt()),
    uretilmeZamani: $checkedConvert(
      'uretilmeZamani',
      (v) => DateTime.parse(v as String),
    ),
  );
  return val;
});

Map<String, dynamic> _$YoneticiDashboardSatisToJson(
  YoneticiDashboardSatis instance,
) => <String, dynamic>{
  'tamamlananAdet': instance.tamamlananAdet,
  'tamamlananTutar': instance.tamamlananTutar.toJson(),
  'iptalAdet': instance.iptalAdet,
  'uretilmeZamani': instance.uretilmeZamani.toIso8601String(),
};
