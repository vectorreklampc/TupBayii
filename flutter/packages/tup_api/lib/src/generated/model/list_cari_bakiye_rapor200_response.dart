//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:tup_api/src/generated/model/sayfalama.dart';
import 'package:tup_api/src/generated/model/cari_bakiye_rapor_satiri.dart';
import 'package:json_annotation/json_annotation.dart';

part 'list_cari_bakiye_rapor200_response.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class ListCariBakiyeRapor200Response {
  /// Returns a new [ListCariBakiyeRapor200Response] instance.
  ListCariBakiyeRapor200Response({
    required this.uretilmeZamani,

    required this.kaynakVersiyon,

    required this.hesapGunu,

    required this.data,

    required this.pagination,
  });

  @JsonKey(name: r'uretilmeZamani', required: true, includeIfNull: false)
  final DateTime uretilmeZamani;

  /// Son cari kaydin zamani.
  @JsonKey(name: r'kaynakVersiyon', required: true, includeIfNull: false)
  final DateTime kaynakVersiyon;

  /// Gecikme gununun hesaplandigi gun (UTC).
  @JsonKey(name: r'hesapGunu', required: true, includeIfNull: false)
  final DateTime hesapGunu;

  @JsonKey(name: r'data', required: true, includeIfNull: false)
  final List<CariBakiyeRaporSatiri> data;

  @JsonKey(name: r'pagination', required: true, includeIfNull: false)
  final Sayfalama pagination;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is ListCariBakiyeRapor200Response &&
          other.uretilmeZamani == uretilmeZamani &&
          other.kaynakVersiyon == kaynakVersiyon &&
          other.hesapGunu == hesapGunu &&
          other.data == data &&
          other.pagination == pagination;

  @override
  int get hashCode =>
      uretilmeZamani.hashCode +
      kaynakVersiyon.hashCode +
      hesapGunu.hashCode +
      data.hashCode +
      pagination.hashCode;

  factory ListCariBakiyeRapor200Response.fromJson(Map<String, dynamic> json) =>
      _$ListCariBakiyeRapor200ResponseFromJson(json);

  Map<String, dynamic> toJson() => _$ListCariBakiyeRapor200ResponseToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}
