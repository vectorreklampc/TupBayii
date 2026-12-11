// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'cari_hareket.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

CariHareket _$CariHareketFromJson(Map<String, dynamic> json) =>
    $checkedCreate('CariHareket', json, ($checkedConvert) {
      $checkKeys(
        json,
        requiredKeys: const [
          'hareketId',
          'musteriId',
          'turu',
          'tutar',
          'kayitZamaniUtc',
        ],
      );
      final val = CariHareket(
        hareketId: $checkedConvert('hareketId', (v) => v as String),
        musteriId: $checkedConvert('musteriId', (v) => v as String),
        turu: $checkedConvert(
          'turu',
          (v) => $enumDecode(
            _$CariHareketTuruEnumMap,
            v,
            unknownValue: CariHareketTuru.unknownDefaultOpenApi,
          ),
        ),
        tutar: $checkedConvert(
          'tutar',
          (v) => ParaTutari.fromJson(v as Map<String, dynamic>),
        ),
        belgeNo: $checkedConvert('belgeNo', (v) => v as String?),
        aciklama: $checkedConvert('aciklama', (v) => v as String?),
        vadeTarihi: $checkedConvert(
          'vadeTarihi',
          (v) => v == null ? null : DateTime.parse(v as String),
        ),
        vadeAsimDilimi: $checkedConvert(
          'vadeAsimDilimi',
          (v) => $enumDecodeNullable(
            _$VadeAsimDilimiEnumMap,
            v,
            unknownValue: VadeAsimDilimi.unknownDefaultOpenApi,
          ),
        ),
        tersKayitId: $checkedConvert('tersKayitId', (v) => v as String?),
        kayitZamaniUtc: $checkedConvert(
          'kayitZamaniUtc',
          (v) => DateTime.parse(v as String),
        ),
      );
      return val;
    });

Map<String, dynamic> _$CariHareketToJson(CariHareket instance) =>
    <String, dynamic>{
      'hareketId': instance.hareketId,
      'musteriId': instance.musteriId,
      'turu': _$CariHareketTuruEnumMap[instance.turu]!,
      'tutar': instance.tutar.toJson(),
      'belgeNo': ?instance.belgeNo,
      'aciklama': ?instance.aciklama,
      'vadeTarihi': ?instance.vadeTarihi?.toIso8601String(),
      'vadeAsimDilimi': ?_$VadeAsimDilimiEnumMap[instance.vadeAsimDilimi],
      'tersKayitId': ?instance.tersKayitId,
      'kayitZamaniUtc': instance.kayitZamaniUtc.toIso8601String(),
    };

const _$CariHareketTuruEnumMap = {
  CariHareketTuru.BORC: 'BORC',
  CariHareketTuru.ALACAK: 'ALACAK',
  CariHareketTuru.unknownDefaultOpenApi: 'unknown_default_open_api',
};

const _$VadeAsimDilimiEnumMap = {
  VadeAsimDilimi.VADESI_GELMEMIS: 'VADESI_GELMEMIS',
  VadeAsimDilimi.gECIKME130: 'GECIKME_1_30',
  VadeAsimDilimi.gECIKME3160: 'GECIKME_31_60',
  VadeAsimDilimi.gECIKME6190: 'GECIKME_61_90',
  VadeAsimDilimi.gECIKME90UZERI: 'GECIKME_90_UZERI',
  VadeAsimDilimi.unknownDefaultOpenApi: 'unknown_default_open_api',
};
