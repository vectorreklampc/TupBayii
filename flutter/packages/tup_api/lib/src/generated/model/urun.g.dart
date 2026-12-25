// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'urun.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

Urun _$UrunFromJson(Map<String, dynamic> json) =>
    $checkedCreate('Urun', json, ($checkedConvert) {
      $checkKeys(
        json,
        requiredKeys: const [
          'urunId',
          'ad',
          'turu',
          'birim',
          'barkod',
          'ozellik',
          'gorselAnahtari',
          'tupTuruId',
          'birimFiyat',
        ],
      );
      final val = Urun(
        urunId: $checkedConvert('urunId', (v) => v as String),
        ad: $checkedConvert('ad', (v) => v as String),
        turu: $checkedConvert(
          'turu',
          (v) => $enumDecode(
            _$UrunTuruEnumMap,
            v,
            unknownValue: UrunTuru.unknownDefaultOpenApi,
          ),
        ),
        birim: $checkedConvert(
          'birim',
          (v) => $enumDecode(
            _$UrunBirimiEnumMap,
            v,
            unknownValue: UrunBirimi.unknownDefaultOpenApi,
          ),
        ),
        barkod: $checkedConvert('barkod', (v) => v as String?),
        ozellik: $checkedConvert('ozellik', (v) => v as String?),
        gorselAnahtari: $checkedConvert('gorselAnahtari', (v) => v as String?),
        tupTuruId: $checkedConvert('tupTuruId', (v) => v as String?),
        birimFiyat: $checkedConvert(
          'birimFiyat',
          (v) =>
              v == null ? null : ParaTutari.fromJson(v as Map<String, dynamic>),
        ),
      );
      return val;
    });

Map<String, dynamic> _$UrunToJson(Urun instance) => <String, dynamic>{
  'urunId': instance.urunId,
  'ad': instance.ad,
  'turu': _$UrunTuruEnumMap[instance.turu]!,
  'birim': _$UrunBirimiEnumMap[instance.birim]!,
  'barkod': instance.barkod,
  'ozellik': instance.ozellik,
  'gorselAnahtari': instance.gorselAnahtari,
  'tupTuruId': instance.tupTuruId,
  'birimFiyat': instance.birimFiyat?.toJson(),
};

const _$UrunTuruEnumMap = {
  UrunTuru.TUP: 'TUP',
  UrunTuru.DIGER: 'DIGER',
  UrunTuru.unknownDefaultOpenApi: 'unknown_default_open_api',
};

const _$UrunBirimiEnumMap = {
  UrunBirimi.ADET: 'ADET',
  UrunBirimi.KILOGRAM: 'KILOGRAM',
  UrunBirimi.METRE: 'METRE',
  UrunBirimi.LITRE: 'LITRE',
  UrunBirimi.PAKET: 'PAKET',
  UrunBirimi.unknownDefaultOpenApi: 'unknown_default_open_api',
};
