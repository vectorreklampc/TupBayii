//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:json_annotation/json_annotation.dart';

part 'arac_dispatch_satiri.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class AracDispatchSatiri {
  /// Returns a new [AracDispatchSatiri] instance.
  AracDispatchSatiri({
    required this.aracId,

    required this.plaka,

    required this.kapasiteKg,

    required this.aktifMi,

    required this.aktifGorevAdedi,

    required this.aktifGerekliKapasiteKg,
  });

  @JsonKey(name: r'aracId', required: true, includeIfNull: false)
  final String aracId;

  @JsonKey(name: r'plaka', required: true, includeIfNull: false)
  final String plaka;

  @JsonKey(name: r'kapasiteKg', required: true, includeIfNull: false)
  final num kapasiteKg;

  @JsonKey(name: r'aktifMi', required: true, includeIfNull: false)
  final bool aktifMi;

  @JsonKey(name: r'aktifGorevAdedi', required: true, includeIfNull: false)
  final int aktifGorevAdedi;

  /// Aktif gorevlerin atama anindaki gerekli kapasite toplami (kg).
  @JsonKey(
    name: r'aktifGerekliKapasiteKg',
    required: true,
    includeIfNull: false,
  )
  final num aktifGerekliKapasiteKg;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is AracDispatchSatiri &&
          other.aracId == aracId &&
          other.plaka == plaka &&
          other.kapasiteKg == kapasiteKg &&
          other.aktifMi == aktifMi &&
          other.aktifGorevAdedi == aktifGorevAdedi &&
          other.aktifGerekliKapasiteKg == aktifGerekliKapasiteKg;

  @override
  int get hashCode =>
      aracId.hashCode +
      plaka.hashCode +
      kapasiteKg.hashCode +
      aktifMi.hashCode +
      aktifGorevAdedi.hashCode +
      aktifGerekliKapasiteKg.hashCode;

  factory AracDispatchSatiri.fromJson(Map<String, dynamic> json) =>
      _$AracDispatchSatiriFromJson(json);

  Map<String, dynamic> toJson() => _$AracDispatchSatiriToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}
