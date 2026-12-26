//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:tup_api/src/generated/model/sayfalama.dart';
import 'package:tup_api/src/generated/model/bildirim.dart';
import 'package:json_annotation/json_annotation.dart';

part 'list_notifications200_response.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class ListNotifications200Response {
  /// Returns a new [ListNotifications200Response] instance.
  ListNotifications200Response({
    required this.data,

    required this.pagination,

    required this.uretilmeZamani,
  });

  @JsonKey(name: r'data', required: true, includeIfNull: false)
  final List<Bildirim> data;

  @JsonKey(name: r'pagination', required: true, includeIfNull: false)
  final Sayfalama pagination;

  @JsonKey(name: r'uretilmeZamani', required: true, includeIfNull: false)
  final DateTime uretilmeZamani;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is ListNotifications200Response &&
          other.data == data &&
          other.pagination == pagination &&
          other.uretilmeZamani == uretilmeZamani;

  @override
  int get hashCode =>
      data.hashCode + pagination.hashCode + uretilmeZamani.hashCode;

  factory ListNotifications200Response.fromJson(Map<String, dynamic> json) =>
      _$ListNotifications200ResponseFromJson(json);

  Map<String, dynamic> toJson() => _$ListNotifications200ResponseToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}
