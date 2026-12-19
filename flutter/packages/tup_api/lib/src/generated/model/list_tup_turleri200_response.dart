//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:tup_api/src/generated/model/sayfalama.dart';
import 'package:tup_api/src/generated/model/tup_turu.dart';
import 'package:json_annotation/json_annotation.dart';

part 'list_tup_turleri200_response.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class ListTupTurleri200Response {
  /// Returns a new [ListTupTurleri200Response] instance.
  ListTupTurleri200Response({required this.data, required this.pagination});

  @JsonKey(name: r'data', required: true, includeIfNull: false)
  final List<TupTuru> data;

  @JsonKey(name: r'pagination', required: true, includeIfNull: false)
  final Sayfalama pagination;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is ListTupTurleri200Response &&
          other.data == data &&
          other.pagination == pagination;

  @override
  int get hashCode => data.hashCode + pagination.hashCode;

  factory ListTupTurleri200Response.fromJson(Map<String, dynamic> json) =>
      _$ListTupTurleri200ResponseFromJson(json);

  Map<String, dynamic> toJson() => _$ListTupTurleri200ResponseToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}
