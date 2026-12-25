//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:json_annotation/json_annotation.dart';

part 'teslimat_performans_satiri.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class TeslimatPerformansSatiri {
  /// Returns a new [TeslimatPerformansSatiri] instance.
  TeslimatPerformansSatiri({
    required this.isGunu,

    required this.teslimEdilenAdet,

    required this.basarisizAdet,

    required this.kanitliTeslimatAdet,

    required this.alinanBosToplam,
  });

  @JsonKey(name: r'isGunu', required: true, includeIfNull: false)
  final DateTime isGunu;

  @JsonKey(name: r'teslimEdilenAdet', required: true, includeIfNull: false)
  final int teslimEdilenAdet;

  @JsonKey(name: r'basarisizAdet', required: true, includeIfNull: false)
  final int basarisizAdet;

  /// Basarili denemesinde alinan bos adet kaydi bulunan teslim edilmis teslimat sayisi.
  @JsonKey(name: r'kanitliTeslimatAdet', required: true, includeIfNull: false)
  final int kanitliTeslimatAdet;

  /// Kanitli teslimatlarda musteriden alinan bos tup toplami.
  @JsonKey(name: r'alinanBosToplam', required: true, includeIfNull: false)
  final int alinanBosToplam;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is TeslimatPerformansSatiri &&
          other.isGunu == isGunu &&
          other.teslimEdilenAdet == teslimEdilenAdet &&
          other.basarisizAdet == basarisizAdet &&
          other.kanitliTeslimatAdet == kanitliTeslimatAdet &&
          other.alinanBosToplam == alinanBosToplam;

  @override
  int get hashCode =>
      isGunu.hashCode +
      teslimEdilenAdet.hashCode +
      basarisizAdet.hashCode +
      kanitliTeslimatAdet.hashCode +
      alinanBosToplam.hashCode;

  factory TeslimatPerformansSatiri.fromJson(Map<String, dynamic> json) =>
      _$TeslimatPerformansSatiriFromJson(json);

  Map<String, dynamic> toJson() => _$TeslimatPerformansSatiriToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}
