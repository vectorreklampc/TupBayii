// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'tup_arac_stok_raporu.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

TupAracStokRaporu _$TupAracStokRaporuFromJson(Map<String, dynamic> json) =>
    $checkedCreate('TupAracStokRaporu', json, ($checkedConvert) {
      $checkKeys(
        json,
        requiredKeys: const [
          'uretilmeZamani',
          'kaynakVersiyon',
          'lokasyonlar',
          'emanetler',
        ],
      );
      final val = TupAracStokRaporu(
        uretilmeZamani: $checkedConvert(
          'uretilmeZamani',
          (v) => DateTime.parse(v as String),
        ),
        kaynakVersiyon: $checkedConvert(
          'kaynakVersiyon',
          (v) => v == null ? null : DateTime.parse(v as String),
        ),
        lokasyonlar: $checkedConvert(
          'lokasyonlar',
          (v) => (v as List<dynamic>)
              .map((e) => StokRaporSatiri.fromJson(e as Map<String, dynamic>))
              .toList(),
        ),
        emanetler: $checkedConvert(
          'emanetler',
          (v) => (v as List<dynamic>)
              .map((e) => EmanetRaporSatiri.fromJson(e as Map<String, dynamic>))
              .toList(),
        ),
      );
      return val;
    });

Map<String, dynamic> _$TupAracStokRaporuToJson(TupAracStokRaporu instance) =>
    <String, dynamic>{
      'uretilmeZamani': instance.uretilmeZamani.toIso8601String(),
      'kaynakVersiyon': instance.kaynakVersiyon?.toIso8601String(),
      'lokasyonlar': instance.lokasyonlar.map((e) => e.toJson()).toList(),
      'emanetler': instance.emanetler.map((e) => e.toJson()).toList(),
    };
