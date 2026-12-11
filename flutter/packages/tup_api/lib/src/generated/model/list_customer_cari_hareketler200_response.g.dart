// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'list_customer_cari_hareketler200_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

ListCustomerCariHareketler200Response
_$ListCustomerCariHareketler200ResponseFromJson(Map<String, dynamic> json) =>
    $checkedCreate('ListCustomerCariHareketler200Response', json, (
      $checkedConvert,
    ) {
      $checkKeys(json, requiredKeys: const ['data', 'pagination']);
      final val = ListCustomerCariHareketler200Response(
        data: $checkedConvert(
          'data',
          (v) => (v as List<dynamic>)
              .map((e) => CariHareket.fromJson(e as Map<String, dynamic>))
              .toList(),
        ),
        pagination: $checkedConvert(
          'pagination',
          (v) => Sayfalama.fromJson(v as Map<String, dynamic>),
        ),
      );
      return val;
    });

Map<String, dynamic> _$ListCustomerCariHareketler200ResponseToJson(
  ListCustomerCariHareketler200Response instance,
) => <String, dynamic>{
  'data': instance.data.map((e) => e.toJson()).toList(),
  'pagination': instance.pagination.toJson(),
};
