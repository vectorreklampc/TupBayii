// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'cari_acik_borc_kirilimi.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

CariAcikBorcKirilimi _$CariAcikBorcKirilimiFromJson(
  Map<String, dynamic> json,
) => $checkedCreate('CariAcikBorcKirilimi', json, ($checkedConvert) {
  $checkKeys(
    json,
    requiredKeys: const [
      'vadesiz',
      'vadesiGelmemis',
      'gecikme1Ve30',
      'gecikme31Ve60',
      'gecikme61Ve90',
      'gecikme90Uzeri',
    ],
  );
  final val = CariAcikBorcKirilimi(
    vadesiz: $checkedConvert(
      'vadesiz',
      (v) => ParaTutari.fromJson(v as Map<String, dynamic>),
    ),
    vadesiGelmemis: $checkedConvert(
      'vadesiGelmemis',
      (v) => ParaTutari.fromJson(v as Map<String, dynamic>),
    ),
    gecikme1Ve30: $checkedConvert(
      'gecikme1Ve30',
      (v) => ParaTutari.fromJson(v as Map<String, dynamic>),
    ),
    gecikme31Ve60: $checkedConvert(
      'gecikme31Ve60',
      (v) => ParaTutari.fromJson(v as Map<String, dynamic>),
    ),
    gecikme61Ve90: $checkedConvert(
      'gecikme61Ve90',
      (v) => ParaTutari.fromJson(v as Map<String, dynamic>),
    ),
    gecikme90Uzeri: $checkedConvert(
      'gecikme90Uzeri',
      (v) => ParaTutari.fromJson(v as Map<String, dynamic>),
    ),
  );
  return val;
});

Map<String, dynamic> _$CariAcikBorcKirilimiToJson(
  CariAcikBorcKirilimi instance,
) => <String, dynamic>{
  'vadesiz': instance.vadesiz.toJson(),
  'vadesiGelmemis': instance.vadesiGelmemis.toJson(),
  'gecikme1Ve30': instance.gecikme1Ve30.toJson(),
  'gecikme31Ve60': instance.gecikme31Ve60.toJson(),
  'gecikme61Ve90': instance.gecikme61Ve90.toJson(),
  'gecikme90Uzeri': instance.gecikme90Uzeri.toJson(),
};
