// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'stok_rapor_satiri.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

StokRaporSatiri _$StokRaporSatiriFromJson(Map<String, dynamic> json) =>
    $checkedCreate('StokRaporSatiri', json, ($checkedConvert) {
      $checkKeys(
        json,
        requiredKeys: const [
          'lokasyonId',
          'lokasyonTuru',
          'tupTuruId',
          'doluAdet',
          'bosAdet',
        ],
      );
      final val = StokRaporSatiri(
        lokasyonId: $checkedConvert('lokasyonId', (v) => v as String),
        lokasyonTuru: $checkedConvert(
          'lokasyonTuru',
          (v) => $enumDecode(
            _$StokRaporSatiriLokasyonTuruEnumEnumMap,
            v,
            unknownValue: StokRaporSatiriLokasyonTuruEnum.unknownDefaultOpenApi,
          ),
        ),
        depoId: $checkedConvert('depoId', (v) => v as String?),
        aracId: $checkedConvert('aracId', (v) => v as String?),
        musteriId: $checkedConvert('musteriId', (v) => v as String?),
        tupTuruId: $checkedConvert('tupTuruId', (v) => v as String?),
        doluAdet: $checkedConvert('doluAdet', (v) => (v as num).toInt()),
        bosAdet: $checkedConvert('bosAdet', (v) => (v as num).toInt()),
      );
      return val;
    });

Map<String, dynamic> _$StokRaporSatiriToJson(StokRaporSatiri instance) =>
    <String, dynamic>{
      'lokasyonId': instance.lokasyonId,
      'lokasyonTuru':
          _$StokRaporSatiriLokasyonTuruEnumEnumMap[instance.lokasyonTuru]!,
      'depoId': ?instance.depoId,
      'aracId': ?instance.aracId,
      'musteriId': ?instance.musteriId,
      'tupTuruId': instance.tupTuruId,
      'doluAdet': instance.doluAdet,
      'bosAdet': instance.bosAdet,
    };

const _$StokRaporSatiriLokasyonTuruEnumEnumMap = {
  StokRaporSatiriLokasyonTuruEnum.depo: 'Depo',
  StokRaporSatiriLokasyonTuruEnum.arac: 'Arac',
  StokRaporSatiriLokasyonTuruEnum.musteri: 'Musteri',
  StokRaporSatiriLokasyonTuruEnum.unknownDefaultOpenApi:
      'unknown_default_open_api',
};
