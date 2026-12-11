// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'mevcut_operator_oturumu.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

MevcutOperatorOturumu _$MevcutOperatorOturumuFromJson(
  Map<String, dynamic> json,
) => $checkedCreate('MevcutOperatorOturumu', json, ($checkedConvert) {
  $checkKeys(
    json,
    requiredKeys: const ['oturumId', 'operatorId', 'sonaErmeZamaniUtc'],
  );
  final val = MevcutOperatorOturumu(
    oturumId: $checkedConvert('oturumId', (v) => v as String),
    operatorId: $checkedConvert('operatorId', (v) => v as String),
    sonaErmeZamaniUtc: $checkedConvert(
      'sonaErmeZamaniUtc',
      (v) => DateTime.parse(v as String),
    ),
  );
  return val;
});

Map<String, dynamic> _$MevcutOperatorOturumuToJson(
  MevcutOperatorOturumu instance,
) => <String, dynamic>{
  'oturumId': instance.oturumId,
  'operatorId': instance.operatorId,
  'sonaErmeZamaniUtc': instance.sonaErmeZamaniUtc.toIso8601String(),
};
