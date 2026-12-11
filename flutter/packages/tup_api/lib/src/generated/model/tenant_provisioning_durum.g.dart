// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'tenant_provisioning_durum.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

TenantProvisioningDurum _$TenantProvisioningDurumFromJson(
  Map<String, dynamic> json,
) => $checkedCreate('TenantProvisioningDurum', json, ($checkedConvert) {
  $checkKeys(
    json,
    requiredKeys: const [
      'isId',
      'tenantId',
      'durum',
      'denemeSayisi',
      'olusturmaZamani',
      'guncellemeZamani',
    ],
  );
  final val = TenantProvisioningDurum(
    isId: $checkedConvert('isId', (v) => v as String),
    tenantId: $checkedConvert('tenantId', (v) => v as String),
    durum: $checkedConvert(
      'durum',
      (v) => $enumDecode(
        _$TenantProvisioningDurumDurumEnumEnumMap,
        v,
        unknownValue: TenantProvisioningDurumDurumEnum.unknownDefaultOpenApi,
      ),
    ),
    denemeSayisi: $checkedConvert('denemeSayisi', (v) => (v as num).toInt()),
    sonHataKodu: $checkedConvert('sonHataKodu', (v) => v as String?),
    olusturmaZamani: $checkedConvert(
      'olusturmaZamani',
      (v) => DateTime.parse(v as String),
    ),
    guncellemeZamani: $checkedConvert(
      'guncellemeZamani',
      (v) => DateTime.parse(v as String),
    ),
  );
  return val;
});

Map<String, dynamic> _$TenantProvisioningDurumToJson(
  TenantProvisioningDurum instance,
) => <String, dynamic>{
  'isId': instance.isId,
  'tenantId': instance.tenantId,
  'durum': _$TenantProvisioningDurumDurumEnumEnumMap[instance.durum]!,
  'denemeSayisi': instance.denemeSayisi,
  'sonHataKodu': ?instance.sonHataKodu,
  'olusturmaZamani': instance.olusturmaZamani.toIso8601String(),
  'guncellemeZamani': instance.guncellemeZamani.toIso8601String(),
};

const _$TenantProvisioningDurumDurumEnumEnumMap = {
  TenantProvisioningDurumDurumEnum.kuyrukta: 'Kuyrukta',
  TenantProvisioningDurumDurumEnum.calisiyor: 'Calisiyor',
  TenantProvisioningDurumDurumEnum.hatali: 'Hatali',
  TenantProvisioningDurumDurumEnum.tamamlandi: 'Tamamlandi',
  TenantProvisioningDurumDurumEnum.basarisiz: 'Basarisiz',
  TenantProvisioningDurumDurumEnum.iptalEdildi: 'IptalEdildi',
  TenantProvisioningDurumDurumEnum.unknownDefaultOpenApi:
      'unknown_default_open_api',
};
