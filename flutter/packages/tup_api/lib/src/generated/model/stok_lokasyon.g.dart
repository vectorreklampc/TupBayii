// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'stok_lokasyon.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

StokLokasyon _$StokLokasyonFromJson(Map<String, dynamic> json) =>
    $checkedCreate('StokLokasyon', json, ($checkedConvert) {
      $checkKeys(json, requiredKeys: const ['stokLokasyonId', 'turu']);
      final val = StokLokasyon(
        stokLokasyonId: $checkedConvert('stokLokasyonId', (v) => v as String),
        turu: $checkedConvert(
          'turu',
          (v) => $enumDecode(
            _$StokLokasyonTuruEnumMap,
            v,
            unknownValue: StokLokasyonTuru.unknownDefaultOpenApi,
          ),
        ),
        depoId: $checkedConvert('depoId', (v) => v as String?),
        aracId: $checkedConvert('aracId', (v) => v as String?),
        musteriId: $checkedConvert('musteriId', (v) => v as String?),
      );
      return val;
    });

Map<String, dynamic> _$StokLokasyonToJson(StokLokasyon instance) =>
    <String, dynamic>{
      'stokLokasyonId': instance.stokLokasyonId,
      'turu': _$StokLokasyonTuruEnumMap[instance.turu]!,
      'depoId': ?instance.depoId,
      'aracId': ?instance.aracId,
      'musteriId': ?instance.musteriId,
    };

const _$StokLokasyonTuruEnumMap = {
  StokLokasyonTuru.DEPO: 'DEPO',
  StokLokasyonTuru.ARAC: 'ARAC',
  StokLokasyonTuru.MUSTERI: 'MUSTERI',
  StokLokasyonTuru.unknownDefaultOpenApi: 'unknown_default_open_api',
};
