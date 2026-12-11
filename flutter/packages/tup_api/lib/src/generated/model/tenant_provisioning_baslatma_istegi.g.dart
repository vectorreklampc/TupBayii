// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'tenant_provisioning_baslatma_istegi.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

TenantProvisioningBaslatmaIstegi _$TenantProvisioningBaslatmaIstegiFromJson(
  Map<String, dynamic> json,
) =>
    $checkedCreate('TenantProvisioningBaslatmaIstegi', json, ($checkedConvert) {
      $checkKeys(
        json,
        requiredKeys: const ['sunucu', 'port', 'veritabaniAdi', 'kullaniciAdi'],
      );
      final val = TenantProvisioningBaslatmaIstegi(
        sunucu: $checkedConvert('sunucu', (v) => v as String),
        port: $checkedConvert('port', (v) => (v as num).toInt()),
        veritabaniAdi: $checkedConvert('veritabaniAdi', (v) => v as String),
        kullaniciAdi: $checkedConvert('kullaniciAdi', (v) => v as String),
      );
      return val;
    });

Map<String, dynamic> _$TenantProvisioningBaslatmaIstegiToJson(
  TenantProvisioningBaslatmaIstegi instance,
) => <String, dynamic>{
  'sunucu': instance.sunucu,
  'port': instance.port,
  'veritabaniAdi': instance.veritabaniAdi,
  'kullaniciAdi': instance.kullaniciAdi,
};
