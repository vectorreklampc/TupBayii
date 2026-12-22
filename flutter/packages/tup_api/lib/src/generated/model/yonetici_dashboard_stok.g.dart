// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'yonetici_dashboard_stok.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

YoneticiDashboardStok _$YoneticiDashboardStokFromJson(
  Map<String, dynamic> json,
) => $checkedCreate('YoneticiDashboardStok', json, ($checkedConvert) {
  $checkKeys(
    json,
    requiredKeys: const ['doluAdet', 'bosAdet', 'uretilmeZamani'],
  );
  final val = YoneticiDashboardStok(
    doluAdet: $checkedConvert('doluAdet', (v) => (v as num).toInt()),
    bosAdet: $checkedConvert('bosAdet', (v) => (v as num).toInt()),
    uretilmeZamani: $checkedConvert(
      'uretilmeZamani',
      (v) => DateTime.parse(v as String),
    ),
  );
  return val;
});

Map<String, dynamic> _$YoneticiDashboardStokToJson(
  YoneticiDashboardStok instance,
) => <String, dynamic>{
  'doluAdet': instance.doluAdet,
  'bosAdet': instance.bosAdet,
  'uretilmeZamani': instance.uretilmeZamani.toIso8601String(),
};
