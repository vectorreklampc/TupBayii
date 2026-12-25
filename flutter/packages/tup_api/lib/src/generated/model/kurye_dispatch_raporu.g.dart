// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'kurye_dispatch_raporu.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

KuryeDispatchRaporu _$KuryeDispatchRaporuFromJson(
  Map<String, dynamic> json,
) => $checkedCreate('KuryeDispatchRaporu', json, ($checkedConvert) {
  $checkKeys(
    json,
    requiredKeys: const [
      'uretilmeZamani',
      'kaynakVersiyonlari',
      'bekleyenGorevAdedi',
      'kuryeler',
      'araclar',
    ],
  );
  final val = KuryeDispatchRaporu(
    uretilmeZamani: $checkedConvert(
      'uretilmeZamani',
      (v) => DateTime.parse(v as String),
    ),
    kaynakVersiyonlari: $checkedConvert(
      'kaynakVersiyonlari',
      (v) =>
          KuryeDispatchKaynakVersiyonlari.fromJson(v as Map<String, dynamic>),
    ),
    bekleyenGorevAdedi: $checkedConvert(
      'bekleyenGorevAdedi',
      (v) => (v as num).toInt(),
    ),
    kuryeler: $checkedConvert(
      'kuryeler',
      (v) => (v as List<dynamic>)
          .map((e) => KuryeDispatchSatiri.fromJson(e as Map<String, dynamic>))
          .toList(),
    ),
    araclar: $checkedConvert(
      'araclar',
      (v) => (v as List<dynamic>)
          .map((e) => AracDispatchSatiri.fromJson(e as Map<String, dynamic>))
          .toList(),
    ),
  );
  return val;
});

Map<String, dynamic> _$KuryeDispatchRaporuToJson(
  KuryeDispatchRaporu instance,
) => <String, dynamic>{
  'uretilmeZamani': instance.uretilmeZamani.toIso8601String(),
  'kaynakVersiyonlari': instance.kaynakVersiyonlari.toJson(),
  'bekleyenGorevAdedi': instance.bekleyenGorevAdedi,
  'kuryeler': instance.kuryeler.map((e) => e.toJson()).toList(),
  'araclar': instance.araclar.map((e) => e.toJson()).toList(),
};
