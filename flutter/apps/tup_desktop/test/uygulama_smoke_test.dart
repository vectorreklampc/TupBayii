import 'dart:convert';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:material_ui/material_ui.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:tup_api/tup_api.dart';
import 'package:tup_auth/tup_auth.dart';
import 'package:tup_desktop/main.dart';

import 'sahte_bekleyenler.dart';

class _SahteSunucu implements HttpClientAdapter {
  final istekler = <String>[];

  static const _sayfalama = {
    'page': 1,
    'pageSize': 100,
    'totalItems': 1,
    'totalPages': 1,
  };

  @override
  Future<ResponseBody> fetch(
    RequestOptions options,
    Stream<Uint8List>? requestStream,
    Future<void>? cancelFuture,
  ) async {
    istekler.add('${options.method} ${options.uri}');
    final simdi = DateTime.now().toUtc();
    final yol = '${options.method} ${options.uri.path}';
    final govde = switch (yol) {
      'POST /api/v1/oturumlar' => {
        'oturumId': '11111111-1111-4111-8111-111111111111',
        'accessToken': 'sentetik-erisim-tokeni',
        'tokenType': 'Bearer',
        'sonaErmeZamaniUtc': simdi
            .add(const Duration(hours: 8))
            .toIso8601String(),
      },
      'GET /api/v1/tup-turleri' => {
        'data': [
          {
            'tupTuruId': 'tur-1',
            'ad': '12 KG Ev Tüpü',
            'marka': 'X',
            'kapasiteKg': 12,
          },
        ],
        'pagination': _sayfalama,
      },
      'GET /api/v1/stok-lokasyonlar' => {
        'data': [
          {'stokLokasyonId': 'lok-arac', 'turu': 'ARAC', 'aracId': 'arac-1'},
        ],
        'pagination': _sayfalama,
      },
      'GET /api/v1/kasalar' => {
        'data': [
          {
            'kasaId': 'kasa-1',
            'ad': 'Kasa 01',
            'subeId': 'sube-1',
            'subeAdi': 'Merkez Şube',
          },
        ],
        'pagination': _sayfalama,
      },
      'GET /api/v1/oturumlar/mevcut' => {
        'oturumId': '11111111-1111-4111-8111-111111111111',
        'kullaniciId': '12345678-9abc-4ef0-9234-56789abcdef0',
        'sonaErmeZamaniUtc': simdi
            .add(const Duration(hours: 8))
            .toIso8601String(),
      },
      _ => {
        'oturumId': '11111111-1111-4111-8111-111111111111',
        'sonlandirmaZamaniUtc': simdi.toIso8601String(),
      },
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
    await tester.pumpWidget(
      TupMasaustuUygulamasi(yonetici: null, bekleyenler: SahteBekleyenler()),
    );

    expect(find.text('Sunucu adresi yapılandırılmadı'), findsOneWidget);
    expect(find.text('Giriş yap'), findsNothing);
  });

  testWidgets('masaustu giris ve cikis yapilandirilmis sunucuya gider', (
    tester,
  ) async {
    FlutterSecureStorage.setMockInitialValues({});
    tester.view.physicalSize = const Size(1600, 900);
    tester.view.devicePixelRatio = 1.0;
    addTearDown(tester.view.reset);
    final sunucu = _SahteSunucu();
    final dio = Dio(BaseOptions(baseUrl: 'https://api.ornek.test'))
      ..httpClientAdapter = sunucu;
    await tester.pumpWidget(
      TupMasaustuUygulamasi(
        yonetici: OturumYoneticisi(DefaultApi(dio)),
        bekleyenler: SahteBekleyenler(),
      ),
    );
    await tester.pumpAndSettle();

    expect(find.text('İşletme hesabınızla giriş yapın.'), findsOneWidget);
    await tester.enterText(find.byType(TextField).at(0), 'k');
    await tester.enterText(find.byType(TextField).at(1), 'p');
    await tester.tap(find.text('Giriş yap'));
    await tester.pumpAndSettle();
    // Basarili giriste devamEkrani POS'a gider (Figma 7:609).
    expect(find.text('Ödeme ve Satış Tamamlama'), findsOneWidget);

    await tester.tap(find.text('Çıkış'));
    await tester.pumpAndSettle();
    expect(find.text('İşletme hesabınızla giriş yapın.'), findsOneWidget);
    expect(sunucu.istekler, [
      'POST https://api.ornek.test/api/v1/oturumlar',
      'GET https://api.ornek.test/api/v1/tup-turleri?pageSize=100',
      'GET https://api.ornek.test/api/v1/stok-lokasyonlar?page=1&pageSize=100',
      'GET https://api.ornek.test/api/v1/kasalar?pageSize=100',
      'GET https://api.ornek.test/api/v1/oturumlar/mevcut',
      'DELETE https://api.ornek.test/api/v1/oturumlar/mevcut',
    ]);
  });
}
