//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:tup_api/src/generated/model/urun_birimi.dart';
import 'package:tup_api/src/generated/model/urun_turu.dart';
import 'package:tup_api/src/generated/model/para_tutari.dart';
import 'package:json_annotation/json_annotation.dart';

part 'urun.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class Urun {
  /// Returns a new [Urun] instance.
  Urun({
    required this.urunId,

    required this.ad,

    required this.turu,

    required this.birim,

    required this.barkod,

    required this.ozellik,

    required this.gorselAnahtari,

    required this.tupTuruId,

    required this.birimFiyat,
  });

  @JsonKey(name: r'urunId', required: true, includeIfNull: false)
  final String urunId;

  @JsonKey(name: r'ad', required: true, includeIfNull: false)
  final String ad;

  @JsonKey(
    name: r'turu',
    required: true,
    includeIfNull: false,
    unknownEnumValue: UrunTuru.unknownDefaultOpenApi,
  )
  final UrunTuru turu;

  @JsonKey(
    name: r'birim',
    required: true,
    includeIfNull: false,
    unknownEnumValue: UrunBirimi.unknownDefaultOpenApi,
  )
  final UrunBirimi birim;

  @JsonKey(name: r'barkod', required: true, includeIfNull: true)
  final String? barkod;

  /// Kartta gosterilen kisa etiket, ornegin 12 KG.
  @JsonKey(name: r'ozellik', required: true, includeIfNull: true)
  final String? ozellik;

  /// Istemcide gomulu gorselin anahtari; bilinmeyen anahtar genel ikonla gosterilir.
  @JsonKey(name: r'gorselAnahtari', required: true, includeIfNull: true)
  final String? gorselAnahtari;

  @JsonKey(name: r'tupTuruId', required: true, includeIfNull: true)
  final String? tupTuruId;

  @JsonKey(name: r'birimFiyat', required: true, includeIfNull: true)
  final ParaTutari? birimFiyat;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is Urun &&
          other.urunId == urunId &&
          other.ad == ad &&
          other.turu == turu &&
          other.birim == birim &&
          other.barkod == barkod &&
          other.ozellik == ozellik &&
          other.gorselAnahtari == gorselAnahtari &&
          other.tupTuruId == tupTuruId &&
          other.birimFiyat == birimFiyat;

  @override
  int get hashCode =>
      urunId.hashCode +
      ad.hashCode +
      turu.hashCode +
      birim.hashCode +
      (barkod == null ? 0 : barkod.hashCode) +
      (ozellik == null ? 0 : ozellik.hashCode) +
      (gorselAnahtari == null ? 0 : gorselAnahtari.hashCode) +
      (tupTuruId == null ? 0 : tupTuruId.hashCode) +
      (birimFiyat == null ? 0 : birimFiyat.hashCode);

  factory Urun.fromJson(Map<String, dynamic> json) => _$UrunFromJson(json);

  Map<String, dynamic> toJson() => _$UrunToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}
