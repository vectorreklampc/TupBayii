//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:tup_api/src/generated/model/stok_rapor_satiri.dart';
import 'package:tup_api/src/generated/model/emanet_rapor_satiri.dart';
import 'package:json_annotation/json_annotation.dart';

part 'tup_arac_stok_raporu.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class TupAracStokRaporu {
  /// Returns a new [TupAracStokRaporu] instance.
  TupAracStokRaporu({
    required this.uretilmeZamani,

    required this.kaynakVersiyon,

    required this.lokasyonlar,

    required this.emanetler,
  });

  @JsonKey(name: r'uretilmeZamani', required: true, includeIfNull: false)
  final DateTime uretilmeZamani;

  /// Stok projectioninin son kaynak damgasi (stok_bakiye guncelleme_zamani max); hic iz yoksa null yerine endpoint 404 RAPOR_KAYNAK_YOK dondurur.
  @JsonKey(name: r'kaynakVersiyon', required: true, includeIfNull: true)
  final DateTime? kaynakVersiyon;

  @JsonKey(name: r'lokasyonlar', required: true, includeIfNull: false)
  final List<StokRaporSatiri> lokasyonlar;

  @JsonKey(name: r'emanetler', required: true, includeIfNull: false)
  final List<EmanetRaporSatiri> emanetler;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is TupAracStokRaporu &&
          other.uretilmeZamani == uretilmeZamani &&
          other.kaynakVersiyon == kaynakVersiyon &&
          other.lokasyonlar == lokasyonlar &&
          other.emanetler == emanetler;

  @override
  int get hashCode =>
      uretilmeZamani.hashCode +
      (kaynakVersiyon == null ? 0 : kaynakVersiyon.hashCode) +
      lokasyonlar.hashCode +
      emanetler.hashCode;

  factory TupAracStokRaporu.fromJson(Map<String, dynamic> json) =>
      _$TupAracStokRaporuFromJson(json);

  Map<String, dynamic> toJson() => _$TupAracStokRaporuToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}
