// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'satis_ters_istegi.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

SatisTersIstegi _$SatisTersIstegiFromJson(Map<String, dynamic> json) =>
    $checkedCreate('SatisTersIstegi', json, ($checkedConvert) {
      final val = SatisTersIstegi(
        fiyatOnayKullaniciId: $checkedConvert(
          'fiyatOnayKullaniciId',
          (v) => v as String?,
        ),
      );
      return val;
    });

Map<String, dynamic> _$SatisTersIstegiToJson(SatisTersIstegi instance) =>
    <String, dynamic>{'fiyatOnayKullaniciId': ?instance.fiyatOnayKullaniciId};
