// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'mevcut_oturum.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

MevcutOturum _$MevcutOturumFromJson(Map<String, dynamic> json) =>
    $checkedCreate('MevcutOturum', json, ($checkedConvert) {
      $checkKeys(
        json,
        requiredKeys: const ['oturumId', 'kullaniciId', 'sonaErmeZamaniUtc'],
      );
      final val = MevcutOturum(
        oturumId: $checkedConvert('oturumId', (v) => v as String),
        kullaniciId: $checkedConvert('kullaniciId', (v) => v as String),
        sonaErmeZamaniUtc: $checkedConvert(
          'sonaErmeZamaniUtc',
          (v) => DateTime.parse(v as String),
        ),
      );
      return val;
    });

Map<String, dynamic> _$MevcutOturumToJson(MevcutOturum instance) =>
    <String, dynamic>{
      'oturumId': instance.oturumId,
      'kullaniciId': instance.kullaniciId,
      'sonaErmeZamaniUtc': instance.sonaErmeZamaniUtc.toIso8601String(),
    };
