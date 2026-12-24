// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'kasa_gunluk_rapor_satiri.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

KasaGunlukRaporSatiri _$KasaGunlukRaporSatiriFromJson(
  Map<String, dynamic> json,
) => $checkedCreate('KasaGunlukRaporSatiri', json, ($checkedConvert) {
  $checkKeys(
    json,
    requiredKeys: const [
      'kasaId',
      'kasaAdi',
      'isGunu',
      'nakitGiris',
      'nakitCikis',
      'kartNet',
      'bankaNet',
      'sayimFarki',
      'hareketSayisi',
      'gunSonuDurumu',
      'sayilanTutar',
      'beklenenTutar',
      'fark',
    ],
  );
  final val = KasaGunlukRaporSatiri(
    kasaId: $checkedConvert('kasaId', (v) => v as String),
    kasaAdi: $checkedConvert('kasaAdi', (v) => v as String),
    isGunu: $checkedConvert('isGunu', (v) => DateTime.parse(v as String)),
    nakitGiris: $checkedConvert(
      'nakitGiris',
      (v) => ParaTutari.fromJson(v as Map<String, dynamic>),
    ),
    nakitCikis: $checkedConvert(
      'nakitCikis',
      (v) => ParaTutari.fromJson(v as Map<String, dynamic>),
    ),
    kartNet: $checkedConvert(
      'kartNet',
      (v) => ParaTutari.fromJson(v as Map<String, dynamic>),
    ),
    bankaNet: $checkedConvert(
      'bankaNet',
      (v) => ParaTutari.fromJson(v as Map<String, dynamic>),
    ),
    sayimFarki: $checkedConvert(
      'sayimFarki',
      (v) => ParaTutari.fromJson(v as Map<String, dynamic>),
    ),
    hareketSayisi: $checkedConvert('hareketSayisi', (v) => (v as num).toInt()),
    gunSonuDurumu: $checkedConvert(
      'gunSonuDurumu',
      (v) => $enumDecodeNullable(
        _$GunSonuDurumuEnumMap,
        v,
        unknownValue: GunSonuDurumu.unknownDefaultOpenApi,
      ),
    ),
    sayilanTutar: $checkedConvert(
      'sayilanTutar',
      (v) => v == null ? null : ParaTutari.fromJson(v as Map<String, dynamic>),
    ),
    beklenenTutar: $checkedConvert(
      'beklenenTutar',
      (v) => v == null ? null : ParaTutari.fromJson(v as Map<String, dynamic>),
    ),
    fark: $checkedConvert(
      'fark',
      (v) => v == null ? null : ParaTutari.fromJson(v as Map<String, dynamic>),
    ),
  );
  return val;
});

Map<String, dynamic> _$KasaGunlukRaporSatiriToJson(
  KasaGunlukRaporSatiri instance,
) => <String, dynamic>{
  'kasaId': instance.kasaId,
  'kasaAdi': instance.kasaAdi,
  'isGunu': instance.isGunu.toIso8601String(),
  'nakitGiris': instance.nakitGiris.toJson(),
  'nakitCikis': instance.nakitCikis.toJson(),
  'kartNet': instance.kartNet.toJson(),
  'bankaNet': instance.bankaNet.toJson(),
  'sayimFarki': instance.sayimFarki.toJson(),
  'hareketSayisi': instance.hareketSayisi,
  'gunSonuDurumu': _$GunSonuDurumuEnumMap[instance.gunSonuDurumu],
  'sayilanTutar': instance.sayilanTutar?.toJson(),
  'beklenenTutar': instance.beklenenTutar?.toJson(),
  'fark': instance.fark?.toJson(),
};

const _$GunSonuDurumuEnumMap = {
  GunSonuDurumu.ACIK: 'ACIK',
  GunSonuDurumu.FARK_ONAYI_BEKLIYOR: 'FARK_ONAYI_BEKLIYOR',
  GunSonuDurumu.KAPALI: 'KAPALI',
  GunSonuDurumu.unknownDefaultOpenApi: 'unknown_default_open_api',
};
