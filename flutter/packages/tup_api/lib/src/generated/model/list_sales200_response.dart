//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:tup_api/src/generated/model/sayfalama.dart';
import 'package:tup_api/src/generated/model/satis.dart';
import 'package:json_annotation/json_annotation.dart';

part 'list_sales200_response.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class ListSales200Response {
  /// Returns a new [ListSales200Response] instance.
  ListSales200Response({required this.data, required this.pagination});

  @JsonKey(name: r'data', required: true, includeIfNull: false)
  final List<Satis> data;

  @JsonKey(name: r'pagination', required: true, includeIfNull: false)
  final Sayfalama pagination;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is ListSales200Response &&
          other.data == data &&
          other.pagination == pagination;

  @override
  int get hashCode => data.hashCode + pagination.hashCode;

  factory ListSales200Response.fromJson(Map<String, dynamic> json) =>
      _$ListSales200ResponseFromJson(json);

  Map<String, dynamic> toJson() => _$ListSales200ResponseToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}
