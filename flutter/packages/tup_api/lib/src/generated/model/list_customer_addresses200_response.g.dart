// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'list_customer_addresses200_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

ListCustomerAddresses200Response _$ListCustomerAddresses200ResponseFromJson(
  Map<String, dynamic> json,
) =>
    $checkedCreate('ListCustomerAddresses200Response', json, ($checkedConvert) {
      $checkKeys(json, requiredKeys: const ['data']);
      final val = ListCustomerAddresses200Response(
        data: $checkedConvert(
          'data',
          (v) => (v as List<dynamic>)
              .map((e) => MusteriAdresi.fromJson(e as Map<String, dynamic>))
              .toList(),
        ),
      );
      return val;
    });

Map<String, dynamic> _$ListCustomerAddresses200ResponseToJson(
  ListCustomerAddresses200Response instance,
) => <String, dynamic>{'data': instance.data.map((e) => e.toJson()).toList()};
