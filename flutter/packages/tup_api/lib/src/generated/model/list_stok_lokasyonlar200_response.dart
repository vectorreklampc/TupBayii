//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:tup_api/src/generated/model/sayfalama.dart';
import 'package:tup_api/src/generated/model/stok_lokasyon.dart';
import 'package:json_annotation/json_annotation.dart';

part 'list_stok_lokasyonlar200_response.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class ListStokLokasyonlar200Response {
  /// Returns a new [ListStokLokasyonlar200Response] instance.
  ListStokLokasyonlar200Response({
    required this.data,

    required this.pagination,
  });

  @JsonKey(name: r'data', required: true, includeIfNull: false)
  final List<StokLokasyon> data;

  @JsonKey(name: r'pagination', required: true, includeIfNull: false)
  final Sayfalama pagination;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is ListStokLokasyonlar200Response &&
          other.data == data &&
          other.pagination == pagination;

  @override
  int get hashCode => data.hashCode + pagination.hashCode;

  factory ListStokLokasyonlar200Response.fromJson(Map<String, dynamic> json) =>
      _$ListStokLokasyonlar200ResponseFromJson(json);

  Map<String, dynamic> toJson() => _$ListStokLokasyonlar200ResponseToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}
