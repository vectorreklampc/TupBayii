// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'list_tup_turleri200_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

ListTupTurleri200Response _$ListTupTurleri200ResponseFromJson(
  Map<String, dynamic> json,
) => $checkedCreate('ListTupTurleri200Response', json, ($checkedConvert) {
  $checkKeys(json, requiredKeys: const ['data', 'pagination']);
  final val = ListTupTurleri200Response(
    data: $checkedConvert(
      'data',
      (v) => (v as List<dynamic>)
          .map((e) => TupTuru.fromJson(e as Map<String, dynamic>))
          .toList(),
    ),
    pagination: $checkedConvert(
      'pagination',
      (v) => Sayfalama.fromJson(v as Map<String, dynamic>),
    ),
  );
  return val;
});

Map<String, dynamic> _$ListTupTurleri200ResponseToJson(
  ListTupTurleri200Response instance,
) => <String, dynamic>{
  'data': instance.data.map((e) => e.toJson()).toList(),
  'pagination': instance.pagination.toJson(),
};
