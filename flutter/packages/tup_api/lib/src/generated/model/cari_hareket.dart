//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:tup_api/src/generated/model/cari_hareket_turu.dart';
import 'package:tup_api/src/generated/model/vade_asim_dilimi.dart';
import 'package:tup_api/src/generated/model/para_tutari.dart';
import 'package:json_annotation/json_annotation.dart';

part 'cari_hareket.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class CariHareket {
  /// Returns a new [CariHareket] instance.
  CariHareket({
    required this.hareketId,

    required this.musteriId,

    required this.turu,

    required this.tutar,

    this.belgeNo,

    this.aciklama,

    this.vadeTarihi,

    this.vadeAsimDilimi,

    this.tersKayitId,

    required this.kayitZamaniUtc,
  });

  @JsonKey(name: r'hareketId', required: true, includeIfNull: false)
  final String hareketId;

  @JsonKey(name: r'musteriId', required: true, includeIfNull: false)
  final String musteriId;

  @JsonKey(
    name: r'turu',
    required: true,
    includeIfNull: false,
    unknownEnumValue: CariHareketTuru.unknownDefaultOpenApi,
  )
  final CariHareketTuru turu;

  @JsonKey(name: r'tutar', required: true, includeIfNull: false)
  final ParaTutari tutar;

  @JsonKey(name: r'belgeNo', required: false, includeIfNull: false)
  final String? belgeNo;

  @JsonKey(name: r'aciklama', required: false, includeIfNull: false)
  final String? aciklama;

  /// Yalniz borc kaydinda; posting aninda musteri kredi sartindan hesaplanir.
  @JsonKey(name: r'vadeTarihi', required: false, includeIfNull: false)
  final DateTime? vadeTarihi;

  @JsonKey(
    name: r'vadeAsimDilimi',
    required: false,
    includeIfNull: false,
    unknownEnumValue: VadeAsimDilimi.unknownDefaultOpenApi,
  )
  final VadeAsimDilimi? vadeAsimDilimi;

  /// Bu kayit bir reversal ise bagli oldugu orijinal hareket.
  @JsonKey(name: r'tersKayitId', required: false, includeIfNull: false)
  final String? tersKayitId;

  @JsonKey(name: r'kayitZamaniUtc', required: true, includeIfNull: false)
  final DateTime kayitZamaniUtc;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is CariHareket &&
          other.hareketId == hareketId &&
          other.musteriId == musteriId &&
          other.turu == turu &&
          other.tutar == tutar &&
          other.belgeNo == belgeNo &&
          other.aciklama == aciklama &&
          other.vadeTarihi == vadeTarihi &&
          other.vadeAsimDilimi == vadeAsimDilimi &&
          other.tersKayitId == tersKayitId &&
          other.kayitZamaniUtc == kayitZamaniUtc;

  @override
  int get hashCode =>
      hareketId.hashCode +
      musteriId.hashCode +
      turu.hashCode +
      tutar.hashCode +
      (belgeNo == null ? 0 : belgeNo.hashCode) +
      (aciklama == null ? 0 : aciklama.hashCode) +
      (vadeTarihi == null ? 0 : vadeTarihi.hashCode) +
      (vadeAsimDilimi == null ? 0 : vadeAsimDilimi.hashCode) +
      (tersKayitId == null ? 0 : tersKayitId.hashCode) +
      kayitZamaniUtc.hashCode;

  factory CariHareket.fromJson(Map<String, dynamic> json) =>
      _$CariHareketFromJson(json);

  Map<String, dynamic> toJson() => _$CariHareketToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}
