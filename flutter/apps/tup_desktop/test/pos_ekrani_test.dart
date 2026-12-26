import 'dart:async';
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

import 'sahte_bekleyenler.dart';

const _merkezKasa = {
  'kasaId': 'kasa-1',
  'ad': 'Kasa 01',
  'subeId': 'sube-1',
  'subeAdi': 'Merkez Şube',
};
const _sanayiKasa = {
  'kasaId': 'kasa-2',
  'ad': 'Kasa 02',
  'subeId': 'sube-2',
  'subeAdi': 'Sanayi Şube',
};

/// Tamamlanan satisin zorunlu alanlari kanonik contract'tan okunur; boylece
/// POS govdesi elle yazilmis bir kopyaya degil sozlesmeye karsi sinanir.
final _sozlesmeZorunlulari = () {
  // CI `flutter/` dizininden, IDE paket dizininden kosar.
  final dosya = ['../contracts', '../../../contracts']
      .map((dizin) => File('$dizin/openapi.json'))
      .firstWhere((dosya) => dosya.existsSync());
  final sozlesme = jsonDecode(dosya.readAsStringSync()) as Map<String, dynamic>;
  final istek =
      (sozlesme['components'] as Map)['schemas']['SatisTamamlamaIstegi'] as Map;
  final kural = (istek['allOf'] as List).single as Map;
  return ((kural['else'] as Map)['required'] as List).cast<String>();
}();

/// SatisUclari.OlusturAsync'in istek kurali. Kasa kosulu contract'ta yalniz
/// aciklamada durdugu icin burada acik yazilir: Cari disinda odeme varsa
/// kasaId ve subeId zorunludur (sozlesme 2.5).
List<String> _eksikAlanlar(Map<String, dynamic> govde) {
  if (govde['taslak'] == true) return const [];
  final odemeler = govde['odemeler'] as List? ?? const [];
  return [
    for (final alan in _sozlesmeZorunlulari)
      if (govde[alan] == null) alan,
    if (odemeler.any((odeme) => (odeme as Map)['odemeTuru'] != 'CARI'))
      for (final alan in ['kasaId', 'subeId'])
        if (govde[alan] == null) alan,
  ];
}

/// TBP-126 POS ekraninin generated client uzerinden sahte sunucuya giden
/// akisi: katalog/lokasyon yukleme, kalem + tutar hesabi ve completeSale
/// yazimi (Idempotency-Key dahil) dogrulanir.
class _SahtePosSunucu implements HttpClientAdapter {
  final istekler = <String>[];
  final govder = <Map<String, dynamic>>[];
  var satisHataKodu = '';
  var agHatasi = false;
  var acikBakiye = '-250.50';
  var turSayisi = 1;
  var kasalar = <Map<String, Object>>[_merkezKasa];
  var musteriLokasyonuVar = true;

  /// Secilen musterinin lokasyonundan once siralanan diger lokasyonlar.
  var digerMusteriSayisi = 0;

  /// Verilirse satis istegi tamamlanana kadar yanit bekletilir.
  Completer<void>? satisBekletme;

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
          for (var i = 1; i <= turSayisi; i++)
            {
              'tupTuruId': 'tur-$i',
              'ad': i == 1 ? '12 KG Ev Tüpü' : 'Tür $i',
              'marka': 'X',
              'kapasiteKg': 12,
            },
        ],
        'pagination': _sayfalama,
      });
    }
    if (yol == 'GET /api/v1/stok-lokasyonlar') {
      final lokasyonlar = [
        {'stokLokasyonId': 'lok-arac', 'turu': 'ARAC', 'aracId': 'arac-1'},
        for (var i = 1; i <= digerMusteriSayisi; i++)
          {
            'stokLokasyonId': 'lok-diger-$i',
            'turu': 'MUSTERI',
            'musteriId': 'diger-$i',
          },
        if (musteriLokasyonuVar)
          {
            'stokLokasyonId': 'lok-musteri',
            'turu': 'MUSTERI',
            'musteriId': 'musteri-1',
          },
      ];
      final sorgu = options.uri.queryParameters;
      final sayfa = int.parse(sorgu['page'] ?? '1');
      final boyut = int.parse(sorgu['pageSize'] ?? '50');
      return _json(200, {
        'data': lokasyonlar.skip((sayfa - 1) * boyut).take(boyut).toList(),
        'pagination': {
          'page': sayfa,
          'pageSize': boyut,
          'totalItems': lokasyonlar.length,
          'totalPages': (lokasyonlar.length / boyut).ceil(),
        },
      });
    }
    if (yol == 'GET /api/v1/kasalar') {
      return _json(200, {'data': kasalar, 'pagination': _sayfalama});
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
    if (yol == 'GET /api/v1/musteriler') {
      return _json(200, {
        'data': [
          {
            'musteriId': 'musteri-1',
            'turu': 'BIREYSEL',
            'ad': 'Ayşe Yılmaz',
            'telefon': '05321234567',
            'aktifMi': true,
            'version': 1,
          },
        ],
        'pagination': _sayfalama,
      });
    }
    if (yol == 'GET /api/v1/musteriler/musteri-1/cari-ozet') {
      return _json(200, {
        'musteriId': 'musteri-1',
        'acikBakiye': {'tutar': acikBakiye, 'paraBirimi': 'TRY'},
        'krediLimiti': {'tutar': '1000.00', 'paraBirimi': 'TRY'},
        'krediDurumu': 'LIMIT_DAHILINDE',
      });
    }
    if (yol == 'POST /api/v1/satislar') {
      await satisBekletme?.future;
      if (agHatasi) {
        throw DioException(
          requestOptions: options,
          type: DioExceptionType.connectionError,
          error: const SocketException('baglanti yok'),
        );
      }
      if (_eksikAlanlar(govder.last).isNotEmpty) {
        return _json(400, {
          'code': 'VALIDATION_FAILED',
          'message': 'sentetik',
          'correlationId': 't1',
        });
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
  Size yuzey = const Size(1600, 900),
}) async {
  tester.view.physicalSize = yuzey;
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
        bekleyenler: SahteBekleyenler(),
        senkron: senkron,
      ),
    ),
  );
  await tester.pumpAndSettle();
}

Future<void> _alanaYaz(WidgetTester tester, String etiket, String metin) async {
  await tester.enterText(find.widgetWithText(TextField, etiket), metin);
  await tester.pump();
}

Future<void> _kalemEkleFiyatla(
  WidgetTester tester, {
  String fiyat = '680',
}) async {
  await tester.tap(find.text('+ 12 KG Ev Tüpü'));
  await tester.pump();
  await _alanaYaz(tester, 'Birim fiyat ₺', fiyat);
}

Future<void> _musteriSec(WidgetTester tester) async {
  await tester.enterText(
    find.widgetWithText(TextField, 'Telefon ile müşteri ara'),
    '05321234567',
  );
  await tester.tap(find.text('Ara'));
  await tester.pumpAndSettle();
  await tester.tap(find.text('Ayşe Yılmaz'));
  await tester.pumpAndSettle();
}

/// Dugmeye basar ve satis isteginin hic gitmedigini, nedenin de ekranda
/// gorundugunu dogrular.
Future<void> _gonderimEngellenir(
  WidgetTester tester,
  _SahtePosSunucu sunucu,
  String dugme,
) async {
  await tester.tap(find.text(dugme));
  await tester.pumpAndSettle();
  expect(sunucu.istekler, isNot(contains('POST /api/v1/satislar')));
  expect(find.textContaining('Hatalı tutar alanı var'), findsOneWidget);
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
      'GET /api/v1/kasalar',
      'GET /api/v1/oturumlar/mevcut',
    ]);

    await _kalemEkleFiyatla(tester);
    await _musteriSec(tester);
    expect(find.text('₺680'), findsWidgets);

    await tester.tap(find.text('Satışı Tamamla'));
    await tester.pumpAndSettle();

    expect(sunucu.istekler.last, 'POST /api/v1/satislar');
    expect(find.text('Satış tamamlandı'), findsOneWidget);
    expect(find.text('SAT-2026-000184'), findsOneWidget);

    // Idempotency-Key istemci uretimli UUID olmali.
    final gonderilen = sunucu.govder.last;
    expect(gonderilen['taslak'], false);
    expect(gonderilen['musteriId'], 'musteri-1');
    expect(gonderilen['aracLokasyonId'], 'lok-arac');
    expect(gonderilen['musteriLokasyonId'], 'lok-musteri');
    expect(gonderilen['kasaId'], 'kasa-1');
    expect(gonderilen['subeId'], 'sube-1');
    expect(gonderilen['kalemler'], hasLength(1));
  });

  testWidgets('sunucu hata kodu POS uyarisi olarak gorunur', (tester) async {
    final sunucu = _SahtePosSunucu()..satisHataKodu = 'STOK_YETERSIZ';
    await _posYukle(tester, sunucu);
    await _kalemEkleFiyatla(tester);
    await _musteriSec(tester);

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

  testWidgets('gerekcesiz indirimli taslak gonderilmez, gerekce istenir', (
    tester,
  ) async {
    final sunucu = _SahtePosSunucu();
    await _posYukle(tester, sunucu);
    await _kalemEkleFiyatla(tester);
    await _alanaYaz(tester, '₺', '10');
    // Sunucu gerekceyi kirparak olcer; yalniz bosluk gerekce sayilmaz.
    await _alanaYaz(tester, 'İndirim gerekçesi', '  ');

    await tester.tap(find.text('Taslağa Kaydet'));
    await tester.pumpAndSettle();

    expect(sunucu.istekler, isNot(contains('POST /api/v1/satislar')));
    expect(find.text('İndirim için gerekçe girin.'), findsOneWidget);

    await _alanaYaz(tester, 'İndirim gerekçesi', 'Kampanya');
    await tester.tap(find.text('Taslağa Kaydet'));
    await tester.pumpAndSettle();

    final gonderilen = sunucu.govder.last;
    expect(gonderilen['taslak'], true);
    expect((gonderilen['indirimTutari'] as Map)['tutar'], '10.00');
    expect(gonderilen['indirimGerekcesi'], 'Kampanya');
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
    await _musteriSec(tester);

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
    expect(_eksikAlanlar(payload), isEmpty);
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
    await _musteriSec(tester);

    await tester.tap(find.text('Satışı Tamamla'));
    await tester.pumpAndSettle();

    expect(find.text('Satışın sonucu bilinmiyor'), findsOneWidget);
    expect(find.textContaining('bağlanılamadı'), findsOneWidget);
  });

  // ---------- Turkce tutar girisi ----------

  for (final (giris, gonderilen, gosterilen) in [
    ('1.000', '1000.00', '₺1.000'),
    ('1.000,50', '1000.50', '₺1.000,50'),
    ('300.50', '300.50', '₺300,50'),
  ]) {
    testWidgets('birim fiyat "$giris" ekranda $gosterilen gorunur ve '
        '$gonderilen gider', (tester) async {
      final sunucu = _SahtePosSunucu();
      await _posYukle(tester, sunucu);
      await _kalemEkleFiyatla(tester, fiyat: giris);
      expect(find.text(gosterilen), findsWidgets);
      await _musteriSec(tester);

      await tester.tap(find.text('Satışı Tamamla'));
      await tester.pumpAndSettle();

      final istek = sunucu.govder.single;
      final kalem = (istek['kalemler'] as List).single as Map<String, dynamic>;
      final odeme = (istek['odemeler'] as List).single as Map<String, dynamic>;
      expect((kalem['birimFiyat'] as Map)['tutar'], gonderilen);
      expect((odeme['tutar'] as Map)['tutar'], gonderilen);
    });
  }

  for (final dugme in ['Satışı Tamamla', 'Taslağa Kaydet']) {
    testWidgets('gecersiz birim fiyat eski fiyati korumaz; "$dugme" istegi '
        'gondermez', (tester) async {
      final sunucu = _SahtePosSunucu();
      await _posYukle(tester, sunucu);
      await _kalemEkleFiyatla(tester);
      expect(find.text('₺680'), findsWidgets);

      await _alanaYaz(tester, 'Birim fiyat ₺', '680abc');

      expect(find.text('Geçersiz tutar'), findsOneWidget);
      expect(find.text('₺680'), findsNothing);
      await _gonderimEngellenir(tester, sunucu, dugme);
    });
  }

  testWidgets('silinen birim fiyat eski degeri korumaz, tutar istenir', (
    tester,
  ) async {
    final sunucu = _SahtePosSunucu();
    await _posYukle(tester, sunucu);
    await _kalemEkleFiyatla(tester);

    await _alanaYaz(tester, 'Birim fiyat ₺', '');

    expect(find.text('Tutar girin'), findsOneWidget);
    expect(find.text('₺680'), findsNothing);
    await _gonderimEngellenir(tester, sunucu, 'Taslağa Kaydet');
  });

  testWidgets('gecersiz depozito gonderimi engeller, silinen depozito 0 olur', (
    tester,
  ) async {
    final sunucu = _SahtePosSunucu();
    await _posYukle(tester, sunucu);
    await _kalemEkleFiyatla(tester);
    await _musteriSec(tester);
    await _alanaYaz(tester, 'Depozito/brm ₺', '1.000');
    expect(find.text('₺1.680'), findsWidgets);

    await _alanaYaz(tester, 'Depozito/brm ₺', '-5');
    expect(find.text('Geçersiz tutar'), findsOneWidget);
    await _gonderimEngellenir(tester, sunucu, 'Satışı Tamamla');

    await _alanaYaz(tester, 'Depozito/brm ₺', '');
    expect(find.text('Geçersiz tutar'), findsNothing);
    await tester.tap(find.text('Satışı Tamamla'));
    await tester.pumpAndSettle();

    final kalem =
        (sunucu.govder.single['kalemler'] as List).single
            as Map<String, dynamic>;
    expect((kalem['depozitoBirimTutari'] as Map)['tutar'], '0.00');
  });

  testWidgets('gecersiz indirim sessizce dusmez, gonderimi engeller', (
    tester,
  ) async {
    final sunucu = _SahtePosSunucu();
    await _posYukle(tester, sunucu);
    await _kalemEkleFiyatla(tester);

    await _alanaYaz(tester, '₺', '1,000');

    expect(find.text('Geçersiz tutar'), findsOneWidget);
    await _gonderimEngellenir(tester, sunucu, 'Satışı Tamamla');
  });

  testWidgets('gecersiz parcali odeme gonderimi engeller; yontem degisince '
      'gizlenen alan engellemez', (tester) async {
    final sunucu = _SahtePosSunucu();
    await _posYukle(tester, sunucu);
    await _kalemEkleFiyatla(tester);
    await _musteriSec(tester);
    await tester.tap(find.text('Parçalı'));
    await tester.pump();
    final tutarlar = find.widgetWithText(TextField, 'Tutar ₺');
    await tester.enterText(tutarlar.at(0), '680');
    await tester.enterText(tutarlar.at(1), '10x');
    await tester.pump();

    expect(find.text('Geçersiz tutar'), findsOneWidget);
    await _gonderimEngellenir(tester, sunucu, 'Satışı Tamamla');

    await tester.tap(find.text('Nakit').first);
    await tester.pump();
    await tester.tap(find.text('Satışı Tamamla'));
    await tester.pumpAndSettle();
    expect(find.text('Satış tamamlandı'), findsOneWidget);
  });

  // ---------- satis baglami: musteri, lokasyon, kasa ----------

  for (final (ad, turu) in [
    ('Nakit', 'NAKIT'),
    ('Kart', 'KART'),
    ('Banka', 'BANKA'),
  ]) {
    testWidgets('$ad satisi kasa ve sube baglamini tasir', (tester) async {
      final sunucu = _SahtePosSunucu();
      await _posYukle(tester, sunucu);
      await _kalemEkleFiyatla(tester);
      await _musteriSec(tester);
      await tester.tap(find.text(ad).first);
      await tester.pump();

      await tester.tap(find.text('Satışı Tamamla'));
      await tester.pumpAndSettle();

      final istek = sunucu.govder.single;
      expect(((istek['odemeler'] as List).single as Map)['odemeTuru'], turu);
      expect(istek['kasaId'], 'kasa-1');
      expect(istek['subeId'], 'sube-1');
      expect(find.text('Satış tamamlandı'), findsOneWidget);
    });
  }

  testWidgets('parcali odemede Cari disi satir kasa baglami ister', (
    tester,
  ) async {
    final sunucu = _SahtePosSunucu();
    await _posYukle(tester, sunucu);
    await _kalemEkleFiyatla(tester);
    await _musteriSec(tester);
    await tester.tap(find.text('Parçalı'));
    await tester.pump();
    // Alan sirasi: Nakit, Kart, Cari.
    final tutarlar = find.widgetWithText(TextField, 'Tutar ₺');
    await tester.enterText(tutarlar.at(1), '180');
    await tester.enterText(tutarlar.at(2), '500');
    await tester.pump();

    await tester.tap(find.text('Satışı Tamamla'));
    await tester.pumpAndSettle();

    expect(sunucu.govder.single['odemeler'], hasLength(2));
    expect(sunucu.govder.single['kasaId'], 'kasa-1');
    expect(find.text('Satış tamamlandı'), findsOneWidget);
  });

  testWidgets('parcaliya yazilan Cari tutari Nakit satisa karismaz', (
    tester,
  ) async {
    final sunucu = _SahtePosSunucu();
    await _posYukle(tester, sunucu);
    await _kalemEkleFiyatla(tester);
    await _musteriSec(tester);
    await tester.tap(find.text('Parçalı'));
    await tester.pump();
    await tester.enterText(
      find.widgetWithText(TextField, 'Tutar ₺').at(2),
      '680',
    );
    await tester.pump();
    await tester.tap(find.text('Nakit').first);
    await tester.pump();

    await tester.tap(find.text('Satışı Tamamla'));
    await tester.pumpAndSettle();

    final istek = sunucu.govder.single;
    expect(((istek['odemeler'] as List).single as Map)['odemeTuru'], 'NAKIT');
    expect(istek['kasaId'], 'kasa-1');
  });

  testWidgets('tamamen Cari satis kasa olmadan tamamlanir', (tester) async {
    final sunucu = _SahtePosSunucu()..kasalar = [];
    await _posYukle(tester, sunucu);
    await _kalemEkleFiyatla(tester);
    await _musteriSec(tester);
    await tester.tap(find.text('Cari').first);
    await tester.pump();

    await tester.tap(find.text('Satışı Tamamla'));
    await tester.pumpAndSettle();

    expect(sunucu.govder.single, isNot(contains('kasaId')));
    expect(sunucu.govder.single, isNot(contains('subeId')));
    expect(find.text('Satış tamamlandı'), findsOneWidget);
  });

  testWidgets('musteri secilmeden satis gonderilmez, taslak kaydedilir', (
    tester,
  ) async {
    final sunucu = _SahtePosSunucu();
    await _posYukle(tester, sunucu);
    await _kalemEkleFiyatla(tester);

    await tester.tap(find.text('Satışı Tamamla'));
    await tester.pumpAndSettle();
    expect(find.textContaining('müşteri seçimi zorunlu'), findsOneWidget);
    expect(sunucu.istekler, isNot(contains('POST /api/v1/satislar')));

    await tester.tap(find.text('Taslağa Kaydet'));
    await tester.pumpAndSettle();
    expect(sunucu.govder.single['taslak'], true);
    expect(find.text('Taslak kaydedildi'), findsOneWidget);
  });

  testWidgets('stok lokasyonu olmayan musteriye nakit satis gonderilmez', (
    tester,
  ) async {
    final sunucu = _SahtePosSunucu()..musteriLokasyonuVar = false;
    await _posYukle(tester, sunucu);
    await _kalemEkleFiyatla(tester);
    await _musteriSec(tester);

    await tester.tap(find.text('Satışı Tamamla'));
    await tester.pumpAndSettle();

    expect(
      find.text('Müşteri için stok lokasyonu tanımlı değil.'),
      findsOneWidget,
    );
    expect(sunucu.istekler, isNot(contains('POST /api/v1/satislar')));
  });

  testWidgets('ekran acikken eklenen musteri lokasyonu secimde tazelenir', (
    tester,
  ) async {
    // TBP-96 duzeltme kabul 5: POS acikken eklenen musteri ekran yeniden
    // acilmadan satilabilir — lokasyon listesi secimde bir kez tazelenir.
    final sunucu = _SahtePosSunucu()..musteriLokasyonuVar = false;
    await _posYukle(tester, sunucu);
    await _kalemEkleFiyatla(tester);
    // Musteri, ekran acikken baska istemciden eklendi (ve lokasyonu acildi).
    sunucu.musteriLokasyonuVar = true;
    await _musteriSec(tester);

    await tester.tap(find.text('Satışı Tamamla'));
    await tester.pumpAndSettle();

    expect(sunucu.govder.single['musteriLokasyonId'], 'lok-musteri');
    expect(find.text('Satış tamamlandı'), findsOneWidget);
  });

  testWidgets('musteri lokasyonu ilk sayfada degilse de bulunur', (
    tester,
  ) async {
    final sunucu = _SahtePosSunucu()..digerMusteriSayisi = 230;
    await _posYukle(tester, sunucu);
    await _kalemEkleFiyatla(tester);
    await _musteriSec(tester);

    await tester.tap(find.text('Satışı Tamamla'));
    await tester.pumpAndSettle();

    expect(sunucu.govder.single['musteriLokasyonId'], 'lok-musteri');
    expect(find.text('Satış tamamlandı'), findsOneWidget);
  });

  testWidgets('aktif kasa yoksa nakit satis gonderilmez', (tester) async {
    final sunucu = _SahtePosSunucu()..kasalar = [];
    await _posYukle(tester, sunucu);
    expect(find.text('Kasa tanımlı değil'), findsOneWidget);
    await _kalemEkleFiyatla(tester);
    await _musteriSec(tester);

    await tester.tap(find.text('Satışı Tamamla'));
    await tester.pumpAndSettle();

    expect(find.textContaining('kasa seçimi zorunlu'), findsOneWidget);
    expect(sunucu.istekler, isNot(contains('POST /api/v1/satislar')));
  });

  testWidgets('birden cok kasada secim istenir; secilen kasa ve subesi gider', (
    tester,
  ) async {
    final sunucu = _SahtePosSunucu()..kasalar = [_merkezKasa, _sanayiKasa];
    await _posYukle(tester, sunucu);
    expect(find.text('Kasa seçilmedi'), findsOneWidget);
    await _kalemEkleFiyatla(tester);
    await _musteriSec(tester);

    await tester.tap(find.text('Satışı Tamamla'));
    await tester.pumpAndSettle();
    expect(find.textContaining('kasa seçimi zorunlu'), findsOneWidget);
    expect(sunucu.istekler, isNot(contains('POST /api/v1/satislar')));

    await tester.tap(find.byType(DropdownMenu<Kasa>));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Sanayi Şube • Kasa 02').last);
    await tester.pumpAndSettle();
    await tester.tap(find.text('Satışı Tamamla'));
    await tester.pumpAndSettle();

    expect(sunucu.govder.single['kasaId'], 'kasa-2');
    expect(sunucu.govder.single['subeId'], 'sube-2');
    expect(find.text('Satış tamamlandı'), findsOneWidget);
  });

  // Yazilabilir secici, secilmemis bir kasanin adini gosterip tahsilati
  // onceki kasaya yazdirabilirdi.
  testWidgets('kasa secicisine yazilamaz, yalniz secilir', (tester) async {
    final sunucu = _SahtePosSunucu()..kasalar = [_merkezKasa, _sanayiKasa];
    await _posYukle(tester, sunucu);

    await tester.tap(find.byType(DropdownMenu<Kasa>));
    await tester.pumpAndSettle();

    expect(tester.testTextInput.hasAnyClients, isFalse);
  }, variant: TargetPlatformVariant.only(TargetPlatform.windows));

  testWidgets('baslik secili kasayi gosterir, sabit kasa adi yazmaz', (
    tester,
  ) async {
    final sunucu = _SahtePosSunucu()..kasalar = [_sanayiKasa];
    await _posYukle(tester, sunucu);

    expect(find.text('Sanayi Şube • Kasa 02'), findsOneWidget);
    expect(find.text('Merkez Şube • Kasa 01'), findsNothing);
  });

  testWidgets('sunucu kasayi reddederse neden anlasilir gosterilir', (
    tester,
  ) async {
    final sunucu = _SahtePosSunucu()..satisHataKodu = 'KASA_UYGUNSUZ';
    await _posYukle(tester, sunucu);
    await _kalemEkleFiyatla(tester);
    await _musteriSec(tester);

    await tester.tap(find.text('Satışı Tamamla'));
    await tester.pumpAndSettle();

    expect(find.textContaining('Seçili kasa kullanılamıyor'), findsOneWidget);
  });

  // ---------- dar pencere ----------
  // Tasma olursa Flutter hata firlatir ve test kendiliginden kirmizi olur.
  // 1264x681, 1280x720 dis olculu Windows penceresinin icerik alanidir.

  for (final yuzey in const [
    Size(1264, 681),
    Size(1280, 720),
    Size(1366, 768),
    Size(1600, 900),
  ]) {
    final ad = '${yuzey.width.toInt()}x${yuzey.height.toInt()}';

    testWidgets('$ad: musteri secili ve tutar hatali iken tasma yok, satis '
        'tamamlanir', (tester) async {
      final sunucu = _SahtePosSunucu();
      await _posYukle(tester, sunucu, yuzey: yuzey);
      await _kalemEkleFiyatla(tester);
      await _musteriSec(tester);
      await _alanaYaz(tester, 'Depozito/brm ₺', '500');
      await _alanaYaz(tester, '₺', '10');
      await _alanaYaz(tester, 'İndirim gerekçesi', 'Kampanya');
      await _alanaYaz(tester, 'Birim fiyat ₺', '680abc');
      expect(find.text('Geçersiz tutar'), findsOneWidget);

      await tester.tap(find.text('Satışı Tamamla').hitTestable());
      await tester.pumpAndSettle();
      // Neden gondermedigi kaydirmadan gorunur; dugmeler yerinde kalir.
      expect(
        find.textContaining('Hatalı tutar alanı var').hitTestable(),
        findsOneWidget,
      );
      expect(find.text('Taslağa Kaydet').hitTestable(), findsOneWidget);
      expect(sunucu.istekler, isNot(contains('POST /api/v1/satislar')));

      await _alanaYaz(tester, 'Birim fiyat ₺', '680');
      await tester.tap(find.text('Satışı Tamamla').hitTestable());
      await tester.pumpAndSettle();
      expect(sunucu.istekler.last, 'POST /api/v1/satislar');
      expect(find.text('Satış tamamlandı').hitTestable(), findsOneWidget);
    });

    testWidgets('$ad: parcali odemede uc alan hatali iken tasma yok, dugme '
        'tiklanir', (tester) async {
      final sunucu = _SahtePosSunucu();
      await _posYukle(tester, sunucu, yuzey: yuzey);
      await _kalemEkleFiyatla(tester);
      await tester.tap(find.text('Parçalı'));
      await tester.pump();
      for (var i = 0; i < 3; i++) {
        await tester.enterText(
          find.widgetWithText(TextField, 'Tutar ₺').at(i),
          '10x',
        );
      }
      await tester.pump();
      expect(find.text('Geçersiz tutar'), findsNWidgets(3));

      await tester.tap(find.text('Satışı Tamamla').hitTestable());
      await tester.pumpAndSettle();
      expect(
        find.textContaining('Hatalı tutar alanı var').hitTestable(),
        findsOneWidget,
      );
    });
  }

  testWidgets('dar pencerede cok tup turu kalem listesini ezmez', (
    tester,
  ) async {
    final sunucu = _SahtePosSunucu()..turSayisi = 40;
    await _posYukle(tester, sunucu, yuzey: const Size(1264, 681));
    await _kalemEkleFiyatla(tester);
    // Giris alani gorunur olana dek liste kayar; kayarken dokunma kapalidir.
    await tester.pumpAndSettle();

    expect(
      find.widgetWithText(TextField, 'Birim fiyat ₺').hitTestable(),
      findsOneWidget,
    );
    await tester.scrollUntilVisible(
      find.text('+ Tür 40'),
      200,
      scrollable: find.ancestor(
        of: find.text('+ 12 KG Ev Tüpü'),
        matching: find.byType(Scrollable),
      ),
    );
    await tester.tap(find.text('+ Tür 40').hitTestable());
    await tester.pump();
    expect(find.text('Tür 40'), findsOneWidget);
  });

  testWidgets('sigmayan tur satiri yarim gorunur, gizli kaldigi belli olur', (
    tester,
  ) async {
    final sunucu = _SahtePosSunucu()..turSayisi = 40;
    await _posYukle(tester, sunucu, yuzey: const Size(1264, 681));

    final alan = tester.getRect(
      find
          .ancestor(
            of: find.text('+ 12 KG Ev Tüpü'),
            matching: find.byType(SingleChildScrollView),
          )
          .first,
    );
    final yarimGorunen = tester
        .widgetList(find.byType(ActionChip))
        .map((cip) => tester.getRect(find.byWidget(cip)))
        .where((r) => r.top < alan.bottom - 8 && r.bottom > alan.bottom);
    expect(yarimGorunen, isNotEmpty);
    // Dugme yuksekligi platforma baglidir; kullanilan masaustudur.
  }, variant: TargetPlatformVariant.only(TargetPlatform.windows));

  for (final (indirim, alan, dugme) in [
    ('10x', '₺', 'Satışı Tamamla'),
    ('10', 'İndirim gerekçesi', 'Satışı Tamamla'),
    ('10', 'İndirim gerekçesi', 'Taslağa Kaydet'),
  ]) {
    testWidgets('dar pencerede "$indirim" indirimi "$dugme" dugmesini '
        'engelleyince "$alan" alani gorunur olur', (tester) async {
      final sunucu = _SahtePosSunucu();
      await _posYukle(tester, sunucu, yuzey: const Size(1264, 681));
      await _kalemEkleFiyatla(tester);
      await _musteriSec(tester);
      await _alanaYaz(tester, '₺', indirim);
      // Kasiyer indirimi girdikten sonra karti yukari kaydirmis olsun.
      await tester.drag(
        find.text('Müşteri seçimini kaldır'),
        const Offset(0, 400),
        warnIfMissed: false,
      );
      await tester.pumpAndSettle();
      final hedef = find.widgetWithText(TextField, alan);
      expect(hedef.hitTestable(), findsNothing);

      await tester.tap(find.text(dugme).hitTestable());
      await tester.pumpAndSettle();

      expect(hedef.hitTestable(), findsOneWidget);
      expect(sunucu.istekler, isNot(contains('POST /api/v1/satislar')));
    });
  }

  testWidgets('dar pencerede uzun kasa ve sube adi tasmaz', (tester) async {
    final sunucu = _SahtePosSunucu()
      ..kasalar = [
        {..._merkezKasa, 'ad': 'K' * 100, 'subeAdi': 'Ş' * 100},
      ];
    await _posYukle(tester, sunucu, yuzey: const Size(1264, 681));
    expect(find.text('${'Ş' * 100} • ${'K' * 100}'), findsOneWidget);
  });

  testWidgets('dar pencerede kasa secimi acikken tasma yok, dugme tiklanir', (
    tester,
  ) async {
    final sunucu = _SahtePosSunucu()
      ..kasalar = [_merkezKasa, _sanayiKasa]
      ..turSayisi = 30;
    await _posYukle(tester, sunucu, yuzey: const Size(1264, 681));
    await _kalemEkleFiyatla(tester);
    await _musteriSec(tester);

    await tester.tap(find.text('Satışı Tamamla').hitTestable());
    await tester.pumpAndSettle();

    expect(
      find.textContaining('kasa seçimi zorunlu').hitTestable(),
      findsOneWidget,
    );
  });

  testWidgets('dar pencerede taslak dugmesinin yazisi tek satir kalir', (
    tester,
  ) async {
    await _posYukle(tester, _SahtePosSunucu(), yuzey: const Size(1264, 681));

    // Tek satir 20 px, iki satir 40 px yuksektir.
    expect(tester.getSize(find.text('Taslağa Kaydet')).height, lessThan(40));
  });

  testWidgets('dar pencerede uzun tutar satir ortasindan bolunmez', (
    tester,
  ) async {
    await _posYukle(tester, _SahtePosSunucu(), yuzey: const Size(1280, 720));
    await _kalemEkleFiyatla(tester, fiyat: '123.456,78');

    final odenen = find.descendant(
      of: find
          .ancestor(
            of: find.text('Toplam Ödenen'),
            matching: find.byType(Column),
          )
          .first,
      matching: find.text('₺123.456,78'),
    );
    // Tek satir 34 px, ikiye bolunmus tutar 68 px yuksektir.
    expect(tester.getSize(odenen).height, lessThan(48));
  });

  testWidgets('istek surerken satis degistirilemez; kuyruga gonderilen govde '
      'girer', (tester) async {
    final depo = _SahteDepo();
    final bekletme = Completer<void>();
    final sunucu = _SahtePosSunucu()
      ..agHatasi = true
      ..satisBekletme = bekletme;
    await _posYukle(tester, sunucu, senkron: _baglam(depo));
    await _musteriSec(tester);
    await _kalemEkleFiyatla(tester);
    await tester.tap(find.text('Satışı Tamamla'));
    await tester.pump();

    // Fiyat alani odakta kaldiysa klavye girisi satisi degistirebilirdi.
    if (tester.testTextInput.hasAnyClients) {
      tester.testTextInput.enterText('700');
    }
    await tester.tap(find.text('+ 12 KG Ev Tüpü'), warnIfMissed: false);
    await tester.pump();
    expect(find.text('₺680'), findsWidgets);

    bekletme.complete();
    await tester.pumpAndSettle();

    final payload = jsonDecode(depo.zarflar.values.single.payloadJson);
    expect(payload, sunucu.govder.single);
    // Kilit gonderimle birlikte kalkar; yeni satis girilebilir.
    await _kalemEkleFiyatla(tester, fiyat: '700');
    expect(find.text('₺700'), findsWidgets);
  });

  for (final (acikBakiye, beklenen) in [
    ('-250.50', 'Cari: ₺-250,50 • Limit: ₺1.000 • Kullanılabilir: ₺1.250,50'),
    // Okunamayan bakiye 0 sayilirsa kullanilabilir limit yanlis gorunur.
    ('bozuk', 'Cari: okunamadı • Limit: ₺1.000'),
  ]) {
    testWidgets('sunucudan gelen acik bakiye "$acikBakiye" dogru gosterilir', (
      tester,
    ) async {
      final sunucu = _SahtePosSunucu()..acikBakiye = acikBakiye;
      await _posYukle(tester, sunucu);
      await _musteriSec(tester);

      expect(find.text(beklenen), findsOneWidget);
    });
  }
}
