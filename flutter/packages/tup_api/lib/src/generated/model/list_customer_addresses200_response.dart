//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:tup_api/src/generated/model/musteri_adresi.dart';
import 'package:json_annotation/json_annotation.dart';

part 'list_customer_addresses200_response.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class ListCustomerAddresses200Response {
  /// Returns a new [ListCustomerAddresses200Response] instance.
  ListCustomerAddresses200Response({required this.data});

  @JsonKey(name: r'data', required: true, includeIfNull: false)
  final List<MusteriAdresi> data;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is ListCustomerAddresses200Response && other.data == data;

  @override
  int get hashCode => data.hashCode;

  factory ListCustomerAddresses200Response.fromJson(
    Map<String, dynamic> json,
  ) => _$ListCustomerAddresses200ResponseFromJson(json);

  Map<String, dynamic> toJson() =>
      _$ListCustomerAddresses200ResponseToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}
