// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'list_sales200_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

ListSales200Response _$ListSales200ResponseFromJson(
  Map<String, dynamic> json,
) => $checkedCreate('ListSales200Response', json, ($checkedConvert) {
  $checkKeys(json, requiredKeys: const ['data', 'pagination']);
  final val = ListSales200Response(
    data: $checkedConvert(
      'data',
      (v) => (v as List<dynamic>)
          .map((e) => Satis.fromJson(e as Map<String, dynamic>))
          .toList(),
    ),
    pagination: $checkedConvert(
      'pagination',
      (v) => Sayfalama.fromJson(v as Map<String, dynamic>),
    ),
  );
  return val;
});

Map<String, dynamic> _$ListSales200ResponseToJson(
  ListSales200Response instance,
) => <String, dynamic>{
  'data': instance.data.map((e) => e.toJson()).toList(),
  'pagination': instance.pagination.toJson(),
};
