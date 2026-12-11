//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:tup_api/src/generated/model/sayfalama.dart';
import 'package:tup_api/src/generated/model/oturum_ozeti.dart';
import 'package:json_annotation/json_annotation.dart';

part 'list_sessions200_response.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class ListSessions200Response {
  /// Returns a new [ListSessions200Response] instance.
  ListSessions200Response({required this.data, required this.pagination});

  @JsonKey(name: r'data', required: true, includeIfNull: false)
  final List<OturumOzeti> data;

  @JsonKey(name: r'pagination', required: true, includeIfNull: false)
  final Sayfalama pagination;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is ListSessions200Response &&
          other.data == data &&
          other.pagination == pagination;

  @override
  int get hashCode => data.hashCode + pagination.hashCode;

  factory ListSessions200Response.fromJson(Map<String, dynamic> json) =>
      _$ListSessions200ResponseFromJson(json);

  Map<String, dynamic> toJson() => _$ListSessions200ResponseToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}
