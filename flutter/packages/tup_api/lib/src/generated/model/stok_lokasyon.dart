//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:tup_api/src/generated/model/stok_lokasyon_turu.dart';
import 'package:json_annotation/json_annotation.dart';

part 'stok_lokasyon.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class StokLokasyon {
  /// Returns a new [StokLokasyon] instance.
  StokLokasyon({
    required this.stokLokasyonId,

    required this.turu,

    this.depoId,

    this.aracId,

    this.musteriId,
  });

  @JsonKey(name: r'stokLokasyonId', required: true, includeIfNull: false)
  final String stokLokasyonId;

  @JsonKey(
    name: r'turu',
    required: true,
    includeIfNull: false,
    unknownEnumValue: StokLokasyonTuru.unknownDefaultOpenApi,
  )
  final StokLokasyonTuru turu;

  @JsonKey(name: r'depoId', required: false, includeIfNull: false)
  final String? depoId;

  @JsonKey(name: r'aracId', required: false, includeIfNull: false)
  final String? aracId;

  @JsonKey(name: r'musteriId', required: false, includeIfNull: false)
  final String? musteriId;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is StokLokasyon &&
          other.stokLokasyonId == stokLokasyonId &&
          other.turu == turu &&
          other.depoId == depoId &&
          other.aracId == aracId &&
          other.musteriId == musteriId;

  @override
  int get hashCode =>
      stokLokasyonId.hashCode +
      turu.hashCode +
      (depoId == null ? 0 : depoId.hashCode) +
      (aracId == null ? 0 : aracId.hashCode) +
      (musteriId == null ? 0 : musteriId.hashCode);

  factory StokLokasyon.fromJson(Map<String, dynamic> json) =>
      _$StokLokasyonFromJson(json);

  Map<String, dynamic> toJson() => _$StokLokasyonToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}
