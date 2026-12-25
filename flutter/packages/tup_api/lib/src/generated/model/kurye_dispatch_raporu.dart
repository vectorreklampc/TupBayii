//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:tup_api/src/generated/model/arac_dispatch_satiri.dart';
import 'package:tup_api/src/generated/model/kurye_dispatch_satiri.dart';
import 'package:tup_api/src/generated/model/kurye_dispatch_kaynak_versiyonlari.dart';
import 'package:json_annotation/json_annotation.dart';

part 'kurye_dispatch_raporu.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class KuryeDispatchRaporu {
  /// Returns a new [KuryeDispatchRaporu] instance.
  KuryeDispatchRaporu({
    required this.uretilmeZamani,

    required this.kaynakVersiyonlari,

    required this.baslangic,

    required this.bitis,

    required this.bekleyenGorevAdedi,

    required this.kuryeler,

    required this.araclar,
  });

  @JsonKey(name: r'uretilmeZamani', required: true, includeIfNull: false)
  final DateTime uretilmeZamani;

  @JsonKey(name: r'kaynakVersiyonlari', required: true, includeIfNull: false)
  final KuryeDispatchKaynakVersiyonlari kaynakVersiyonlari;

  @JsonKey(name: r'baslangic', required: true, includeIfNull: false)
  final DateTime baslangic;

  @JsonKey(name: r'bitis', required: true, includeIfNull: false)
  final DateTime bitis;

  /// Kuryeye atanmamis gorev sayisi; araliktan bagimsiz anlik deger.
  @JsonKey(name: r'bekleyenGorevAdedi', required: true, includeIfNull: false)
  final int bekleyenGorevAdedi;

  @JsonKey(name: r'kuryeler', required: true, includeIfNull: false)
  final List<KuryeDispatchSatiri> kuryeler;

  @JsonKey(name: r'araclar', required: true, includeIfNull: false)
  final List<AracDispatchSatiri> araclar;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is KuryeDispatchRaporu &&
          other.uretilmeZamani == uretilmeZamani &&
          other.kaynakVersiyonlari == kaynakVersiyonlari &&
          other.baslangic == baslangic &&
          other.bitis == bitis &&
          other.bekleyenGorevAdedi == bekleyenGorevAdedi &&
          other.kuryeler == kuryeler &&
          other.araclar == araclar;

  @override
  int get hashCode =>
      uretilmeZamani.hashCode +
      kaynakVersiyonlari.hashCode +
      baslangic.hashCode +
      bitis.hashCode +
      bekleyenGorevAdedi.hashCode +
      kuryeler.hashCode +
      araclar.hashCode;

  factory KuryeDispatchRaporu.fromJson(Map<String, dynamic> json) =>
      _$KuryeDispatchRaporuFromJson(json);

  Map<String, dynamic> toJson() => _$KuryeDispatchRaporuToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}
