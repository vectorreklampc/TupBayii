//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:json_annotation/json_annotation.dart';

part 'kurye_dispatch_satiri.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class KuryeDispatchSatiri {
  /// Returns a new [KuryeDispatchSatiri] instance.
  KuryeDispatchSatiri({
    required this.kuryeId,

    required this.atanmisAdet,

    required this.tamamlananAdet,

    required this.iptalAdet,

    required this.basarisizAdet,

    required this.basarisizDenemeAdet,
  });

  @JsonKey(name: r'kuryeId', required: true, includeIfNull: false)
  final String kuryeId;

  /// Atandi durumundaki aktif gorev sayisi; araliktan bagimsiz anlik deger.
  @JsonKey(name: r'atanmisAdet', required: true, includeIfNull: false)
  final int atanmisAdet;

  /// Aralikta tamamlanan gorev sayisi.
  @JsonKey(name: r'tamamlananAdet', required: true, includeIfNull: false)
  final int tamamlananAdet;

  /// Aralikta iptal edilen gorev sayisi.
  @JsonKey(name: r'iptalAdet', required: true, includeIfNull: false)
  final int iptalAdet;

  /// Aralikta basarisiz kapanan gorev sayisi.
  @JsonKey(name: r'basarisizAdet', required: true, includeIfNull: false)
  final int basarisizAdet;

  /// Aralikta basarisiz kapanan teslimat denemesi sayisi; gorev sonradan tamamlansa da sayilir.
  @JsonKey(name: r'basarisizDenemeAdet', required: true, includeIfNull: false)
  final int basarisizDenemeAdet;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is KuryeDispatchSatiri &&
          other.kuryeId == kuryeId &&
          other.atanmisAdet == atanmisAdet &&
          other.tamamlananAdet == tamamlananAdet &&
          other.iptalAdet == iptalAdet &&
          other.basarisizAdet == basarisizAdet &&
          other.basarisizDenemeAdet == basarisizDenemeAdet;

  @override
  int get hashCode =>
      kuryeId.hashCode +
      atanmisAdet.hashCode +
      tamamlananAdet.hashCode +
      iptalAdet.hashCode +
      basarisizAdet.hashCode +
      basarisizDenemeAdet.hashCode;

  factory KuryeDispatchSatiri.fromJson(Map<String, dynamic> json) =>
      _$KuryeDispatchSatiriFromJson(json);

  Map<String, dynamic> toJson() => _$KuryeDispatchSatiriToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}
