// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'kredi_sarti_istegi.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

KrediSartiIstegi _$KrediSartiIstegiFromJson(Map<String, dynamic> json) =>
    $checkedCreate('KrediSartiIstegi', json, ($checkedConvert) {
      $checkKeys(json, requiredKeys: const ['krediLimiti', 'vadeGunu']);
      final val = KrediSartiIstegi(
        krediLimiti: $checkedConvert(
          'krediLimiti',
          (v) =>
              v == null ? null : ParaTutari.fromJson(v as Map<String, dynamic>),
        ),
        vadeGunu: $checkedConvert('vadeGunu', (v) => (v as num?)?.toInt()),
      );
      return val;
    });

Map<String, dynamic> _$KrediSartiIstegiToJson(KrediSartiIstegi instance) =>
    <String, dynamic>{
      'krediLimiti': instance.krediLimiti?.toJson(),
      'vadeGunu': instance.vadeGunu,
    };
