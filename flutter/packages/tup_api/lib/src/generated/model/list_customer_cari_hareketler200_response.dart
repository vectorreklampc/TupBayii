//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:tup_api/src/generated/model/sayfalama.dart';
import 'package:tup_api/src/generated/model/cari_hareket.dart';
import 'package:json_annotation/json_annotation.dart';

part 'list_customer_cari_hareketler200_response.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class ListCustomerCariHareketler200Response {
  /// Returns a new [ListCustomerCariHareketler200Response] instance.
  ListCustomerCariHareketler200Response({
    required this.data,

    required this.pagination,
  });

  @JsonKey(name: r'data', required: true, includeIfNull: false)
  final List<CariHareket> data;

  @JsonKey(name: r'pagination', required: true, includeIfNull: false)
  final Sayfalama pagination;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is ListCustomerCariHareketler200Response &&
          other.data == data &&
          other.pagination == pagination;

  @override
  int get hashCode => data.hashCode + pagination.hashCode;

  factory ListCustomerCariHareketler200Response.fromJson(
    Map<String, dynamic> json,
  ) => _$ListCustomerCariHareketler200ResponseFromJson(json);

  Map<String, dynamic> toJson() =>
      _$ListCustomerCariHareketler200ResponseToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}
