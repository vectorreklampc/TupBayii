// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'yonetici_dashboard.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

YoneticiDashboard _$YoneticiDashboardFromJson(Map<String, dynamic> json) =>
    $checkedCreate('YoneticiDashboard', json, ($checkedConvert) {
      $checkKeys(
        json,
        requiredKeys: const [
          'uretilmeZamani',
          'gun',
          'satis',
          'stok',
          'finans',
          'teslimat',
        ],
      );
      final val = YoneticiDashboard(
        uretilmeZamani: $checkedConvert(
          'uretilmeZamani',
          (v) => DateTime.parse(v as String),
        ),
        gun: $checkedConvert('gun', (v) => DateTime.parse(v as String)),
        satis: $checkedConvert(
          'satis',
          (v) => YoneticiDashboardSatis.fromJson(v as Map<String, dynamic>),
        ),
        stok: $checkedConvert(
          'stok',
          (v) => YoneticiDashboardStok.fromJson(v as Map<String, dynamic>),
        ),
        finans: $checkedConvert(
          'finans',
          (v) => YoneticiDashboardFinans.fromJson(v as Map<String, dynamic>),
        ),
        teslimat: $checkedConvert(
          'teslimat',
          (v) => YoneticiDashboardTeslimat.fromJson(v as Map<String, dynamic>),
        ),
      );
      return val;
    });

Map<String, dynamic> _$YoneticiDashboardToJson(YoneticiDashboard instance) =>
    <String, dynamic>{
      'uretilmeZamani': instance.uretilmeZamani.toIso8601String(),
      'gun': instance.gun.toIso8601String(),
      'satis': instance.satis.toJson(),
      'stok': instance.stok.toJson(),
      'finans': instance.finans.toJson(),
      'teslimat': instance.teslimat.toJson(),
    };
