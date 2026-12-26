//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:json_annotation/json_annotation.dart';

part 'bildirim.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class Bildirim {
  /// Returns a new [Bildirim] instance.
  Bildirim({
    required this.bildirimId,

    required this.olayAdi,

    required this.baslik,

    required this.govde,

    required this.hedef,

    required this.durum,

    required this.kullaniciDurumu,

    required this.olusturmaZamani,

    required this.guncellemeZamani,
  });

  @JsonKey(name: r'bildirimId', required: true, includeIfNull: false)
  final String bildirimId;

  /// Ureten olayin contract adi (event-contracts registry).
  @JsonKey(name: r'olayAdi', required: true, includeIfNull: false)
  final String olayAdi;

  @JsonKey(name: r'baslik', required: true, includeIfNull: false)
  final String baslik;

  @JsonKey(name: r'govde', required: true, includeIfNull: false)
  final String govde;

  /// Istemci tarafi aksiyon hedefi (route); kaynak domain state degismez.
  @JsonKey(name: r'hedef', required: true, includeIfNull: false)
  final String hedef;

  @JsonKey(
    name: r'durum',
    required: true,
    includeIfNull: false,
    unknownEnumValue: BildirimDurumEnum.unknownDefaultOpenApi,
  )
  final BildirimDurumEnum durum;

  @JsonKey(
    name: r'kullaniciDurumu',
    required: true,
    includeIfNull: false,
    unknownEnumValue: BildirimKullaniciDurumuEnum.unknownDefaultOpenApi,
  )
  final BildirimKullaniciDurumuEnum kullaniciDurumu;

  @JsonKey(name: r'olusturmaZamani', required: true, includeIfNull: false)
  final DateTime olusturmaZamani;

  @JsonKey(name: r'guncellemeZamani', required: true, includeIfNull: false)
  final DateTime guncellemeZamani;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is Bildirim &&
          other.bildirimId == bildirimId &&
          other.olayAdi == olayAdi &&
          other.baslik == baslik &&
          other.govde == govde &&
          other.hedef == hedef &&
          other.durum == durum &&
          other.kullaniciDurumu == kullaniciDurumu &&
          other.olusturmaZamani == olusturmaZamani &&
          other.guncellemeZamani == guncellemeZamani;

  @override
  int get hashCode =>
      bildirimId.hashCode +
      olayAdi.hashCode +
      baslik.hashCode +
      govde.hashCode +
      hedef.hashCode +
      durum.hashCode +
      kullaniciDurumu.hashCode +
      olusturmaZamani.hashCode +
      guncellemeZamani.hashCode;

  factory Bildirim.fromJson(Map<String, dynamic> json) =>
      _$BildirimFromJson(json);

  Map<String, dynamic> toJson() => _$BildirimToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}

enum BildirimDurumEnum {
  @JsonValue(r'Planlandi')
  planlandi(r'Planlandi'),
  @JsonValue(r'Gonderiliyor')
  gonderiliyor(r'Gonderiliyor'),
  @JsonValue(r'Iletildi')
  iletildi(r'Iletildi'),
  @JsonValue(r'Susturuldu')
  susturuldu(r'Susturuldu'),
  @JsonValue(r'Karantina')
  karantina(r'Karantina'),
  @JsonValue(r'unknown_default_open_api')
  unknownDefaultOpenApi(r'unknown_default_open_api');

  const BildirimDurumEnum(this.value);

  final String value;

  @override
  String toString() => value;
}

enum BildirimKullaniciDurumuEnum {
  @JsonValue(r'Okunmadi')
  okunmadi(r'Okunmadi'),
  @JsonValue(r'Okundu')
  okundu(r'Okundu'),
  @JsonValue(r'AksiyonAlindi')
  aksiyonAlindi(r'AksiyonAlindi'),
  @JsonValue(r'unknown_default_open_api')
  unknownDefaultOpenApi(r'unknown_default_open_api');

  const BildirimKullaniciDurumuEnum(this.value);

  final String value;

  @override
  String toString() => value;
}
