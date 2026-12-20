import 'dart:convert';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:material_ui/material_ui.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:tup_api/tup_api.dart';
import 'package:tup_auth/tup_auth.dart';
import 'package:tup_mobile/main.dart';

class _SahteSunucu implements HttpClientAdapter {
  final istekler = <String>[];

  @override
  Future<ResponseBody> fetch(
    RequestOptions options,
    Stream<Uint8List>? requestStream,
    Future<void>? cancelFuture,
  ) async {
    istekler.add('${options.method} ${options.uri}');
    if (options.method == 'POST') {
      return ResponseBody.fromString(
        jsonEncode({
          'code': 'KIMLIK_DOGRULANAMADI',
          'message': 'x',
          'traceId': 't',
        }),
        401,
        headers: {
          Headers.contentTypeHeader: [Headers.jsonContentType],
        },
      );
    }
    throw StateError('beklenmeyen istek');
  }

  @override
  void close({bool force = false}) {}
}

void main() {
  testWidgets('sunucu adresi olmadan giris formu acilmaz', (tester) async {
    await tester.pumpWidget(const TupMobilUygulamasi(yonetici: null));

    expect(find.text('Sunucu adresi yapılandırılmadı'), findsOneWidget);
    expect(find.text('Giriş yap'), findsNothing);
  });

  testWidgets('mobil giris reddi yapilandirilmis sunucudan gelir', (
    tester,
  ) async {
    FlutterSecureStorage.setMockInitialValues({});
    final sunucu = _SahteSunucu();
    final dio = Dio(BaseOptions(baseUrl: 'https://api.ornek.test'))
      ..httpClientAdapter = sunucu;
    await tester.pumpWidget(
      TupMobilUygulamasi(yonetici: OturumYoneticisi(DefaultApi(dio))),
    );
    await tester.pumpAndSettle();

    expect(
      find.text('Mobil operasyon hesabınıza giriş yapın.'),
      findsOneWidget,
    );
    await tester.enterText(find.byType(TextField).at(0), 'k');
    await tester.enterText(find.byType(TextField).at(1), 'p');
    await tester.tap(find.text('Giriş yap'));
    await tester.pumpAndSettle();

    expect(find.text('Giriş tamamlanamadı'), findsOneWidget);
    expect(find.text('Oturum açık'), findsNothing);
    expect(sunucu.istekler, ['POST https://api.ornek.test/api/v1/oturumlar']);
  });
}
