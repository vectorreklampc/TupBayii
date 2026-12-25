// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'teslimat_performans_raporu.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

TeslimatPerformansRaporu _$TeslimatPerformansRaporuFromJson(
  Map<String, dynamic> json,
) => $checkedCreate('TeslimatPerformansRaporu', json, ($checkedConvert) {
  $checkKeys(
    json,
    requiredKeys: const [
      'uretilmeZamani',
      'kaynakVersiyon',
      'baslangic',
      'bitis',
      'satirlar',
      'nedenler',
    ],
  );
  final val = TeslimatPerformansRaporu(
    uretilmeZamani: $checkedConvert(
      'uretilmeZamani',
      (v) => DateTime.parse(v as String),
    ),
    kaynakVersiyon: $checkedConvert(
      'kaynakVersiyon',
      (v) => DateTime.parse(v as String),
    ),
    baslangic: $checkedConvert('baslangic', (v) => DateTime.parse(v as String)),
    bitis: $checkedConvert('bitis', (v) => DateTime.parse(v as String)),
    satirlar: $checkedConvert(
      'satirlar',
      (v) => (v as List<dynamic>)
          .map(
            (e) => TeslimatPerformansSatiri.fromJson(e as Map<String, dynamic>),
          )
          .toList(),
    ),
    nedenler: $checkedConvert(
      'nedenler',
      (v) => (v as List<dynamic>)
          .map(
            (e) => TeslimatBasarisizNedenSatiri.fromJson(
              e as Map<String, dynamic>,
            ),
          )
          .toList(),
    ),
  );
  return val;
});

Map<String, dynamic> _$TeslimatPerformansRaporuToJson(
  TeslimatPerformansRaporu instance,
) => <String, dynamic>{
  'uretilmeZamani': instance.uretilmeZamani.toIso8601String(),
  'kaynakVersiyon': instance.kaynakVersiyon.toIso8601String(),
  'baslangic': instance.baslangic.toIso8601String(),
  'bitis': instance.bitis.toIso8601String(),
  'satirlar': instance.satirlar.map((e) => e.toJson()).toList(),
  'nedenler': instance.nedenler.map((e) => e.toJson()).toList(),
};
