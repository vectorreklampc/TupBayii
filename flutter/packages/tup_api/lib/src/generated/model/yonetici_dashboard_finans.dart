//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:tup_api/src/generated/model/para_tutari.dart';
import 'package:json_annotation/json_annotation.dart';

part 'yonetici_dashboard_finans.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class YoneticiDashboardFinans {
  /// Returns a new [YoneticiDashboardFinans] instance.
  YoneticiDashboardFinans({
    required this.sonIsGunu,

    required this.nakitGiris,

    required this.nakitCikis,

    required this.kartToplam,

    required this.bankaToplam,

    required this.kasaGunSatirSayisi,

    required this.cariNetBakiye,

    required this.cariMusteriSayisi,

    required this.uretilmeZamani,

    this.kaynakVersiyon,
  });

  /// En yeni RaporKasaGun is gunu; projection henuz uretmediyse null.
  @JsonKey(name: r'sonIsGunu', required: true, includeIfNull: true)
  final DateTime? sonIsGunu;

  @JsonKey(name: r'nakitGiris', required: true, includeIfNull: false)
  final ParaTutari nakitGiris;

  @JsonKey(name: r'nakitCikis', required: true, includeIfNull: false)
  final ParaTutari nakitCikis;

  /// Kart tahsilati eksi ters kayitlari; duzeltmenin dustugu gunde negatif olabilir.
  @JsonKey(name: r'kartToplam', required: true, includeIfNull: false)
  final ParaTutari kartToplam;

  /// Banka tahsilati eksi ters kayitlari; duzeltmenin dustugu gunde negatif olabilir.
  @JsonKey(name: r'bankaToplam', required: true, includeIfNull: false)
  final ParaTutari bankaToplam;

  @JsonKey(name: r'kasaGunSatirSayisi', required: true, includeIfNull: false)
  final int kasaGunSatirSayisi;

  /// RaporCariBakiye toplami; otorite cari ledger (SOT-ACC-001).
  @JsonKey(name: r'cariNetBakiye', required: true, includeIfNull: false)
  final ParaTutari cariNetBakiye;

  @JsonKey(name: r'cariMusteriSayisi', required: true, includeIfNull: false)
  final int cariMusteriSayisi;

  @JsonKey(name: r'uretilmeZamani', required: true, includeIfNull: false)
  final DateTime uretilmeZamani;

  /// Kaynak projection damgasi (sozlesme 4).
  @JsonKey(name: r'kaynakVersiyon', required: false, includeIfNull: false)
  final DateTime? kaynakVersiyon;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is YoneticiDashboardFinans &&
          other.sonIsGunu == sonIsGunu &&
          other.nakitGiris == nakitGiris &&
          other.nakitCikis == nakitCikis &&
          other.kartToplam == kartToplam &&
          other.bankaToplam == bankaToplam &&
          other.kasaGunSatirSayisi == kasaGunSatirSayisi &&
          other.cariNetBakiye == cariNetBakiye &&
          other.cariMusteriSayisi == cariMusteriSayisi &&
          other.uretilmeZamani == uretilmeZamani &&
          other.kaynakVersiyon == kaynakVersiyon;

  @override
  int get hashCode =>
      (sonIsGunu == null ? 0 : sonIsGunu.hashCode) +
      nakitGiris.hashCode +
      nakitCikis.hashCode +
      kartToplam.hashCode +
      bankaToplam.hashCode +
      kasaGunSatirSayisi.hashCode +
      cariNetBakiye.hashCode +
      cariMusteriSayisi.hashCode +
      uretilmeZamani.hashCode +
      (kaynakVersiyon == null ? 0 : kaynakVersiyon.hashCode);

  factory YoneticiDashboardFinans.fromJson(Map<String, dynamic> json) =>
      _$YoneticiDashboardFinansFromJson(json);

  Map<String, dynamic> toJson() => _$YoneticiDashboardFinansToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}
