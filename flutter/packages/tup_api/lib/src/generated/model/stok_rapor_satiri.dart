//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:json_annotation/json_annotation.dart';

part 'stok_rapor_satiri.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class StokRaporSatiri {
  /// Returns a new [StokRaporSatiri] instance.
  StokRaporSatiri({
    required this.lokasyonId,

    required this.lokasyonTuru,

    this.depoId,

    this.aracId,

    this.musteriId,

    required this.tupTuruId,

    required this.doluAdet,

    required this.bosAdet,
  });

  @JsonKey(name: r'lokasyonId', required: true, includeIfNull: false)
  final String lokasyonId;

  @JsonKey(
    name: r'lokasyonTuru',
    required: true,
    includeIfNull: false,
    unknownEnumValue: StokRaporSatiriLokasyonTuruEnum.unknownDefaultOpenApi,
  )
  final StokRaporSatiriLokasyonTuruEnum lokasyonTuru;

  @JsonKey(name: r'depoId', required: false, includeIfNull: false)
  final String? depoId;

  @JsonKey(name: r'aracId', required: false, includeIfNull: false)
  final String? aracId;

  @JsonKey(name: r'musteriId', required: false, includeIfNull: false)
  final String? musteriId;

  @JsonKey(name: r'tupTuruId', required: true, includeIfNull: true)
  final String? tupTuruId;

  @JsonKey(name: r'doluAdet', required: true, includeIfNull: false)
  final int doluAdet;

  @JsonKey(name: r'bosAdet', required: true, includeIfNull: false)
  final int bosAdet;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is StokRaporSatiri &&
          other.lokasyonId == lokasyonId &&
          other.lokasyonTuru == lokasyonTuru &&
          other.depoId == depoId &&
          other.aracId == aracId &&
          other.musteriId == musteriId &&
          other.tupTuruId == tupTuruId &&
          other.doluAdet == doluAdet &&
          other.bosAdet == bosAdet;

  @override
  int get hashCode =>
      lokasyonId.hashCode +
      lokasyonTuru.hashCode +
      (depoId == null ? 0 : depoId.hashCode) +
      (aracId == null ? 0 : aracId.hashCode) +
      (musteriId == null ? 0 : musteriId.hashCode) +
      (tupTuruId == null ? 0 : tupTuruId.hashCode) +
      doluAdet.hashCode +
      bosAdet.hashCode;

  factory StokRaporSatiri.fromJson(Map<String, dynamic> json) =>
      _$StokRaporSatiriFromJson(json);

  Map<String, dynamic> toJson() => _$StokRaporSatiriToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}

enum StokRaporSatiriLokasyonTuruEnum {
  @JsonValue(r'Depo')
  depo(r'Depo'),
  @JsonValue(r'Arac')
  arac(r'Arac'),
  @JsonValue(r'Musteri')
  musteri(r'Musteri'),
  @JsonValue(r'unknown_default_open_api')
  unknownDefaultOpenApi(r'unknown_default_open_api');

  const StokRaporSatiriLokasyonTuruEnum(this.value);

  final String value;

  @override
  String toString() => value;
}
