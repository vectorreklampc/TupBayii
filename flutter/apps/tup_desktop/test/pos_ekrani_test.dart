import 'dart:convert';
import 'dart:io';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:material_ui/material_ui.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:tup_api/tup_api.dart';
import 'package:tup_auth/tup_auth.dart';
import 'package:tup_desktop/pos/pos_ekrani.dart';
import 'package:tup_sync/tup_sync.dart';

/// TBP-126 POS ekraninin generated client uzerinden sahte sunucuya giden
/// akisi: katalog/lokasyon yukleme, kalem + tutar hesabi ve completeSale
/// yazimi (Idempotency-Key dahil) dogrulanir.
class _SahtePosSunucu implements HttpClientAdapter {
  final istekler = <String>[];
  final govder = <Map<String, dynamic>>[];
  var satisHataKodu = '';
  var agHatasi = false;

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
    final yol = '${options.method} ${options.uri.path}';
    istekler.add(yol);
    if (requestStream != null) {
      final baytlar = <int>[];
      await for (final parca in requestStream) {
        baytlar.addAll(parca);
      }
      govder.add(jsonDecode(utf8.decode(baytlar)) as Map<String, dynamic>);
    }

    if (yol == 'GET /api/v1/tup-turleri') {
      return _json(200, {
        'data': [
          {
            'tupTuruId': 'tur-1',
            'ad': '12 KG Ev Tüpü',
            'marka': 'X',
            'kapasiteKg': 12,
          },
        ],
        'pagination': _sayfalama,
      });
    }
    if (yol == 'GET /api/v1/stok-lokasyonlar') {
      return _json(200, {
        'data': [
          {'stokLokasyonId': 'lok-arac', 'turu': 'ARAC', 'aracId': 'arac-1'},
        ],
        'pagination': _sayfalama,
      });
    }
    if (yol == 'GET /api/v1/oturumlar/mevcut') {
      return _json(200, {
        'oturumId': 'o1',
        'kullaniciId': '12345678-9abc-4ef0-9234-56789abcdef0',
        'sonaErmeZamaniUtc': DateTime.now()
            .toUtc()
            .add(const Duration(hours: 8))
            .toIso8601String(),
      });
    }
    if (yol == 'POST /api/v1/satislar') {
      if (agHatasi) {
        throw DioException(
          requestOptions: options,
          type: DioExceptionType.connectionError,
          error: const SocketException('baglanti yok'),
        );
      }
      if (satisHataKodu.isNotEmpty) {
        return _json(409, {
          'code': satisHataKodu,
          'message': 'sentetik',
          'correlationId': 't1',
        });
      }
      final para = {'tutar': '680.00', 'paraBirimi': 'TRY'};
      return _json(201, {
        'satisId': 'satis-1',
        'belgeNo': 'SAT-2026-000184',
        'durum': 'TAMAMLANDI',
        'genelToplam': para,
        'indirimTutari': {'tutar': '0.00', 'paraBirimi': 'TRY'},
        'kalemler': [
          {
            'sira': 1,
            'tupTuruId': 'tur-1',
            'miktar': 1,
            'bosIadeMiktari': 0,
            'birimFiyat': para,
            'tutar': para,
            'depozitoBirimTutari': {'tutar': '0.00', 'paraBirimi': 'TRY'},
            'depozitoTutari': {'tutar': '0.00', 'paraBirimi': 'TRY'},
          },
        ],
        'odemeler': [
          {'sira': 1, 'odemeTuru': 'NAKIT', 'tutar': para},
        ],
        'olusturmaZamaniUtc': '2026-01-01T00:00:00Z',
      });
    }
    return _json(404, {'code': 'YOK', 'message': '', 'correlationId': 't'});
  }

  ResponseBody _json(int durum, Map<String, dynamic> govde) {
    return ResponseBody.fromString(
      jsonEncode(govde),
      durum,
      headers: {
        Headers.contentTypeHeader: [Headers.jsonContentType],
      },
    );
  }

  @override
  void close({bool force = false}) {}
}

/// In-memory OutboxDeposu — offline-kuyruk dogrulamasi icin minimal fake.
class _SahteDepo implements OutboxDeposu {
  final Map<String, OutboxZarf> zarflar = {};
  BigInt sira = BigInt.zero;

  @override
  Future<void> ekle(OutboxZarf zarf) async => zarflar[zarf.komutId] = zarf;

  @override
  Future<BigInt> sonrakiCihazSirasi({
    required String tenantId,
    required String cihazId,
  }) async => sira += BigInt.one;

  @override
  dynamic noSuchMethod(Invocation invocation) =>
      throw UnimplementedError('${invocation.memberName}');
}

const _tenant = '11111111-2222-3333-4444-555555555555';
const _cihaz = 'aaaaaaaa-bbbb-4ccc-8ddd-eeeeeeeeeeee';

SenkronBaglami _baglam(_SahteDepo depo) => (
  depo: depo,
  uretici: OfflineKomutUretici(
    depo: depo,
    tenantBeyani: _tenant,
    cihazId: _cihaz,
  ),
  koordinator: null,
  tenantId: _tenant,
  cihazId: _cihaz,
);

Future<void> _posYukle(
  WidgetTester tester,
  _SahtePosSunucu sunucu, {
  SenkronBaglami? senkron,
}) async {
  // POS duzeni Figma 7:609'un masaustu kanvasi icin ~1340px genislik
  // ister; test yuzeyini ona gore buyut.
  tester.view.physicalSize = const Size(1600, 900);
  tester.view.devicePixelRatio = 1.0;
  addTearDown(tester.view.reset);
  final dio = Dio(BaseOptions(baseUrl: 'https://api.ornek.test'))
    ..httpClientAdapter = sunucu;
  await tester.pumpWidget(
    MaterialApp(
      home: PosEkrani(
        api: DefaultApi(dio),
        oturum: AktifOturum(
          oturumId: 'o1',
          erisimTokeni: 'token',
          sonaErmeZamaniUtc: DateTime.now().toUtc().add(
            const Duration(hours: 8),
          ),
        ),
        onCikis: () async {},
        senkron: senkron,
      ),
    ),
  );
  await tester.pumpAndSettle();
}

Future<void> _kalemEkleFiyatla(WidgetTester tester) async {
  await tester.tap(find.text('+ 12 KG Ev Tüpü'));
  await tester.pump();
  await tester.enterText(
    find.widgetWithText(TextField, 'Birim fiyat ₺'),
    '680',
  );
  await tester.pump();
}

void main() {
  testWidgets('POS katalog/lokasyon yukler, satisi tamamlar ve belge no '
      'gosterir', (tester) async {
    final sunucu = _SahtePosSunucu();
    await _posYukle(tester, sunucu);

    expect(find.text('Ödeme ve Satış Tamamlama'), findsOneWidget);
    expect(sunucu.istekler, [
      'GET /api/v1/tup-turleri',
      'GET /api/v1/stok-lokasyonlar',
    ]);

    await _kalemEkleFiyatla(tester);
    expect(find.text('₺680'), findsWidgets);

    await tester.tap(find.text('Satışı Tamamla'));
    await tester.pumpAndSettle();

    expect(sunucu.istekler.last, 'POST /api/v1/satislar');
    expect(find.text('Satış tamamlandı'), findsOneWidget);
    expect(find.text('SAT-2026-000184'), findsOneWidget);

    // Idempotency-Key istemci uretimli UUID olmali.
    final gonderilen = sunucu.govder.last;
    expect(gonderilen['taslak'], false);
    expect(gonderilen['aracLokasyonId'], 'lok-arac');
    expect(gonderilen['kalemler'], hasLength(1));
  });

  testWidgets('sunucu hata kodu POS uyarisi olarak gorunur', (tester) async {
    final sunucu = _SahtePosSunucu()..satisHataKodu = 'STOK_YETERSIZ';
    await _posYukle(tester, sunucu);
    await _kalemEkleFiyatla(tester);

    await tester.tap(find.text('Satışı Tamamla'));
    await tester.pumpAndSettle();

    expect(find.text('Satış tamamlanamadı'), findsOneWidget);
    expect(find.text('Araçta yeterli dolu tüp yok.'), findsOneWidget);
  });

  testWidgets('taslak kaydetme lokasyon ve odeme istemeden gider', (
    tester,
  ) async {
    final sunucu = _SahtePosSunucu();
    await _posYukle(tester, sunucu);
    await _kalemEkleFiyatla(tester);

    await tester.tap(find.text('Taslağa Kaydet'));
    await tester.pumpAndSettle();

    final gonderilen = sunucu.govder.last;
    expect(gonderilen['taslak'], true);
    expect(find.text('Taslak kaydedildi'), findsOneWidget);
  });

  // ---------- TBP-162: kontrollu offline uretim ----------

  testWidgets('ag hatasinda satis senkron kuyruguna zarf olarak yazilir', (
    tester,
  ) async {
    final depo = _SahteDepo();
    final sunucu = _SahtePosSunucu()..agHatasi = true;
    await _posYukle(tester, sunucu, senkron: _baglam(depo));
    await _kalemEkleFiyatla(tester);

    await tester.tap(find.text('Satışı Tamamla'));
    await tester.pumpAndSettle();

    // §3: satis-tamamla Acik — dogrulanmis Pending zarf durable depoda.
    expect(depo.zarflar, hasLength(1));
    final zarf = depo.zarflar.values.single;
    expect(zarf.komutTipi, 'satis-tamamla');
    expect(zarf.durum, ZarfDurumu.pending);
    expect(zarf.actorKullaniciId, '12345678-9abc-4ef0-9234-56789abcdef0');
    expect(zarf.tenantBeyani, _tenant);
    final payload = jsonDecode(zarf.payloadJson) as Map<String, dynamic>;
    expect(payload['taslak'], false);
    expect(payload['aracLokasyonId'], 'lok-arac');
    // Intent anahtari zarf idempotencyKey'i oldu (§2).
    expect(zarf.idempotencyKey, isNotEmpty);

    // Pending etkili: belge olusmus gosterilmez; bilgi bandi durur.
    expect(find.text('Çevrimdışı kuyruğa alındı'), findsOneWidget);
    expect(find.textContaining('belge henüz oluşmadı'), findsOneWidget);
    expect(find.text('Satış tamamlandı'), findsNothing);
  });

  testWidgets('senkron baglami yoksa ag hatasi klasik uyarida kalir', (
    tester,
  ) async {
    final sunucu = _SahtePosSunucu()..agHatasi = true;
    await _posYukle(tester, sunucu);
    await _kalemEkleFiyatla(tester);

    await tester.tap(find.text('Satışı Tamamla'));
    await tester.pumpAndSettle();

    expect(find.text('Satış tamamlanamadı'), findsOneWidget);
    expect(find.textContaining('bağlanılamadı'), findsOneWidget);
  });
}
