//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:json_annotation/json_annotation.dart';

part 'tenant_provisioning_durum.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class TenantProvisioningDurum {
  /// Returns a new [TenantProvisioningDurum] instance.
  TenantProvisioningDurum({
    required this.isId,

    required this.tenantId,

    required this.durum,

    required this.denemeSayisi,

    this.sonHataKodu,

    required this.olusturmaZamani,

    required this.guncellemeZamani,
  });

  @JsonKey(name: r'isId', required: true, includeIfNull: false)
  final String isId;

  @JsonKey(name: r'tenantId', required: true, includeIfNull: false)
  final String tenantId;

  @JsonKey(
    name: r'durum',
    required: true,
    includeIfNull: false,
    unknownEnumValue: TenantProvisioningDurumDurumEnum.unknownDefaultOpenApi,
  )
  final TenantProvisioningDurumDurumEnum durum;

  // minimum: 0
  @JsonKey(name: r'denemeSayisi', required: true, includeIfNull: false)
  final int denemeSayisi;

  @JsonKey(name: r'sonHataKodu', required: false, includeIfNull: false)
  final String? sonHataKodu;

  @JsonKey(name: r'olusturmaZamani', required: true, includeIfNull: false)
  final DateTime olusturmaZamani;

  @JsonKey(name: r'guncellemeZamani', required: true, includeIfNull: false)
  final DateTime guncellemeZamani;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is TenantProvisioningDurum &&
          other.isId == isId &&
          other.tenantId == tenantId &&
          other.durum == durum &&
          other.denemeSayisi == denemeSayisi &&
          other.sonHataKodu == sonHataKodu &&
          other.olusturmaZamani == olusturmaZamani &&
          other.guncellemeZamani == guncellemeZamani;

  @override
  int get hashCode =>
      isId.hashCode +
      tenantId.hashCode +
      durum.hashCode +
      denemeSayisi.hashCode +
      (sonHataKodu == null ? 0 : sonHataKodu.hashCode) +
      olusturmaZamani.hashCode +
      guncellemeZamani.hashCode;

  factory TenantProvisioningDurum.fromJson(Map<String, dynamic> json) =>
      _$TenantProvisioningDurumFromJson(json);

  Map<String, dynamic> toJson() => _$TenantProvisioningDurumToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}

enum TenantProvisioningDurumDurumEnum {
  @JsonValue(r'Kuyrukta')
  kuyrukta(r'Kuyrukta'),
  @JsonValue(r'Calisiyor')
  calisiyor(r'Calisiyor'),
  @JsonValue(r'Hatali')
  hatali(r'Hatali'),
  @JsonValue(r'Tamamlandi')
  tamamlandi(r'Tamamlandi'),
  @JsonValue(r'Basarisiz')
  basarisiz(r'Basarisiz'),
  @JsonValue(r'IptalEdildi')
  iptalEdildi(r'IptalEdildi'),
  @JsonValue(r'unknown_default_open_api')
  unknownDefaultOpenApi(r'unknown_default_open_api');

  const TenantProvisioningDurumDurumEnum(this.value);

  final String value;

  @override
  String toString() => value;
}
