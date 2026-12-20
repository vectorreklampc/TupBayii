// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'satis_tamamlama_istegi.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

SatisTamamlamaIstegi _$SatisTamamlamaIstegiFromJson(
  Map<String, dynamic> json,
) => $checkedCreate('SatisTamamlamaIstegi', json, ($checkedConvert) {
  $checkKeys(json, requiredKeys: const ['kalemler']);
  final val = SatisTamamlamaIstegi(
    taslak: $checkedConvert('taslak', (v) => v as bool? ?? false),
    musteriId: $checkedConvert('musteriId', (v) => v as String?),
    aracLokasyonId: $checkedConvert('aracLokasyonId', (v) => v as String?),
    musteriLokasyonId: $checkedConvert(
      'musteriLokasyonId',
      (v) => v as String?,
    ),
    kalemler: $checkedConvert(
      'kalemler',
      (v) => (v as List<dynamic>)
          .map((e) => SatisKalemiIstegi.fromJson(e as Map<String, dynamic>))
          .toList(),
    ),
    odemeler: $checkedConvert(
      'odemeler',
      (v) => (v as List<dynamic>?)
          ?.map((e) => SatisOdemeIstegi.fromJson(e as Map<String, dynamic>))
          .toList(),
    ),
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

Map<String, dynamic> _$SatisTamamlamaIstegiToJson(
  SatisTamamlamaIstegi instance,
) => <String, dynamic>{
  'taslak': ?instance.taslak,
  'musteriId': ?instance.musteriId,
  'aracLokasyonId': ?instance.aracLokasyonId,
  'musteriLokasyonId': ?instance.musteriLokasyonId,
  'kalemler': instance.kalemler.map((e) => e.toJson()).toList(),
  'odemeler': ?instance.odemeler?.map((e) => e.toJson()).toList(),
  'indirimTutari': ?instance.indirimTutari?.toJson(),
  'indirimGerekcesi': ?instance.indirimGerekcesi,
  'fiyatOnayKullaniciId': ?instance.fiyatOnayKullaniciId,
  'kasaId': ?instance.kasaId,
  'subeId': ?instance.subeId,
};
