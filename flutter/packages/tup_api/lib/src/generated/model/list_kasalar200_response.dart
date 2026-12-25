//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:tup_api/src/generated/model/sayfalama.dart';
import 'package:tup_api/src/generated/model/kasa.dart';
import 'package:json_annotation/json_annotation.dart';

part 'list_kasalar200_response.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class ListKasalar200Response {
  /// Returns a new [ListKasalar200Response] instance.
  ListKasalar200Response({required this.data, required this.pagination});

  @JsonKey(name: r'data', required: true, includeIfNull: false)
  final List<Kasa> data;

  @JsonKey(name: r'pagination', required: true, includeIfNull: false)
  final Sayfalama pagination;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is ListKasalar200Response &&
          other.data == data &&
          other.pagination == pagination;

  @override
  int get hashCode => data.hashCode + pagination.hashCode;

  factory ListKasalar200Response.fromJson(Map<String, dynamic> json) =>
      _$ListKasalar200ResponseFromJson(json);

  Map<String, dynamic> toJson() => _$ListKasalar200ResponseToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}
