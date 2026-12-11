//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:json_annotation/json_annotation.dart';

enum VadeAsimDilimi {
  @JsonValue(r'VADESI_GELMEMIS')
  VADESI_GELMEMIS(r'VADESI_GELMEMIS'),
  @JsonValue(r'GECIKME_1_30')
  gECIKME130(r'GECIKME_1_30'),
  @JsonValue(r'GECIKME_31_60')
  gECIKME3160(r'GECIKME_31_60'),
  @JsonValue(r'GECIKME_61_90')
  gECIKME6190(r'GECIKME_61_90'),
  @JsonValue(r'GECIKME_90_UZERI')
  gECIKME90UZERI(r'GECIKME_90_UZERI'),
  @JsonValue(r'unknown_default_open_api')
  unknownDefaultOpenApi(r'unknown_default_open_api');

  const VadeAsimDilimi(this.value);

  final String value;

  @override
  String toString() => value;
}
