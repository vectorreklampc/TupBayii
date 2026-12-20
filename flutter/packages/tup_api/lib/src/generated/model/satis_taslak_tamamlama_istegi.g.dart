// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'satis_taslak_tamamlama_istegi.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

SatisTaslakTamamlamaIstegi _$SatisTaslakTamamlamaIstegiFromJson(
  Map<String, dynamic> json,
) => $checkedCreate('SatisTaslakTamamlamaIstegi', json, ($checkedConvert) {
  $checkKeys(json, requiredKeys: const ['aracLokasyonId', 'musteriLokasyonId']);
  final val = SatisTaslakTamamlamaIstegi(
    aracLokasyonId: $checkedConvert('aracLokasyonId', (v) => v as String),
    musteriLokasyonId: $checkedConvert('musteriLokasyonId', (v) => v as String),
    indirimTutari: $checkedConvert(
      'indirimTutari',
      (v) => v == null ? null : ParaTutari.fromJson(v as Map<String, dynamic>),
    ),
    indirimGerekcesi: $checkedConvert('indirimGerekcesi', (v) => v as String?),
    fiyatOnayKullaniciId: $checkedConvert(
      'fiyatOnayKullaniciId',
      (v) => v as String?,
    ),
    kasaId: $checkedConvert('kasaId', (v) => v as String?),
    subeId: $checkedConvert('subeId', (v) => v as String?),
  );
  return val;
});

Map<String, dynamic> _$SatisTaslakTamamlamaIstegiToJson(
  SatisTaslakTamamlamaIstegi instance,
) => <String, dynamic>{
  'aracLokasyonId': instance.aracLokasyonId,
  'musteriLokasyonId': instance.musteriLokasyonId,
  'indirimTutari': ?instance.indirimTutari?.toJson(),
  'indirimGerekcesi': ?instance.indirimGerekcesi,
  'fiyatOnayKullaniciId': ?instance.fiyatOnayKullaniciId,
  'kasaId': ?instance.kasaId,
  'subeId': ?instance.subeId,
};
