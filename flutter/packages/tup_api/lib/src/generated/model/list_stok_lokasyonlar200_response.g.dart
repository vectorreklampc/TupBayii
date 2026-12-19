// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'list_stok_lokasyonlar200_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

ListStokLokasyonlar200Response _$ListStokLokasyonlar200ResponseFromJson(
  Map<String, dynamic> json,
) => $checkedCreate('ListStokLokasyonlar200Response', json, ($checkedConvert) {
  $checkKeys(json, requiredKeys: const ['data', 'pagination']);
  final val = ListStokLokasyonlar200Response(
    data: $checkedConvert(
      'data',
      (v) => (v as List<dynamic>)
          .map((e) => StokLokasyon.fromJson(e as Map<String, dynamic>))
          .toList(),
    ),
    pagination: $checkedConvert(
      'pagination',
      (v) => Sayfalama.fromJson(v as Map<String, dynamic>),
    ),
  );
  return val;
});

Map<String, dynamic> _$ListStokLokasyonlar200ResponseToJson(
  ListStokLokasyonlar200Response instance,
) => <String, dynamic>{
  'data': instance.data.map((e) => e.toJson()).toList(),
  'pagination': instance.pagination.toJson(),
};
