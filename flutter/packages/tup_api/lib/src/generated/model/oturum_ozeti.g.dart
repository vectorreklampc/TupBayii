// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'oturum_ozeti.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

OturumOzeti _$OturumOzetiFromJson(Map<String, dynamic> json) =>
    $checkedCreate('OturumOzeti', json, ($checkedConvert) {
      $checkKeys(
        json,
        requiredKeys: const [
          'oturumId',
          'baslangicZamaniUtc',
          'sonaErmeZamaniUtc',
          'mevcutMu',
        ],
      );
      final val = OturumOzeti(
        oturumId: $checkedConvert('oturumId', (v) => v as String),
        baslangicZamaniUtc: $checkedConvert(
          'baslangicZamaniUtc',
          (v) => DateTime.parse(v as String),
        ),
        sonaErmeZamaniUtc: $checkedConvert(
          'sonaErmeZamaniUtc',
          (v) => DateTime.parse(v as String),
        ),
        mevcutMu: $checkedConvert('mevcutMu', (v) => v as bool),
      );
      return val;
    });

Map<String, dynamic> _$OturumOzetiToJson(OturumOzeti instance) =>
    <String, dynamic>{
      'oturumId': instance.oturumId,
      'baslangicZamaniUtc': instance.baslangicZamaniUtc.toIso8601String(),
      'sonaErmeZamaniUtc': instance.sonaErmeZamaniUtc.toIso8601String(),
      'mevcutMu': instance.mevcutMu,
    };
