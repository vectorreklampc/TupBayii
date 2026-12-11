// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'parola_degistirme_istegi.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

ParolaDegistirmeIstegi _$ParolaDegistirmeIstegiFromJson(
  Map<String, dynamic> json,
) => $checkedCreate('ParolaDegistirmeIstegi', json, ($checkedConvert) {
  $checkKeys(json, requiredKeys: const ['mevcutParola', 'yeniParola']);
  final val = ParolaDegistirmeIstegi(
    mevcutParola: $checkedConvert('mevcutParola', (v) => v as String),
    yeniParola: $checkedConvert('yeniParola', (v) => v as String),
  );
  return val;
});

Map<String, dynamic> _$ParolaDegistirmeIstegiToJson(
  ParolaDegistirmeIstegi instance,
) => <String, dynamic>{
  'mevcutParola': instance.mevcutParola,
  'yeniParola': instance.yeniParola,
};
