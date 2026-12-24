// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'list_cari_bakiye_rapor200_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

ListCariBakiyeRapor200Response _$ListCariBakiyeRapor200ResponseFromJson(
  Map<String, dynamic> json,
) => $checkedCreate('ListCariBakiyeRapor200Response', json, ($checkedConvert) {
  $checkKeys(
    json,
    requiredKeys: const [
      'uretilmeZamani',
      'kaynakVersiyon',
      'hesapGunu',
      'data',
      'pagination',
    ],
  );
  final val = ListCariBakiyeRapor200Response(
    uretilmeZamani: $checkedConvert(
      'uretilmeZamani',
      (v) => DateTime.parse(v as String),
    ),
    kaynakVersiyon: $checkedConvert(
      'kaynakVersiyon',
      (v) => DateTime.parse(v as String),
    ),
    hesapGunu: $checkedConvert('hesapGunu', (v) => DateTime.parse(v as String)),
    data: $checkedConvert(
      'data',
      (v) => (v as List<dynamic>)
          .map((e) => CariBakiyeRaporSatiri.fromJson(e as Map<String, dynamic>))
          .toList(),
    ),
    pagination: $checkedConvert(
      'pagination',
      (v) => Sayfalama.fromJson(v as Map<String, dynamic>),
    ),
  );
  return val;
});

Map<String, dynamic> _$ListCariBakiyeRapor200ResponseToJson(
  ListCariBakiyeRapor200Response instance,
) => <String, dynamic>{
  'uretilmeZamani': instance.uretilmeZamani.toIso8601String(),
  'kaynakVersiyon': instance.kaynakVersiyon.toIso8601String(),
  'hesapGunu': instance.hesapGunu.toIso8601String(),
  'data': instance.data.map((e) => e.toJson()).toList(),
  'pagination': instance.pagination.toJson(),
};
