// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'emanet_rapor_satiri.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

EmanetRaporSatiri _$EmanetRaporSatiriFromJson(Map<String, dynamic> json) =>
    $checkedCreate('EmanetRaporSatiri', json, ($checkedConvert) {
      $checkKeys(
        json,
        requiredKeys: const [
          'musteriId',
          'tupTuruId',
          'emanetAdet',
          'depozitoBirimTutari',
          'depozitoToplam',
        ],
      );
      final val = EmanetRaporSatiri(
        musteriId: $checkedConvert('musteriId', (v) => v as String),
        tupTuruId: $checkedConvert('tupTuruId', (v) => v as String),
        emanetAdet: $checkedConvert('emanetAdet', (v) => (v as num).toInt()),
        depozitoBirimTutari: $checkedConvert(
          'depozitoBirimTutari',
          (v) => ParaTutari.fromJson(v as Map<String, dynamic>),
        ),
        depozitoToplam: $checkedConvert(
          'depozitoToplam',
          (v) => ParaTutari.fromJson(v as Map<String, dynamic>),
        ),
      );
      return val;
    });

Map<String, dynamic> _$EmanetRaporSatiriToJson(EmanetRaporSatiri instance) =>
    <String, dynamic>{
      'musteriId': instance.musteriId,
      'tupTuruId': instance.tupTuruId,
      'emanetAdet': instance.emanetAdet,
      'depozitoBirimTutari': instance.depozitoBirimTutari.toJson(),
      'depozitoToplam': instance.depozitoToplam.toJson(),
    };
