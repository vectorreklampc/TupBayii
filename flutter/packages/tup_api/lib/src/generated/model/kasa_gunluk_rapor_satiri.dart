//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:tup_api/src/generated/model/gun_sonu_durumu.dart';
import 'package:tup_api/src/generated/model/para_tutari.dart';
import 'package:json_annotation/json_annotation.dart';

part 'kasa_gunluk_rapor_satiri.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class KasaGunlukRaporSatiri {
  /// Returns a new [KasaGunlukRaporSatiri] instance.
  KasaGunlukRaporSatiri({
    required this.kasaId,

    required this.kasaAdi,

    required this.isGunu,

    required this.nakitGiris,

    required this.nakitCikis,

    required this.kartNet,

    required this.bankaNet,

    required this.sayimFarki,

    required this.hareketSayisi,

    required this.gunSonuDurumu,

    required this.sayilanTutar,

    required this.beklenenTutar,

    required this.fark,
  });

  @JsonKey(name: r'kasaId', required: true, includeIfNull: false)
  final String kasaId;

  @JsonKey(name: r'kasaAdi', required: true, includeIfNull: false)
  final String kasaAdi;

  @JsonKey(name: r'isGunu', required: true, includeIfNull: false)
  final DateTime isGunu;

  /// Acilis dahil gunun nakit girisleri.
  @JsonKey(name: r'nakitGiris', required: true, includeIfNull: false)
  final ParaTutari nakitGiris;

  /// Gunun nakit cikislari; pozitif tutar.
  @JsonKey(name: r'nakitCikis', required: true, includeIfNull: false)
  final ParaTutari nakitCikis;

  /// Kart tahsilati eksi ters kayitlari; duzeltmenin dustugu gunde negatif olabilir.
  @JsonKey(name: r'kartNet', required: true, includeIfNull: false)
  final ParaTutari kartNet;

  /// Banka tahsilati eksi ters kayitlari; duzeltmenin dustugu gunde negatif olabilir.
  @JsonKey(name: r'bankaNet', required: true, includeIfNull: false)
  final ParaTutari bankaNet;

  /// Gun sonu sayiminin deftere yazilan farki; negatif kasa eksigidir.
  @JsonKey(name: r'sayimFarki', required: true, includeIfNull: false)
  final ParaTutari sayimFarki;

  @JsonKey(name: r'hareketSayisi', required: true, includeIfNull: false)
  final int hareketSayisi;

  @JsonKey(
    name: r'gunSonuDurumu',
    required: true,
    includeIfNull: true,
    unknownEnumValue: GunSonuDurumu.unknownDefaultOpenApi,
  )
  final GunSonuDurumu? gunSonuDurumu;

  @JsonKey(name: r'sayilanTutar', required: true, includeIfNull: true)
  final ParaTutari? sayilanTutar;

  @JsonKey(name: r'beklenenTutar', required: true, includeIfNull: true)
  final ParaTutari? beklenenTutar;

  @JsonKey(name: r'fark', required: true, includeIfNull: true)
  final ParaTutari? fark;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is KasaGunlukRaporSatiri &&
          other.kasaId == kasaId &&
          other.kasaAdi == kasaAdi &&
          other.isGunu == isGunu &&
          other.nakitGiris == nakitGiris &&
          other.nakitCikis == nakitCikis &&
          other.kartNet == kartNet &&
          other.bankaNet == bankaNet &&
          other.sayimFarki == sayimFarki &&
          other.hareketSayisi == hareketSayisi &&
          other.gunSonuDurumu == gunSonuDurumu &&
          other.sayilanTutar == sayilanTutar &&
          other.beklenenTutar == beklenenTutar &&
          other.fark == fark;

  @override
  int get hashCode =>
      kasaId.hashCode +
      kasaAdi.hashCode +
      isGunu.hashCode +
      nakitGiris.hashCode +
      nakitCikis.hashCode +
      kartNet.hashCode +
      bankaNet.hashCode +
      sayimFarki.hashCode +
      hareketSayisi.hashCode +
      (gunSonuDurumu == null ? 0 : gunSonuDurumu.hashCode) +
      (sayilanTutar == null ? 0 : sayilanTutar.hashCode) +
      (beklenenTutar == null ? 0 : beklenenTutar.hashCode) +
      (fark == null ? 0 : fark.hashCode);

  factory KasaGunlukRaporSatiri.fromJson(Map<String, dynamic> json) =>
      _$KasaGunlukRaporSatiriFromJson(json);

  Map<String, dynamic> toJson() => _$KasaGunlukRaporSatiriToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}
