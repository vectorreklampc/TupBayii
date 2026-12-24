// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'cari_bakiye_rapor_satiri.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

CariBakiyeRaporSatiri _$CariBakiyeRaporSatiriFromJson(
  Map<String, dynamic> json,
) => $checkedCreate('CariBakiyeRaporSatiri', json, ($checkedConvert) {
  $checkKeys(
    json,
    requiredKeys: const [
      'musteriId',
      'borcToplam',
      'alacakToplam',
      'netBakiye',
      'acikBorc',
    ],
  );
  final val = CariBakiyeRaporSatiri(
    musteriId: $checkedConvert('musteriId', (v) => v as String),
    borcToplam: $checkedConvert(
      'borcToplam',
      (v) => ParaTutari.fromJson(v as Map<String, dynamic>),
    ),
    alacakToplam: $checkedConvert(
      'alacakToplam',
      (v) => ParaTutari.fromJson(v as Map<String, dynamic>),
    ),
    netBakiye: $checkedConvert(
      'netBakiye',
      (v) => ParaTutari.fromJson(v as Map<String, dynamic>),
    ),
    acikBorc: $checkedConvert(
      'acikBorc',
      (v) => CariAcikBorcKirilimi.fromJson(v as Map<String, dynamic>),
    ),
  );
  return val;
});

Map<String, dynamic> _$CariBakiyeRaporSatiriToJson(
  CariBakiyeRaporSatiri instance,
) => <String, dynamic>{
  'musteriId': instance.musteriId,
  'borcToplam': instance.borcToplam.toJson(),
  'alacakToplam': instance.alacakToplam.toJson(),
  'netBakiye': instance.netBakiye.toJson(),
  'acikBorc': instance.acikBorc.toJson(),
};
