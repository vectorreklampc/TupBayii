// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'bildirim.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

Bildirim _$BildirimFromJson(Map<String, dynamic> json) =>
    $checkedCreate('Bildirim', json, ($checkedConvert) {
      $checkKeys(
        json,
        requiredKeys: const [
          'bildirimId',
          'olayAdi',
          'baslik',
          'govde',
          'hedef',
          'durum',
          'kullaniciDurumu',
          'olusturmaZamani',
          'guncellemeZamani',
        ],
      );
      final val = Bildirim(
        bildirimId: $checkedConvert('bildirimId', (v) => v as String),
        olayAdi: $checkedConvert('olayAdi', (v) => v as String),
        baslik: $checkedConvert('baslik', (v) => v as String),
        govde: $checkedConvert('govde', (v) => v as String),
        hedef: $checkedConvert('hedef', (v) => v as String),
        durum: $checkedConvert(
          'durum',
          (v) => $enumDecode(
            _$BildirimDurumEnumEnumMap,
            v,
            unknownValue: BildirimDurumEnum.unknownDefaultOpenApi,
          ),
        ),
        kullaniciDurumu: $checkedConvert(
          'kullaniciDurumu',
          (v) => $enumDecode(
            _$BildirimKullaniciDurumuEnumEnumMap,
            v,
            unknownValue: BildirimKullaniciDurumuEnum.unknownDefaultOpenApi,
          ),
        ),
        olusturmaZamani: $checkedConvert(
          'olusturmaZamani',
          (v) => DateTime.parse(v as String),
        ),
        guncellemeZamani: $checkedConvert(
          'guncellemeZamani',
          (v) => DateTime.parse(v as String),
        ),
      );
      return val;
    });

Map<String, dynamic> _$BildirimToJson(Bildirim instance) => <String, dynamic>{
  'bildirimId': instance.bildirimId,
  'olayAdi': instance.olayAdi,
  'baslik': instance.baslik,
  'govde': instance.govde,
  'hedef': instance.hedef,
  'durum': _$BildirimDurumEnumEnumMap[instance.durum]!,
  'kullaniciDurumu':
      _$BildirimKullaniciDurumuEnumEnumMap[instance.kullaniciDurumu]!,
  'olusturmaZamani': instance.olusturmaZamani.toIso8601String(),
  'guncellemeZamani': instance.guncellemeZamani.toIso8601String(),
};

const _$BildirimDurumEnumEnumMap = {
  BildirimDurumEnum.planlandi: 'Planlandi',
  BildirimDurumEnum.gonderiliyor: 'Gonderiliyor',
  BildirimDurumEnum.iletildi: 'Iletildi',
  BildirimDurumEnum.susturuldu: 'Susturuldu',
  BildirimDurumEnum.karantina: 'Karantina',
  BildirimDurumEnum.unknownDefaultOpenApi: 'unknown_default_open_api',
};

const _$BildirimKullaniciDurumuEnumEnumMap = {
  BildirimKullaniciDurumuEnum.okunmadi: 'Okunmadi',
  BildirimKullaniciDurumuEnum.okundu: 'Okundu',
  BildirimKullaniciDurumuEnum.aksiyonAlindi: 'AksiyonAlindi',
  BildirimKullaniciDurumuEnum.unknownDefaultOpenApi: 'unknown_default_open_api',
};
