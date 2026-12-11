// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'parola_degistirme_yaniti.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

ParolaDegistirmeYaniti _$ParolaDegistirmeYanitiFromJson(
  Map<String, dynamic> json,
) => $checkedCreate('ParolaDegistirmeYaniti', json, ($checkedConvert) {
  $checkKeys(json, requiredKeys: const ['degistirmeZamaniUtc']);
  final val = ParolaDegistirmeYaniti(
    degistirmeZamaniUtc: $checkedConvert(
      'degistirmeZamaniUtc',
      (v) => DateTime.parse(v as String),
    ),
  );
  return val;
});

Map<String, dynamic> _$ParolaDegistirmeYanitiToJson(
  ParolaDegistirmeYaniti instance,
) => <String, dynamic>{
  'degistirmeZamaniUtc': instance.degistirmeZamaniUtc.toIso8601String(),
};
