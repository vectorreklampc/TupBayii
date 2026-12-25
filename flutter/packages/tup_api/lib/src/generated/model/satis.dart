//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:tup_api/src/generated/model/satis_kalemi_sonucu.dart';
import 'package:tup_api/src/generated/model/para_tutari.dart';
import 'package:tup_api/src/generated/model/satis_durumu.dart';
import 'package:tup_api/src/generated/model/satis_odeme_sonucu.dart';
import 'package:json_annotation/json_annotation.dart';

part 'satis.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class Satis {
  /// Returns a new [Satis] instance.
  Satis({
    required this.satisId,

    this.belgeNo,

    required this.durum,

    this.musteriId,

    required this.genelToplam,

    required this.indirimTutari,

    this.indirimGerekcesi,

    this.fiyatOnayKullaniciId,

    this.tersSatisId,

    required this.kalemler,

    required this.odemeler,

    required this.olusturmaZamaniUtc,

    this.tamamlanmaZamaniUtc,

    this.iptalZamaniUtc,

    this.tersZamaniUtc,
  });

  @JsonKey(name: r'satisId', required: true, includeIfNull: false)
  final String satisId;

  /// SAT-YYYY-NNNNNN; yalniz Tamamlandi/Ters satislarda vardir.
  @JsonKey(name: r'belgeNo', required: false, includeIfNull: false)
  final String? belgeNo;

  @JsonKey(
    name: r'durum',
    required: true,
    includeIfNull: false,
    unknownEnumValue: SatisDurumu.unknownDefaultOpenApi,
  )
  final SatisDurumu durum;

  @JsonKey(name: r'musteriId', required: false, includeIfNull: false)
  final String? musteriId;

  /// urun ara toplami - indirim + depozito.
  @JsonKey(name: r'genelToplam', required: true, includeIfNull: false)
  final ParaTutari genelToplam;

  @JsonKey(name: r'indirimTutari', required: true, includeIfNull: false)
  final ParaTutari indirimTutari;

  @JsonKey(name: r'indirimGerekcesi', required: false, includeIfNull: false)
  final String? indirimGerekcesi;

  @JsonKey(name: r'fiyatOnayKullaniciId', required: false, includeIfNull: false)
  final String? fiyatOnayKullaniciId;

  /// Cift yonlu bag: reversal satista orijinalin, Ters satista reversal'in id'si.
  @JsonKey(name: r'tersSatisId', required: false, includeIfNull: false)
  final String? tersSatisId;

  @JsonKey(name: r'kalemler', required: true, includeIfNull: false)
  final List<SatisKalemiSonucu> kalemler;

  @JsonKey(name: r'odemeler', required: true, includeIfNull: false)
  final List<SatisOdemeSonucu> odemeler;

  @JsonKey(name: r'olusturmaZamaniUtc', required: true, includeIfNull: false)
  final DateTime olusturmaZamaniUtc;

  @JsonKey(name: r'tamamlanmaZamaniUtc', required: false, includeIfNull: false)
  final DateTime? tamamlanmaZamaniUtc;

  @JsonKey(name: r'iptalZamaniUtc', required: false, includeIfNull: false)
  final DateTime? iptalZamaniUtc;

  @JsonKey(name: r'tersZamaniUtc', required: false, includeIfNull: false)
  final DateTime? tersZamaniUtc;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is Satis &&
          other.satisId == satisId &&
          other.belgeNo == belgeNo &&
          other.durum == durum &&
          other.musteriId == musteriId &&
          other.genelToplam == genelToplam &&
          other.indirimTutari == indirimTutari &&
          other.indirimGerekcesi == indirimGerekcesi &&
          other.fiyatOnayKullaniciId == fiyatOnayKullaniciId &&
          other.tersSatisId == tersSatisId &&
          other.kalemler == kalemler &&
          other.odemeler == odemeler &&
          other.olusturmaZamaniUtc == olusturmaZamaniUtc &&
          other.tamamlanmaZamaniUtc == tamamlanmaZamaniUtc &&
          other.iptalZamaniUtc == iptalZamaniUtc &&
          other.tersZamaniUtc == tersZamaniUtc;

  @override
  int get hashCode =>
      satisId.hashCode +
      (belgeNo == null ? 0 : belgeNo.hashCode) +
      durum.hashCode +
      (musteriId == null ? 0 : musteriId.hashCode) +
      genelToplam.hashCode +
      indirimTutari.hashCode +
      (indirimGerekcesi == null ? 0 : indirimGerekcesi.hashCode) +
      (fiyatOnayKullaniciId == null ? 0 : fiyatOnayKullaniciId.hashCode) +
      (tersSatisId == null ? 0 : tersSatisId.hashCode) +
      kalemler.hashCode +
      odemeler.hashCode +
      olusturmaZamaniUtc.hashCode +
      (tamamlanmaZamaniUtc == null ? 0 : tamamlanmaZamaniUtc.hashCode) +
      (iptalZamaniUtc == null ? 0 : iptalZamaniUtc.hashCode) +
      (tersZamaniUtc == null ? 0 : tersZamaniUtc.hashCode);

  factory Satis.fromJson(Map<String, dynamic> json) => _$SatisFromJson(json);

  Map<String, dynamic> toJson() => _$SatisToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}
