// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'satis_gunluk_rapor.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

SatisGunlukRapor _$SatisGunlukRaporFromJson(Map<String, dynamic> json) =>
    $checkedCreate('SatisGunlukRapor', json, ($checkedConvert) {
      $checkKeys(
        json,
        requiredKeys: const [
          'uretilmeZamani',
          'kaynakVersiyon',
          'baslangic',
          'bitis',
          'satirlar',
        ],
      );
      final val = SatisGunlukRapor(
        uretilmeZamani: $checkedConvert(
          'uretilmeZamani',
          (v) => DateTime.parse(v as String),
        ),
        kaynakVersiyon: $checkedConvert(
          'kaynakVersiyon',
          (v) => DateTime.parse(v as String),
        ),
        baslangic: $checkedConvert(
          'baslangic',
          (v) => DateTime.parse(v as String),
        ),
        bitis: $checkedConvert('bitis', (v) => DateTime.parse(v as String)),
        satirlar: $checkedConvert(
          'satirlar',
          (v) => (v as List<dynamic>)
              .map(
                (e) =>
                    SatisGunlukRaporSatiri.fromJson(e as Map<String, dynamic>),
              )
              .toList(),
        ),
      );
      return val;
    });

Map<String, dynamic> _$SatisGunlukRaporToJson(SatisGunlukRapor instance) =>
    <String, dynamic>{
      'uretilmeZamani': instance.uretilmeZamani.toIso8601String(),
      'kaynakVersiyon': instance.kaynakVersiyon.toIso8601String(),
      'baslangic': instance.baslangic.toIso8601String(),
      'bitis': instance.bitis.toIso8601String(),
      'satirlar': instance.satirlar.map((e) => e.toJson()).toList(),
    };
