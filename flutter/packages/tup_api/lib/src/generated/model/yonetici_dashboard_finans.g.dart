// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'yonetici_dashboard_finans.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

YoneticiDashboardFinans _$YoneticiDashboardFinansFromJson(
  Map<String, dynamic> json,
) => $checkedCreate('YoneticiDashboardFinans', json, ($checkedConvert) {
  $checkKeys(
    json,
    requiredKeys: const [
      'sonIsGunu',
      'nakitGiris',
      'nakitCikis',
      'kartToplam',
      'bankaToplam',
      'kasaGunSatirSayisi',
      'cariNetBakiye',
      'cariMusteriSayisi',
      'uretilmeZamani',
    ],
  );
  final val = YoneticiDashboardFinans(
    sonIsGunu: $checkedConvert(
      'sonIsGunu',
      (v) => v == null ? null : DateTime.parse(v as String),
    ),
    nakitGiris: $checkedConvert(
      'nakitGiris',
      (v) => ParaTutari.fromJson(v as Map<String, dynamic>),
    ),
    nakitCikis: $checkedConvert(
      'nakitCikis',
      (v) => ParaTutari.fromJson(v as Map<String, dynamic>),
    ),
    kartToplam: $checkedConvert(
      'kartToplam',
      (v) => ParaTutari.fromJson(v as Map<String, dynamic>),
    ),
    bankaToplam: $checkedConvert(
      'bankaToplam',
      (v) => ParaTutari.fromJson(v as Map<String, dynamic>),
    ),
    kasaGunSatirSayisi: $checkedConvert(
      'kasaGunSatirSayisi',
      (v) => (v as num).toInt(),
    ),
    cariNetBakiye: $checkedConvert(
      'cariNetBakiye',
      (v) => ParaTutari.fromJson(v as Map<String, dynamic>),
    ),
    cariMusteriSayisi: $checkedConvert(
      'cariMusteriSayisi',
      (v) => (v as num).toInt(),
    ),
    uretilmeZamani: $checkedConvert(
      'uretilmeZamani',
      (v) => DateTime.parse(v as String),
    ),
    kaynakVersiyon: $checkedConvert(
      'kaynakVersiyon',
      (v) => v == null ? null : DateTime.parse(v as String),
    ),
  );
  return val;
});

Map<String, dynamic> _$YoneticiDashboardFinansToJson(
  YoneticiDashboardFinans instance,
) => <String, dynamic>{
  'sonIsGunu': instance.sonIsGunu?.toIso8601String(),
  'nakitGiris': instance.nakitGiris.toJson(),
  'nakitCikis': instance.nakitCikis.toJson(),
  'kartToplam': instance.kartToplam.toJson(),
  'bankaToplam': instance.bankaToplam.toJson(),
  'kasaGunSatirSayisi': instance.kasaGunSatirSayisi,
  'cariNetBakiye': instance.cariNetBakiye.toJson(),
  'cariMusteriSayisi': instance.cariMusteriSayisi,
  'uretilmeZamani': instance.uretilmeZamani.toIso8601String(),
  'kaynakVersiyon': ?instance.kaynakVersiyon?.toIso8601String(),
};
