//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:tup_api/src/generated/model/teslimat_basarisiz_neden_satiri.dart';
import 'package:tup_api/src/generated/model/teslimat_performans_satiri.dart';
import 'package:json_annotation/json_annotation.dart';

part 'teslimat_performans_raporu.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class TeslimatPerformansRaporu {
  /// Returns a new [TeslimatPerformansRaporu] instance.
  TeslimatPerformansRaporu({
    required this.uretilmeZamani,

    required this.kaynakVersiyon,

    required this.baslangic,

    required this.bitis,

    required this.satirlar,

    required this.nedenler,
  });

  @JsonKey(name: r'uretilmeZamani', required: true, includeIfNull: false)
  final DateTime uretilmeZamani;

  /// Tenant'in son teslimat veya deneme kapanis zamani; araliktan bagimsizdir.
  @JsonKey(name: r'kaynakVersiyon', required: true, includeIfNull: false)
  final DateTime kaynakVersiyon;

  @JsonKey(name: r'baslangic', required: true, includeIfNull: false)
  final DateTime baslangic;

  @JsonKey(name: r'bitis', required: true, includeIfNull: false)
  final DateTime bitis;

  @JsonKey(name: r'satirlar', required: true, includeIfNull: false)
  final List<TeslimatPerformansSatiri> satirlar;

  @JsonKey(name: r'nedenler', required: true, includeIfNull: false)
  final List<TeslimatBasarisizNedenSatiri> nedenler;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is TeslimatPerformansRaporu &&
          other.uretilmeZamani == uretilmeZamani &&
          other.kaynakVersiyon == kaynakVersiyon &&
          other.baslangic == baslangic &&
          other.bitis == bitis &&
          other.satirlar == satirlar &&
          other.nedenler == nedenler;

  @override
  int get hashCode =>
      uretilmeZamani.hashCode +
      kaynakVersiyon.hashCode +
      baslangic.hashCode +
      bitis.hashCode +
      satirlar.hashCode +
      nedenler.hashCode;

  factory TeslimatPerformansRaporu.fromJson(Map<String, dynamic> json) =>
      _$TeslimatPerformansRaporuFromJson(json);

  Map<String, dynamic> toJson() => _$TeslimatPerformansRaporuToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}
