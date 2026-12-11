//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:json_annotation/json_annotation.dart';

part 'tenant_provisioning_baslatma_istegi.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class TenantProvisioningBaslatmaIstegi {
  /// Returns a new [TenantProvisioningBaslatmaIstegi] instance.
  TenantProvisioningBaslatmaIstegi({
    required this.sunucu,

    required this.port,

    required this.veritabaniAdi,

    required this.kullaniciAdi,
  });

  /// Hedef PostgreSQL sunucu adresi; bosluk ve kontrol karakteri icermez.
  @JsonKey(name: r'sunucu', required: true, includeIfNull: false)
  final String sunucu;

  // minimum: 1
  // maximum: 65535
  @JsonKey(name: r'port', required: true, includeIfNull: false)
  final int port;

  /// Olusturulacak fiziksel tenant veritabani adi.
  @JsonKey(name: r'veritabaniAdi', required: true, includeIfNull: false)
  final String veritabaniAdi;

  /// Tenant runtime rol adi. Parola/secret istekte tasinmaz; referansi sunucuda tenants/{tenantId}/db olarak turetilir.
  @JsonKey(name: r'kullaniciAdi', required: true, includeIfNull: false)
  final String kullaniciAdi;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is TenantProvisioningBaslatmaIstegi &&
          other.sunucu == sunucu &&
          other.port == port &&
          other.veritabaniAdi == veritabaniAdi &&
          other.kullaniciAdi == kullaniciAdi;

  @override
  int get hashCode =>
      sunucu.hashCode +
      port.hashCode +
      veritabaniAdi.hashCode +
      kullaniciAdi.hashCode;

  factory TenantProvisioningBaslatmaIstegi.fromJson(
    Map<String, dynamic> json,
  ) => _$TenantProvisioningBaslatmaIstegiFromJson(json);

  Map<String, dynamic> toJson() =>
      _$TenantProvisioningBaslatmaIstegiToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}
