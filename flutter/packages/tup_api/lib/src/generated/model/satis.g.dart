// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'satis.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

Satis _$SatisFromJson(Map<String, dynamic> json) =>
    $checkedCreate('Satis', json, ($checkedConvert) {
      $checkKeys(
        json,
        requiredKeys: const [
          'satisId',
          'durum',
          'genelToplam',
          'indirimTutari',
          'kalemler',
          'odemeler',
          'olusturmaZamaniUtc',
        ],
      );
      final val = Satis(
        satisId: $checkedConvert('satisId', (v) => v as String),
        belgeNo: $checkedConvert('belgeNo', (v) => v as String?),
        durum: $checkedConvert(
          'durum',
          (v) => $enumDecode(
            _$SatisDurumuEnumMap,
            v,
            unknownValue: SatisDurumu.unknownDefaultOpenApi,
          ),
        ),
        musteriId: $checkedConvert('musteriId', (v) => v as String?),
        genelToplam: $checkedConvert(
          'genelToplam',
          (v) => ParaTutari.fromJson(v as Map<String, dynamic>),
        ),
        indirimTutari: $checkedConvert(
          'indirimTutari',
          (v) => ParaTutari.fromJson(v as Map<String, dynamic>),
        ),
        indirimGerekcesi: $checkedConvert(
          'indirimGerekcesi',
          (v) => v as String?,
        ),
        fiyatOnayKullaniciId: $checkedConvert(
          'fiyatOnayKullaniciId',
          (v) => v as String?,
        ),
        tersSatisId: $checkedConvert('tersSatisId', (v) => v as String?),
        kalemler: $checkedConvert(
          'kalemler',
          (v) => (v as List<dynamic>)
              .map((e) => SatisKalemiSonucu.fromJson(e as Map<String, dynamic>))
              .toList(),
        ),
        odemeler: $checkedConvert(
          'odemeler',
          (v) => (v as List<dynamic>)
              .map((e) => SatisOdemeSonucu.fromJson(e as Map<String, dynamic>))
              .toList(),
        ),
        olusturmaZamaniUtc: $checkedConvert(
          'olusturmaZamaniUtc',
          (v) => DateTime.parse(v as String),
        ),
        tamamlanmaZamaniUtc: $checkedConvert(
          'tamamlanmaZamaniUtc',
          (v) => v == null ? null : DateTime.parse(v as String),
        ),
        iptalZamaniUtc: $checkedConvert(
          'iptalZamaniUtc',
          (v) => v == null ? null : DateTime.parse(v as String),
        ),
        tersZamaniUtc: $checkedConvert(
          'tersZamaniUtc',
          (v) => v == null ? null : DateTime.parse(v as String),
        ),
      );
      return val;
    });

Map<String, dynamic> _$SatisToJson(Satis instance) => <String, dynamic>{
  'satisId': instance.satisId,
  'belgeNo': ?instance.belgeNo,
  'durum': _$SatisDurumuEnumMap[instance.durum]!,
  'musteriId': ?instance.musteriId,
  'genelToplam': instance.genelToplam.toJson(),
  'indirimTutari': instance.indirimTutari.toJson(),
  'indirimGerekcesi': ?instance.indirimGerekcesi,
  'fiyatOnayKullaniciId': ?instance.fiyatOnayKullaniciId,
  'tersSatisId': ?instance.tersSatisId,
  'kalemler': instance.kalemler.map((e) => e.toJson()).toList(),
  'odemeler': instance.odemeler.map((e) => e.toJson()).toList(),
  'olusturmaZamaniUtc': instance.olusturmaZamaniUtc.toIso8601String(),
  'tamamlanmaZamaniUtc': ?instance.tamamlanmaZamaniUtc?.toIso8601String(),
  'iptalZamaniUtc': ?instance.iptalZamaniUtc?.toIso8601String(),
  'tersZamaniUtc': ?instance.tersZamaniUtc?.toIso8601String(),
};

const _$SatisDurumuEnumMap = {
  SatisDurumu.TASLAK: 'TASLAK',
  SatisDurumu.TAMAMLANDI: 'TAMAMLANDI',
  SatisDurumu.IPTAL: 'IPTAL',
  SatisDurumu.TERS: 'TERS',
  SatisDurumu.unknownDefaultOpenApi: 'unknown_default_open_api',
};
