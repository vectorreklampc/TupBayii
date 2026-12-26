// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'list_notifications200_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

ListNotifications200Response _$ListNotifications200ResponseFromJson(
  Map<String, dynamic> json,
) => $checkedCreate('ListNotifications200Response', json, ($checkedConvert) {
  $checkKeys(
    json,
    requiredKeys: const ['data', 'pagination', 'uretilmeZamani'],
  );
  final val = ListNotifications200Response(
    data: $checkedConvert(
      'data',
      (v) => (v as List<dynamic>)
          .map((e) => Bildirim.fromJson(e as Map<String, dynamic>))
          .toList(),
    ),
    pagination: $checkedConvert(
      'pagination',
      (v) => Sayfalama.fromJson(v as Map<String, dynamic>),
    ),
    uretilmeZamani: $checkedConvert(
      'uretilmeZamani',
      (v) => DateTime.parse(v as String),
    ),
  );
  return val;
});

Map<String, dynamic> _$ListNotifications200ResponseToJson(
  ListNotifications200Response instance,
) => <String, dynamic>{
  'data': instance.data.map((e) => e.toJson()).toList(),
  'pagination': instance.pagination.toJson(),
  'uretilmeZamani': instance.uretilmeZamani.toIso8601String(),
};
