//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:tup_api/src/generated/model/kredi_durumu.dart';
import 'package:tup_api/src/generated/model/para_tutari.dart';
import 'package:json_annotation/json_annotation.dart';

part 'cari_ozet.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class CariOzet {
  /// Returns a new [CariOzet] instance.
  CariOzet({
    required this.musteriId,

    required this.acikBakiye,

    this.krediLimiti,

    this.vadeGunu,

    required this.krediDurumu,
  });

  @JsonKey(name: r'musteriId', required: true, includeIfNull: false)
  final String musteriId;

  /// Ledger toplami (borc-alacak); otorite cari_hareket defteridir (INV-FIN-001).
  @JsonKey(name: r'acikBakiye', required: true, includeIfNull: false)
  final ParaTutari acikBakiye;

  @JsonKey(name: r'krediLimiti', required: false, includeIfNull: false)
  final ParaTutari? krediLimiti;

  // minimum: 1
  @JsonKey(name: r'vadeGunu', required: false, includeIfNull: false)
  final int? vadeGunu;

  @JsonKey(
    name: r'krediDurumu',
    required: true,
    includeIfNull: false,
    unknownEnumValue: KrediDurumu.unknownDefaultOpenApi,
  )
  final KrediDurumu krediDurumu;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is CariOzet &&
          other.musteriId == musteriId &&
          other.acikBakiye == acikBakiye &&
          other.krediLimiti == krediLimiti &&
          other.vadeGunu == vadeGunu &&
          other.krediDurumu == krediDurumu;

  @override
  int get hashCode =>
      musteriId.hashCode +
      acikBakiye.hashCode +
      (krediLimiti == null ? 0 : krediLimiti.hashCode) +
      (vadeGunu == null ? 0 : vadeGunu.hashCode) +
      krediDurumu.hashCode;

  factory CariOzet.fromJson(Map<String, dynamic> json) =>
      _$CariOzetFromJson(json);

  Map<String, dynamic> toJson() => _$CariOzetToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}
