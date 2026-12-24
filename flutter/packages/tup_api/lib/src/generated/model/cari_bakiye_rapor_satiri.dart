//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:tup_api/src/generated/model/cari_acik_borc_kirilimi.dart';
import 'package:tup_api/src/generated/model/para_tutari.dart';
import 'package:json_annotation/json_annotation.dart';

part 'cari_bakiye_rapor_satiri.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class CariBakiyeRaporSatiri {
  /// Returns a new [CariBakiyeRaporSatiri] instance.
  CariBakiyeRaporSatiri({
    required this.musteriId,

    required this.borcToplam,

    required this.alacakToplam,

    required this.netBakiye,

    required this.acikBorc,
  });

  @JsonKey(name: r'musteriId', required: true, includeIfNull: false)
  final String musteriId;

  /// Ters kayitlar dahil brut borc.
  @JsonKey(name: r'borcToplam', required: true, includeIfNull: false)
  final ParaTutari borcToplam;

  /// Ters kayitlar dahil brut alacak.
  @JsonKey(name: r'alacakToplam', required: true, includeIfNull: false)
  final ParaTutari alacakToplam;

  /// borcToplam - alacakToplam; pozitif musteri borclu.
  @JsonKey(name: r'netBakiye', required: true, includeIfNull: false)
  final ParaTutari netBakiye;

  @JsonKey(name: r'acikBorc', required: true, includeIfNull: false)
  final CariAcikBorcKirilimi acikBorc;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is CariBakiyeRaporSatiri &&
          other.musteriId == musteriId &&
          other.borcToplam == borcToplam &&
          other.alacakToplam == alacakToplam &&
          other.netBakiye == netBakiye &&
          other.acikBorc == acikBorc;

  @override
  int get hashCode =>
      musteriId.hashCode +
      borcToplam.hashCode +
      alacakToplam.hashCode +
      netBakiye.hashCode +
      acikBorc.hashCode;

  factory CariBakiyeRaporSatiri.fromJson(Map<String, dynamic> json) =>
      _$CariBakiyeRaporSatiriFromJson(json);

  Map<String, dynamic> toJson() => _$CariBakiyeRaporSatiriToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}
