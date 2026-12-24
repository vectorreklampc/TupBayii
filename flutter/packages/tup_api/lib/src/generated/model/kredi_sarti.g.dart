// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'kredi_sarti.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

KrediSarti _$KrediSartiFromJson(Map<String, dynamic> json) =>
    $checkedCreate('KrediSarti', json, ($checkedConvert) {
      $checkKeys(
        json,
        requiredKeys: const ['musteriId', 'krediLimiti', 'vadeGunu'],
      );
      final val = KrediSarti(
        musteriId: $checkedConvert('musteriId', (v) => v as String),
        krediLimiti: $checkedConvert(
          'krediLimiti',
          (v) =>
              v == null ? null : ParaTutari.fromJson(v as Map<String, dynamic>),
        ),
        vadeGunu: $checkedConvert('vadeGunu', (v) => (v as num?)?.toInt()),
      );
      return val;
    });

Map<String, dynamic> _$KrediSartiToJson(KrediSarti instance) =>
    <String, dynamic>{
      'musteriId': instance.musteriId,
      'krediLimiti': instance.krediLimiti?.toJson(),
      'vadeGunu': instance.vadeGunu,
    };
