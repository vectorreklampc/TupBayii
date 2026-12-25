import 'dart:async';
import 'dart:convert';
import 'dart:io';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:tup_api/tup_api.dart';
import 'package:tup_auth/tup_auth.dart';
import 'package:tup_desktop/pos/pos_ekrani.dart';
import 'package:tup_sync/tup_sync.dart';

/// TBP-162: ag hatasi alan satis sessizce kaybolmaz — ya kuyruktadir ya da
/// kullanici acik bir hata gorur. Cikis, gercek giris kabugu ve oturum
/// yoneticisi uzerinden yapilir.
const _satisYolu = 'POST /api/v1/satislar';
const _cikisYolu = 'DELETE /api/v1/oturumlar/mevcut';

class _SahteSunucu implements HttpClientAdapter {
  final istekler = <String>[];
  final satisGovdeleri = <Map<String, dynamic>>[];
  final satisAnahtarlari = <Object?>[];

  /// Satis istegi bu tamamlanana kadar surer, sonra [satisYaniti] doner;
  /// yanit verilmemisse ag hatasi alir.
  var satisBekletme = Completer<void>()..complete();
  ({int durum, String tur, String govde})? satisYaniti;
  var cikisBekletme = Completer<void>()..complete();

  /// Acilista oturum sahibi okunamaz; kuyruk zarfi uretilemez.
  var oturumSahibiOkunamaz = false;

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
    final baytlar = <int>[
      if (requestStream != null)
        await for (final parca in requestStream) ...parca,
    ];
    if (yol == _satisYolu) {
      satisAnahtarlari.add(options.headers['Idempotency-Key']);
      satisGovdeleri.add(
        jsonDecode(utf8.decode(baytlar)) as Map<String, dynamic>,
      );
      await satisBekletme.future;
      final yanit = satisYaniti;
      if (yanit == null) throw _agHatasi(options);
      return ResponseBody.fromString(
        yanit.govde,
        yanit.durum,
        headers: {
          Headers.contentTypeHeader: [yanit.tur],
        },
      );
    }
    if (yol == 'GET /api/v1/oturumlar/mevcut' && oturumSahibiOkunamaz) {
      throw _agHatasi(options);
    }
    if (yol == _cikisYolu) await cikisBekletme.future;

    final simdi = DateTime.now().toUtc();
    final sonaErme = simdi.add(const Duration(hours: 8)).toIso8601String();
    return ResponseBody.fromString(
      jsonEncode(switch (yol) {
        'POST /api/v1/oturumlar' => {
          'oturumId': 'o1',
          'accessToken': 'sentetik-erisim-tokeni',
          'tokenType': 'Bearer',
          'sonaErmeZamaniUtc': sonaErme,
        },
        'GET /api/v1/oturumlar/mevcut' => {
          'oturumId': 'o1',
          'kullaniciId': '12345678-9abc-4ef0-9234-56789abcdef0',
          'sonaErmeZamaniUtc': sonaErme,
        },
        _cikisYolu => {
          'oturumId': 'o1',
          'sonlandirmaZamaniUtc': simdi.toIso8601String(),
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
            {
              'stokLokasyonId': 'lok-musteri',
              'turu': 'MUSTERI',
              'musteriId': 'musteri-1',
            },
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
        'GET /api/v1/musteriler' => {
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
        },
        'GET /api/v1/musteriler/musteri-1/cari-ozet' => {
          'musteriId': 'musteri-1',
          'acikBakiye': {'tutar': '0.00', 'paraBirimi': 'TRY'},
          'krediLimiti': {'tutar': '1000.00', 'paraBirimi': 'TRY'},
          'krediDurumu': 'LIMIT_DAHILINDE',
        },
        _ => throw StateError('beklenmeyen istek: $yol'),
      }),
      yol == 'POST /api/v1/oturumlar' ? 201 : 200,
      headers: {
        Headers.contentTypeHeader: [Headers.jsonContentType],
      },
    );
  }

  DioException _agHatasi(RequestOptions options) => DioException(
    requestOptions: options,
    type: DioExceptionType.connectionError,
    error: const SocketException('baglanti yok'),
  );

  @override
  void close({bool force = false}) {}
}

/// Bellek ici kuyruk; [bozuk] iken yazim yerel depo hatasi verir.
class _SahteDepo implements OutboxDeposu {
  final zarflar = <OutboxZarf>[];
  var bozuk = false;

  @override
  Future<void> ekle(OutboxZarf zarf) async {
    if (bozuk) throw StateError('yerel depo yazilamadi');
    zarflar.add(zarf);
  }

  @override
  Future<BigInt> sonrakiCihazSirasi({
    required String tenantId,
    required String cihazId,
  }) async => BigInt.from(zarflar.length + 1);

  @override
  dynamic noSuchMethod(Invocation invocation) =>
      throw UnimplementedError('${invocation.memberName}');
}

/// Oturum kaydini silemeyen guvenli depo: cikis tamamlanamaz, POS acik kalir.
class _SilinemeyenOturumDeposu extends FlutterSecureStorage {
  const _SilinemeyenOturumDeposu();

  @override
  Future<void> delete({
    required String key,
    AppleOptions? iOptions,
    AndroidOptions? aOptions,
    LinuxOptions? lOptions,
    WebOptions? webOptions,
    AppleOptions? mOptions,
    WindowsOptions? wOptions,
  }) async => throw StateError('kayit silinemedi');
}

/// Yanitsiz istekte sunucu satisi islemis olabilir; satisi bastan girmek
/// ikinci kayit uretir, bu yuzden her uyari bunu soyler.
const _belirsizSonuc =
    'sunucuya işlenmiş olabilir; değiştirmeden ve ekrandan çıkmadan '
    'yeniden deneyin.';

const _tenant = '11111111-2222-3333-4444-555555555555';
const _cihaz = 'aaaaaaaa-bbbb-4ccc-8ddd-eeeeeeeeeeee';

/// Giris yapar, POS'u acar, musteri secer ve 680 TL'lik tek kalem girer.
Future<void> _girisYapKalemGir(
  WidgetTester tester,
  _SahteSunucu sunucu, {
  _SahteDepo? depo,
  FlutterSecureStorage oturumDeposu = const FlutterSecureStorage(),
}) async {
  FlutterSecureStorage.setMockInitialValues({});
  tester.view.physicalSize = const Size(1600, 900);
  tester.view.devicePixelRatio = 1.0;
  addTearDown(tester.view.reset);
  final api = DefaultApi(
    Dio(BaseOptions(baseUrl: 'https://api.ornek.test'))
      ..httpClientAdapter = sunucu,
  );
  final SenkronBaglami? senkron = depo == null
      ? null
      : (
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
  await tester.pumpWidget(
    MaterialApp(
      home: GirisKabugu(
        yonetici: OturumYoneticisi(api, depo: oturumDeposu),
        duzen: GirisDuzeni.masaustu,
        devamEkrani: (oturum, cikisYap) => PosEkrani(
          api: api,
          oturum: oturum,
          onCikis: cikisYap,
          senkron: senkron,
        ),
      ),
    ),
  );
  await tester.pumpAndSettle();
  await tester.enterText(find.byType(TextField).at(0), 'k');
  await tester.enterText(find.byType(TextField).at(1), 'p');
  await tester.tap(find.text('Giriş yap'));
  await tester.pumpAndSettle();
  await tester.enterText(
    find.widgetWithText(TextField, 'Telefon ile müşteri ara'),
    '05321234567',
  );
  await tester.tap(find.text('Ara'));
  await tester.pumpAndSettle();
  await tester.tap(find.text('Ayşe Yılmaz'));
  await tester.pumpAndSettle();
  await tester.tap(find.text('+ 12 KG Ev Tüpü'));
  await tester.pump();
  await tester.enterText(
    find.widgetWithText(TextField, 'Birim fiyat ₺'),
    '680',
  );
  await tester.pump();
}

/// Suren istek dondurucu gosterdiginden `pumpAndSettle` bitmez; bekleyen
/// isleri sinirli sayida kareyle ilerletir.
Future<void> _ilerlet(WidgetTester tester) async {
  for (var i = 0; i < 10; i++) {
    await tester.pump(const Duration(milliseconds: 50));
  }
}

/// Zarf, sunucuya giden istegin anahtarini ve govdesini aynen tasir (§9).
void _zarfGonderilenIstektir(_SahteDepo depo, _SahteSunucu sunucu) {
  expect(depo.zarflar, hasLength(1));
  final zarf = depo.zarflar.single;
  expect(zarf.idempotencyKey, sunucu.satisAnahtarlari.last);
  expect(jsonDecode(zarf.payloadJson), sunucu.satisGovdeleri.last);
}

void main() {
  testWidgets('satis gonderilirken Cikis ekrani kapatmaz; ag hatasindaki satis '
      'kuyruga girer', (tester) async {
    final depo = _SahteDepo();
    final sunucu = _SahteSunucu()..satisBekletme = Completer();
    await _girisYapKalemGir(tester, sunucu, depo: depo);

    await tester.tap(find.text('Satışı Tamamla'));
    await tester.pump();
    await tester.tap(find.text('Çıkış'));
    await _ilerlet(tester);
    sunucu.satisBekletme.complete();
    await tester.pumpAndSettle();

    _zarfGonderilenIstektir(depo, sunucu);
    expect(find.text('Çevrimdışı kuyruğa alındı'), findsOneWidget);
    expect(sunucu.istekler, isNot(contains(_cikisYolu)));

    // Kilit gonderimle birlikte kalkar.
    await tester.tap(find.text('Çıkış'));
    await tester.pumpAndSettle();
    expect(find.text('Oturum kapatıldı'), findsOneWidget);
  });

  testWidgets('kuyruk bagli degilken satis gonderilirken Cikis hatayi '
      'gizlemez', (tester) async {
    final sunucu = _SahteSunucu()..satisBekletme = Completer();
    await _girisYapKalemGir(tester, sunucu);

    await tester.tap(find.text('Satışı Tamamla'));
    await tester.pump();
    await tester.tap(find.text('Çıkış'));
    await _ilerlet(tester);
    sunucu.satisBekletme.complete();
    await tester.pumpAndSettle();

    expect(find.text('Satışın sonucu bilinmiyor'), findsOneWidget);
  });

  for (final dugme in ['Satışı Tamamla', 'Taslağa Kaydet']) {
    testWidgets('cikis surerken "$dugme" istek gondermez', (tester) async {
      final sunucu = _SahteSunucu()..cikisBekletme = Completer();
      await _girisYapKalemGir(tester, sunucu, depo: _SahteDepo());

      await tester.tap(find.text('Çıkış'));
      await _ilerlet(tester);
      await tester.tap(find.text(dugme));
      await _ilerlet(tester);

      expect(sunucu.istekler.last, _cikisYolu);
      expect(sunucu.istekler, isNot(contains(_satisYolu)));

      sunucu.cikisBekletme.complete();
      await tester.pumpAndSettle();
      expect(find.text('Oturum kapatıldı'), findsOneWidget);
    });
  }

  testWidgets('tamamlanamayan cikistan sonra satis dugmeleri yeniden acilir', (
    tester,
  ) async {
    final depo = _SahteDepo();
    final sunucu = _SahteSunucu();
    await _girisYapKalemGir(
      tester,
      sunucu,
      depo: depo,
      oturumDeposu: const _SilinemeyenOturumDeposu(),
    );

    await tester.tap(find.text('Çıkış'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Satışı Tamamla'));
    await tester.pumpAndSettle();

    _zarfGonderilenIstektir(depo, sunucu);
  });

  testWidgets('ekran baska yolla kapansa da ag hatasindaki satis kuyruga '
      'girer', (tester) async {
    final depo = _SahteDepo();
    final sunucu = _SahteSunucu()..satisBekletme = Completer();
    await _girisYapKalemGir(tester, sunucu, depo: depo);

    await tester.tap(find.text('Satışı Tamamla'));
    await tester.pump();
    await tester.pumpWidget(const SizedBox());
    sunucu.satisBekletme.complete();
    await tester.pumpAndSettle();

    _zarfGonderilenIstektir(depo, sunucu);
  });

  for (final (durum, depo, sahipOkunamaz, beklenen) in [
    ('kuyruga yazilamayan', _SahteDepo()..bozuk = true, false, isStateError),
    ('oturum sahibi bilinmeyen', _SahteDepo(), true, isStateError),
    ('kuyrugu bagli olmayan', null, false, isA<DioException>()),
  ]) {
    testWidgets('ekran kapaliyken $durum satisin hatasi yutulmaz', (
      tester,
    ) async {
      final sunucu = _SahteSunucu()
        ..satisBekletme = Completer()
        ..oturumSahibiOkunamaz = sahipOkunamaz;
      await _girisYapKalemGir(tester, sunucu, depo: depo);

      // Yakalanmayan hata testi bitirir; burada dokunusun kendi bolgesinde
      // toplanir.
      final yayilan = <Object>[];
      await runZonedGuarded(
        () => tester.tap(find.text('Satışı Tamamla')),
        (hata, _) => yayilan.add(hata),
      );
      await tester.pump();
      await tester.pumpWidget(const SizedBox());
      sunucu.satisBekletme.complete();
      await tester.pumpAndSettle();

      expect(yayilan, [beklenen]);
    });
  }

  // Dugmeler bir sonraki karede kapanir; ayni karedeki ikinci dokunusu
  // yalniz islev icindeki kilit durdurur.
  for (final (ilk, ikinci, giden, gitmeyen) in [
    ('Satışı Tamamla', 'Çıkış', _satisYolu, _cikisYolu),
    ('Çıkış', 'Satışı Tamamla', _cikisYolu, _satisYolu),
  ]) {
    testWidgets('ayni karede "$ilk" ve "$ikinci": yalniz ilki islenir', (
      tester,
    ) async {
      final sunucu = _SahteSunucu();
      await _girisYapKalemGir(tester, sunucu, depo: _SahteDepo());

      await tester.tap(find.text(ilk));
      await tester.tap(find.text(ikinci));
      await tester.pumpAndSettle();

      expect(sunucu.istekler, contains(giden));
      expect(sunucu.istekler, isNot(contains(gitmeyen)));
    });
  }

  for (final (durum, depo, uyari) in [
    ('kuyruk bagli degilken', null, 'Satışın sonucu bilinmiyor'),
    (
      'oturum sahibi bilinmezken',
      _SahteDepo(),
      'Oturum sahibi doğrulanamadı; satış kuyruğa alınamadı.',
    ),
  ]) {
    testWidgets('$durum yanitsiz satisin sonucu belirsiz gosterilir; yeniden '
        'deneme ayni anahtari kullanir', (tester) async {
      final sunucu = _SahteSunucu()..oturumSahibiOkunamaz = true;
      await _girisYapKalemGir(tester, sunucu, depo: depo);

      await tester.tap(find.text('Satışı Tamamla'));
      await tester.pumpAndSettle();

      expect(find.textContaining(uyari), findsOneWidget);
      expect(find.textContaining(_belirsizSonuc), findsOneWidget);

      await tester.tap(find.text('Satışı Tamamla'));
      await tester.pumpAndSettle();
      expect(sunucu.satisAnahtarlari, hasLength(2));
      expect(sunucu.satisAnahtarlari.toSet(), hasLength(1));
    });
  }

  // Yalniz sunucunun reddi satisin islenmedigini kesinlestirir. Cozumlenemeyen
  // basari yanitinda satis islenmistir, 5xx yanitinda sonuc bilinmez.
  for (final (durum, yanit) in [
    ('cozumlenemeyen 201', (durum: 201, tur: 'application/json', govde: '{}')),
    (
      '500',
      (durum: 500, tur: 'application/json', govde: '{"code":"BEKLENMEYEN"}'),
    ),
    ('ag gecidi 504', (durum: 504, tur: 'text/html', govde: '<html></html>')),
    (
      'sayisal kodlu 503',
      (durum: 503, tur: 'application/json', govde: '{"code":503}'),
    ),
  ]) {
    for (final (dugme, baslik) in [
      ('Satışı Tamamla', 'Satışın sonucu bilinmiyor'),
      ('Taslağa Kaydet', 'Taslağın sonucu bilinmiyor'),
    ]) {
      testWidgets('"$dugme" $durum yanitinda sonuc belirsiz gosterilir', (
        tester,
      ) async {
        final depo = _SahteDepo();
        final sunucu = _SahteSunucu()..satisYaniti = yanit;
        await _girisYapKalemGir(tester, sunucu, depo: depo);

        await tester.tap(find.text(dugme));
        await tester.pumpAndSettle();

        expect(find.text(baslik), findsOneWidget);
        expect(find.textContaining(_belirsizSonuc), findsOneWidget);
        expect(depo.zarflar, isEmpty);
      });
    }
  }

  for (final (dugme, baslik) in [
    ('Satışı Tamamla', 'Satış tamamlanamadı'),
    ('Taslağa Kaydet', 'Taslak kaydedilemedi'),
  ]) {
    testWidgets('"$dugme" sunucuda reddedilirse belirsiz gosterilmez', (
      tester,
    ) async {
      final sunucu = _SahteSunucu()
        ..satisYaniti = (
          durum: 422,
          tur: 'application/json',
          govde: '{"code":"SATIS_ODEME"}',
        );
      await _girisYapKalemGir(tester, sunucu, depo: _SahteDepo());

      await tester.tap(find.text(dugme));
      await tester.pumpAndSettle();

      expect(find.text(baslik), findsOneWidget);
      expect(find.textContaining(_belirsizSonuc), findsNothing);
    });
  }

  testWidgets('yanitsiz satis degistirilip yeniden denenirse onceki '
      'gonderimin kayitli oldugu gosterilir', (tester) async {
    final sunucu = _SahteSunucu();
    await _girisYapKalemGir(tester, sunucu);
    await tester.tap(find.text('Satışı Tamamla'));
    await tester.pumpAndSettle();

    // Sunucu ilk istegi islemis: ayni anahtar + farkli govde cakisir.
    sunucu.satisYaniti = (
      durum: 409,
      tur: 'application/json',
      govde: '{"code":"SATIS_IDEMPOTENCY_CONFLICT"}',
    );
    await tester.enterText(
      find.widgetWithText(TextField, 'Birim fiyat ₺'),
      '700',
    );
    await tester.pump();
    await tester.tap(find.text('Satışı Tamamla'));
    await tester.pumpAndSettle();

    expect(sunucu.satisAnahtarlari.toSet(), hasLength(1));
    expect(find.text('Önceki gönderim sunucuda kayıtlı'), findsOneWidget);
    expect(find.text('Satış tamamlanamadı'), findsNothing);
    // Ayni anahtarla yeniden denemek yine cakisir; onerilmez.
    expect(find.textContaining('yeniden deneyin'), findsNothing);
  });

  for (final (dugme, baslik) in [
    ('Satışı Tamamla', 'Satış kuyruğa alınamadı'),
    ('Taslağa Kaydet', 'Taslak kuyruğa alınamadı'),
  ]) {
    testWidgets('"$dugme" kuyruga yazilamazsa "$baslik" gorunur; yeniden '
        'deneme ayni anahtari kullanir', (tester) async {
      final depo = _SahteDepo()..bozuk = true;
      final sunucu = _SahteSunucu();
      await _girisYapKalemGir(tester, sunucu, depo: depo);

      await tester.tap(find.text(dugme));
      await tester.pumpAndSettle();

      expect(find.text(baslik), findsOneWidget);
      expect(find.textContaining(_belirsizSonuc), findsOneWidget);
      expect(find.text('Çevrimdışı kuyruğa alındı'), findsNothing);
      expect(find.text('₺680'), findsWidgets);

      depo.bozuk = false;
      await tester.tap(find.text(dugme));
      await tester.pumpAndSettle();

      expect(sunucu.satisAnahtarlari, hasLength(2));
      expect(sunucu.satisAnahtarlari.toSet(), hasLength(1));
      _zarfGonderilenIstektir(depo, sunucu);
    });
  }
}
