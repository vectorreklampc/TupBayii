// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'kurye_dispatch_kaynak_versiyonlari.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

KuryeDispatchKaynakVersiyonlari _$KuryeDispatchKaynakVersiyonlariFromJson(
  Map<String, dynamic> json,
) => $checkedCreate('KuryeDispatchKaynakVersiyonlari', json, ($checkedConvert) {
  $checkKeys(json, requiredKeys: const ['dispatch', 'filo', 'teslimat']);
  final val = KuryeDispatchKaynakVersiyonlari(
    dispatch: $checkedConvert(
      'dispatch',
      (v) => v == null ? null : DateTime.parse(v as String),
    ),
    filo: $checkedConvert(
      'filo',
      (v) => v == null ? null : DateTime.parse(v as String),
    ),
    teslimat: $checkedConvert(
      'teslimat',
      (v) => v == null ? null : DateTime.parse(v as String),
    ),
  );
  return val;
});

Map<String, dynamic> _$KuryeDispatchKaynakVersiyonlariToJson(
  KuryeDispatchKaynakVersiyonlari instance,
) => <String, dynamic>{
  'dispatch': instance.dispatch?.toIso8601String(),
  'filo': instance.filo?.toIso8601String(),
  'teslimat': instance.teslimat?.toIso8601String(),
};
