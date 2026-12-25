//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:json_annotation/json_annotation.dart';

part 'kasa.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class Kasa {
  /// Returns a new [Kasa] instance.
  Kasa({
    required this.kasaId,

    required this.ad,

    required this.subeId,

    required this.subeAdi,
  });

  @JsonKey(name: r'kasaId', required: true, includeIfNull: false)
  final String kasaId;

  @JsonKey(name: r'ad', required: true, includeIfNull: false)
  final String ad;

  /// Kasanin bagli oldugu sube; satis isteginde kasaId ile birlikte gonderilir.
  @JsonKey(name: r'subeId', required: true, includeIfNull: false)
  final String subeId;

  @JsonKey(name: r'subeAdi', required: true, includeIfNull: false)
  final String subeAdi;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is Kasa &&
          other.kasaId == kasaId &&
          other.ad == ad &&
          other.subeId == subeId &&
          other.subeAdi == subeAdi;

  @override
  int get hashCode =>
      kasaId.hashCode + ad.hashCode + subeId.hashCode + subeAdi.hashCode;

  factory Kasa.fromJson(Map<String, dynamic> json) => _$KasaFromJson(json);

  Map<String, dynamic> toJson() => _$KasaToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}
