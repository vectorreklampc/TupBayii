import 'dart:convert';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:tup_api/tup_api.dart';
import 'package:tup_auth/tup_auth.dart';
import 'package:tup_desktop/main.dart';

class _SahteSunucu implements HttpClientAdapter {
  final istekler = <String>[];

  @override
  Future<ResponseBody> fetch(
    RequestOptions options,
    Stream<Uint8List>? requestStream,
    Future<void>? cancelFuture,
  ) async {
    istekler.add('${options.method} ${options.uri}');
    final simdi = DateTime.now().toUtc();
    final govde = options.method == 'POST'
        ? {
            'oturumId': '11111111-1111-4111-8111-111111111111',
            'accessToken': 'sentetik-erisim-tokeni',
            'tokenType': 'Bearer',
            'sonaErmeZamaniUtc': simdi
                .add(const Duration(hours: 8))
                .toIso8601String(),
          }
        : {
            'oturumId': '11111111-1111-4111-8111-111111111111',
            'sonlandirmaZamaniUtc': simdi.toIso8601String(),
          };
    return ResponseBody.fromString(
      jsonEncode(govde),
      options.method == 'POST' ? 201 : 200,
      headers: {
        Headers.contentTypeHeader: [Headers.jsonContentType],
      },
    );
  }

  @override
  void close({bool force = false}) {}
}

void main() {
  testWidgets('sunucu adresi olmadan giris formu acilmaz', (tester) async {
    await tester.pumpWidget(const TupMasaustuUygulamasi(yonetici: null));

    expect(find.text('Sunucu adresi yapılandırılmadı'), findsOneWidget);
    expect(find.text('Giriş yap'), findsNothing);
  });

  testWidgets('masaustu giris ve cikis yapilandirilmis sunucuya gider', (
    tester,
  ) async {
    FlutterSecureStorage.setMockInitialValues({});
    final sunucu = _SahteSunucu();
    final dio = Dio(BaseOptions(baseUrl: 'https://api.ornek.test'))
      ..httpClientAdapter = sunucu;
    await tester.pumpWidget(
      TupMasaustuUygulamasi(yonetici: OturumYoneticisi(DefaultApi(dio))),
    );
    await tester.pumpAndSettle();

    expect(find.text('İşletme hesabınızla giriş yapın.'), findsOneWidget);
    await tester.enterText(find.byType(TextField).at(0), 'k');
    await tester.enterText(find.byType(TextField).at(1), 'p');
    await tester.tap(find.text('Giriş yap'));
    await tester.pumpAndSettle();
    expect(find.text('Oturum açık'), findsOneWidget);

    await tester.tap(find.text('Çıkış yap'));
    await tester.pumpAndSettle();
    expect(find.text('Oturum kapatıldı'), findsOneWidget);
    expect(sunucu.istekler, [
      'POST https://api.ornek.test/api/v1/oturumlar',
      'DELETE https://api.ornek.test/api/v1/oturumlar/mevcut',
    ]);
  });
}
