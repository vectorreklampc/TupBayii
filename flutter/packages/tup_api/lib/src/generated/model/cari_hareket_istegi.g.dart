// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'cari_hareket_istegi.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

CariHareketIstegi _$CariHareketIstegiFromJson(Map<String, dynamic> json) =>
    $checkedCreate('CariHareketIstegi', json, ($checkedConvert) {
      $checkKeys(json, requiredKeys: const ['turu', 'tutar']);
      final val = CariHareketIstegi(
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
      );
      return val;
    });

Map<String, dynamic> _$CariHareketIstegiToJson(CariHareketIstegi instance) =>
    <String, dynamic>{
      'turu': _$CariHareketTuruEnumMap[instance.turu]!,
      'tutar': instance.tutar.toJson(),
      'belgeNo': ?instance.belgeNo,
      'aciklama': ?instance.aciklama,
    };

const _$CariHareketTuruEnumMap = {
  CariHareketTuru.BORC: 'BORC',
  CariHareketTuru.ALACAK: 'ALACAK',
  CariHareketTuru.unknownDefaultOpenApi: 'unknown_default_open_api',
};
