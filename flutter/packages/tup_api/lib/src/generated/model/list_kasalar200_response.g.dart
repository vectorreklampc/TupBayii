// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'list_kasalar200_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

ListKasalar200Response _$ListKasalar200ResponseFromJson(
  Map<String, dynamic> json,
) => $checkedCreate('ListKasalar200Response', json, ($checkedConvert) {
  $checkKeys(json, requiredKeys: const ['data', 'pagination']);
  final val = ListKasalar200Response(
    data: $checkedConvert(
      'data',
      (v) => (v as List<dynamic>)
          .map((e) => Kasa.fromJson(e as Map<String, dynamic>))
          .toList(),
    ),
    pagination: $checkedConvert(
      'pagination',
      (v) => Sayfalama.fromJson(v as Map<String, dynamic>),
    ),
  );
  return val;
});

Map<String, dynamic> _$ListKasalar200ResponseToJson(
  ListKasalar200Response instance,
) => <String, dynamic>{
  'data': instance.data.map((e) => e.toJson()).toList(),
  'pagination': instance.pagination.toJson(),
};
