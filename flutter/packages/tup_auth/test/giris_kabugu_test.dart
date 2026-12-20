import 'dart:async';
import 'dart:convert';
import 'dart:io';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:material_ui/material_ui.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:tup_api/tup_api.dart';
import 'package:tup_auth/tup_auth.dart';
import 'package:tup_design_system/tup_design_system.dart';

const _depoAnahtari = 'tup_auth.aktif_oturum';
const _kullanici = 'sentetik.kullanici';
const _parola = 'sentetik-parola-123';
const _token = 'sentetik-erisim-tokeni';
const _oturumId = '11111111-1111-4111-8111-111111111111';
const _dogrulamaMetni =
    'Giriş yapmak için kullanıcı ve şifre alanlarını doldurun.';

class _SahteSunucu implements HttpClientAdapter {
  FutureOr<ResponseBody> Function(RequestOptions istek) yanitla = (_) =>
      throw StateError('beklenmeyen istek');
  final istekler = <RequestOptions>[];

  @override
  Future<ResponseBody> fetch(
    RequestOptions options,
    Stream<Uint8List>? requestStream,
    Future<void>? cancelFuture,
  ) async {
    istekler.add(options);
    return yanitla(options);
  }

  @override
  void close({bool force = false}) {}
}

class _GercekHttp extends HttpOverrides {}

ResponseBody _json(int durum, Object govde) => ResponseBody.fromString(
  jsonEncode(govde),
  durum,
  headers: {
    Headers.contentTypeHeader: [Headers.jsonContentType],
  },
);

ResponseBody _hata(int durum, String kod) => _json(durum, {
  'code': kod,
  'message': 'Sunucu ic mesaji $_token',
  'traceId': 'trace-1',
});

ResponseBody _oturumYaniti() => _json(201, {
  'oturumId': _oturumId,
  'accessToken': _token,
  'tokenType': 'Bearer',
  'sonaErmeZamaniUtc': DateTime.now()
      .toUtc()
      .add(const Duration(hours: 8))
      .toIso8601String(),
});

ResponseBody _sonlandirma() => _json(200, {
  'oturumId': _oturumId,
  'sonlandirmaZamaniUtc': DateTime.now().toUtc().toIso8601String(),
});

String _aktifKayit() => jsonEncode({
  'oturumId': _oturumId,
  'erisimTokeni': _token,
  'sonaErmeZamaniUtc': DateTime.now()
      .toUtc()
      .add(const Duration(hours: 1))
      .toIso8601String(),
});

void main() {
  late _SahteSunucu sunucu;
  late OturumYoneticisi yonetici;

  void kur([Map<String, String> depoIcerigi = const {}]) {
    FlutterSecureStorage.setMockInitialValues(Map.of(depoIcerigi));
    sunucu = _SahteSunucu();
    final dio = Dio(BaseOptions(baseUrl: 'http://sunucu.test'))
      ..httpClientAdapter = sunucu;
    yonetici = OturumYoneticisi(DefaultApi(dio));
  }

  Future<void> ac(
    WidgetTester tester, {
    GirisDuzeni duzen = GirisDuzeni.masaustu,
  }) async {
    await tester.pumpWidget(
      MaterialApp(
        home: GirisKabugu(yonetici: yonetici, duzen: duzen),
      ),
    );
    await tester.pumpAndSettle();
  }

  Finder alan(String etiket) => find.widgetWithText(TupFormAlanGrubu, etiket);
  Finder metinKutusu(String etiket) =>
      find.descendant(of: alan(etiket), matching: find.byType(TextField));
  String alanDegeri(WidgetTester tester, String etiket) =>
      tester.widget<TextField>(metinKutusu(etiket)).controller!.text;

  const masaustuEtiketi = 'E-posta / Kullanıcı';

  Future<void> doldurVeGiris(WidgetTester tester) async {
    await tester.enterText(metinKutusu(masaustuEtiketi), _kullanici);
    await tester.enterText(metinKutusu('Şifre'), _parola);
    await tester.tap(find.widgetWithText(TupButon, 'Giriş yap'));
  }

  void hassasVeriGorunmez() {
    expect(find.textContaining(_token), findsNothing);
    expect(find.textContaining(_parola), findsNothing);
    expect(find.textContaining('Sunucu ic mesaji'), findsNothing);
  }

  group('apiTabanAdresiniCozumle', () {
    const kabul = {
      'https://api.ornek.test': 'https://api.ornek.test',
      ' https://api.ornek.test/ ': 'https://api.ornek.test',
      'https://api.ornek.test:8443': 'https://api.ornek.test:8443',
      // Yalniz gelistirici loopback ucu duz http olabilir.
      'http://localhost:5000': 'http://localhost:5000',
      'http://127.0.0.1:5000': 'http://127.0.0.1:5000',
      'http://[::1]:5000': 'http://[::1]:5000',
      'http://localhost:5000/': 'http://localhost:5000',
    };
    for (final MapEntry(key: deger, value: beklenen) in kabul.entries) {
      test('kabul eder: "$deger"', () {
        expect(apiTabanAdresiniCozumle(deger), Uri.parse(beklenen));
        expect(oturumYoneticisiOlustur(deger), isNotNull);
      });
    }

    const red = [
      '',
      'api.ornek.test',
      '/api',
      'ftp://api.ornek.test',
      // Uzak duz http: parola/token acik metin gider.
      'http://example.com',
      'http://api.ornek.test:443',
      'http://10.0.2.2:5000',
      'http://192.168.1.10:5000',
      'http://127.0.0.2:5000',
      'http://localhost.ornek.test',
      'http://127.0.0.1.ornek.test',
      // Kimlik bilgisi, sorgu, parca ve kok disi yol.
      'https://kullanici:sifre@api.ornek.test',
      'https://kullanici@api.ornek.test',
      'http://kullanici@localhost:5000',
      'https://api.ornek.test?tenant=1',
      'https://api.ornek.test?',
      'https://api.ornek.test#x',
      'https://api.ornek.test#',
      'https://api.ornek.test/api',
      'https://api.ornek.test/api/v1/',
    ];
    for (final deger in red) {
      test('reddeder: "$deger"', () {
        expect(apiTabanAdresiniCozumle(deger), isNull);
        expect(oturumYoneticisiOlustur(deger), isNull);
      });
    }
  });

  group('oturumYoneticisiOlustur yonlendirme izlemez', () {
    late HttpServer kaynak;
    late HttpServer hedef;
    late List<String> kaynakIstekleri;
    late List<String> hedefIstekleri;
    late int yonlendirmeDurumu;

    setUp(() async {
      kaynakIstekleri = [];
      hedefIstekleri = [];
      // Farkli port: farkli origin; izlenirse parola/token hedefe gider.
      hedef = await HttpServer.bind(InternetAddress.loopbackIPv4, 0);
      hedef.listen((istek) async {
        hedefIstekleri.add('${istek.method} ${istek.uri.path}');
        await istek.drain<void>();
        istek.response
          ..statusCode = 201
          ..headers.contentType = ContentType.json
          ..write(
            jsonEncode({
              'oturumId': _oturumId,
              'accessToken': _token,
              'tokenType': 'Bearer',
              'sonaErmeZamaniUtc': DateTime.now()
                  .toUtc()
                  .add(const Duration(hours: 8))
                  .toIso8601String(),
            }),
          );
        await istek.response.close();
      });
      kaynak = await HttpServer.bind(InternetAddress.loopbackIPv4, 0);
      kaynak.listen((istek) async {
        kaynakIstekleri.add('${istek.method} ${istek.uri.path}');
        await istek.drain<void>();
        istek.response
          ..statusCode = yonlendirmeDurumu
          ..headers.set(
            HttpHeaders.locationHeader,
            'http://127.0.0.1:${hedef.port}${istek.uri.path}',
          );
        await istek.response.close();
      });
    });

    tearDown(() async {
      await kaynak.close(force: true);
      await hedef.close(force: true);
    });

    // flutter_test genel HttpOverrides ile gercek agi kapatir; bu testler
    // gercek dart:io yonlendirme davranisini sinamak icin onu asar.
    Future<T> gercekAg<T>(Future<T> Function() islem) =>
        HttpOverrides.runWithHttpOverrides(islem, _GercekHttp());

    OturumYoneticisi olustur() =>
        oturumYoneticisiOlustur('http://127.0.0.1:${kaynak.port}')!;

    for (final durum in [303, 307, 308]) {
      test('login $durum yaniti izlenmez, temiz hata doner', () async {
        yonlendirmeDurumu = durum;
        FlutterSecureStorage.setMockInitialValues({});
        final yonetici = olustur();

        final hata = await gercekAg(
          () => yonetici
              .oturumAc(kullaniciAdi: _kullanici, parola: _parola)
              .then<OturumHatasi?>(
                (_) => null,
                onError: (Object h) => h as OturumHatasi,
              ),
        );

        expect(hata, isA<OturumHatasi>());
        expect(hata!.httpDurumu, durum);
        expect(hata.toString(), isNot(contains(_parola)));
        expect(kaynakIstekleri, ['POST /api/v1/oturumlar']);
        expect(hedefIstekleri, isEmpty);
        expect(await yonetici.mevcutOturum(), isNull);
      });

      test('logout $durum yaniti izlenmez, kapanis dogrulanmaz', () async {
        yonlendirmeDurumu = durum;
        FlutterSecureStorage.setMockInitialValues({
          _depoAnahtari: _aktifKayit(),
        });
        final yonetici = olustur();

        final kapandi = await gercekAg(yonetici.oturumKapat);

        expect(kapandi, isFalse);
        expect(kaynakIstekleri, ['DELETE /api/v1/oturumlar/mevcut']);
        expect(hedefIstekleri, isEmpty);
      });
    }
  });

  testWidgets('yapilandirma yoksa form gosterilmez', (tester) async {
    await tester.pumpWidget(
      const MaterialApp(
        home: GirisKabugu(yonetici: null, duzen: GirisDuzeni.masaustu),
      ),
    );

    expect(find.text('Sunucu adresi yapılandırılmadı'), findsOneWidget);
    expect(find.byType(TextField), findsNothing);
  });

  testWidgets('baslangicta oturum geri yuklenirken yukleniyor gosterir', (
    tester,
  ) async {
    kur();
    await tester.pumpWidget(
      MaterialApp(
        home: GirisKabugu(yonetici: yonetici, duzen: GirisDuzeni.masaustu),
      ),
    );

    expect(find.byType(CircularProgressIndicator), findsOneWidget);
    expect(find.byType(TextField), findsNothing);
    await tester.pumpAndSettle();
    expect(find.byType(CircularProgressIndicator), findsNothing);
  });

  testWidgets('kayitli oturum yoksa bos form ve masaustu metni', (
    tester,
  ) async {
    kur();
    await ac(tester);

    expect(find.text('TüpBayi'), findsOneWidget);
    expect(find.text('İşletme hesabınızla giriş yapın.'), findsOneWidget);
    expect(alan(masaustuEtiketi), findsOneWidget);
    expect(alan('Şifre'), findsOneWidget);
    expect(find.text('Kullanıcı adı'), findsNothing);
    expect(find.byType(TupUyariBant), findsNothing);
    expect(sunucu.istekler, isEmpty);
  });

  testWidgets('mobil duzen mobil alt baslik ve Kullanıcı etiketini kullanir', (
    tester,
  ) async {
    kur();
    sunucu.yanitla = (_) => _oturumYaniti();
    await ac(tester, duzen: GirisDuzeni.mobil);

    expect(
      find.text('Mobil operasyon hesabınıza giriş yapın.'),
      findsOneWidget,
    );
    expect(alan('Kullanıcı'), findsOneWidget);
    expect(alan('Şifre'), findsOneWidget);
    expect(alan(masaustuEtiketi), findsNothing);
    expect(find.text('Kullanıcı adı'), findsNothing);

    await tester.enterText(metinKutusu('Kullanıcı'), _kullanici);
    await tester.enterText(metinKutusu('Şifre'), _parola);
    await tester.tap(find.widgetWithText(TupButon, 'Giriş yap'));
    await tester.pumpAndSettle();
    expect(find.text('Oturum açık'), findsOneWidget);
  });

  testWidgets('Figma disi beni hatirla/sifremi unuttum ozelligi sunulmaz', (
    tester,
  ) async {
    for (final duzen in GirisDuzeni.values) {
      kur();
      await ac(tester, duzen: duzen);

      expect(find.byType(Checkbox), findsNothing, reason: '$duzen');
      expect(find.byType(Switch), findsNothing, reason: '$duzen');
      expect(find.textContaining('Hatırla'), findsNothing, reason: '$duzen');
      expect(find.textContaining('hatırla'), findsNothing, reason: '$duzen');
      expect(find.textContaining('unuttum'), findsNothing, reason: '$duzen');
      expect(find.textContaining('Unuttum'), findsNothing, reason: '$duzen');
    }
  });

  ResponseBody mevcutOturumYaniti() => _json(200, {
    'oturumId': _oturumId,
    'kullaniciId': '22222222-2222-4222-8222-222222222222',
    'sonaErmeZamaniUtc': DateTime.now()
        .toUtc()
        .add(const Duration(hours: 1))
        .toIso8601String(),
  });

  for (final (ad, yanit) in <(String, ResponseBody Function())>[
    ('500', () => _hata(500, 'SUNUCU_HATASI')),
    ('ag hatasi', () => throw const SocketException('sentetik kesinti')),
  ]) {
    testWidgets('kayitli oturum sunucu dogrulamasi olmadan ($ad) acik iddia '
        'edilmez, kayit silinmez', (tester) async {
      kur({_depoAnahtari: _aktifKayit()});
      sunucu.yanitla = (_) => yanit();
      await ac(tester);

      expect(find.text('Kaydedilmiş oturum'), findsOneWidget);
      expect(find.textContaining('doğrulanamadı'), findsOneWidget);
      expect(find.text('Oturum açık'), findsNothing);
      final bant = tester.widget<TupUyariBant>(
        find.widgetWithText(TupUyariBant, 'Kaydedilmiş oturum'),
      );
      expect(bant.tur, isNot(TupUyariTuru.basari));
      expect(find.widgetWithText(TupButon, 'Çıkış yap'), findsOneWidget);
      expect(find.byType(TextField), findsNothing);
      expect(sunucu.istekler.map((i) => '${i.method} ${i.path}'), [
        'GET /api/v1/oturumlar/mevcut',
      ]);
      expect(await yonetici.mevcutOturum(), isNotNull);
      hassasVeriGorunmez();
      expect(find.textContaining(_oturumId), findsNothing);

      // Sunucu duzeldiginde yeniden deneme oturumu dogrular.
      sunucu.yanitla = (_) => mevcutOturumYaniti();
      await tester.tap(find.widgetWithText(TupButon, 'Yeniden dene'));
      await tester.pumpAndSettle();

      expect(find.text('Oturum açık'), findsOneWidget);
      expect(find.text('Kaydedilmiş oturum'), findsNothing);
    });
  }

  testWidgets('sunucunun dogruladigi kayitli oturum acik gosterilir', (
    tester,
  ) async {
    kur({_depoAnahtari: _aktifKayit()});
    sunucu.yanitla = (_) => mevcutOturumYaniti();
    await ac(tester);

    expect(find.text('Oturum açık'), findsOneWidget);
    expect(find.text('Kaydedilmiş oturum'), findsNothing);
    expect(find.byType(TextField), findsNothing);
    expect(sunucu.istekler.single.headers['Authorization'], 'Bearer $_token');
    hassasVeriGorunmez();
  });

  testWidgets('sunucu 401 donerse kayit silinir ve form acilir', (
    tester,
  ) async {
    kur({_depoAnahtari: _aktifKayit()});
    sunucu.yanitla = (_) => _hata(401, 'KIMLIK_DOGRULANAMADI');
    await ac(tester);

    expect(find.text('Oturum açık'), findsNothing);
    expect(find.text('Kaydedilmiş oturum'), findsNothing);
    expect(alan(masaustuEtiketi), findsOneWidget);
    expect(await yonetici.mevcutOturum(), isNull);
    hassasVeriGorunmez();
  });

  testWidgets('bozuk kayit fail-closed: form yok, cikis dogrulanmis sayilmaz', (
    tester,
  ) async {
    kur({_depoAnahtari: '{bozuk $_token'});
    await ac(tester);

    expect(find.text('Kayıtlı oturum okunamadı'), findsOneWidget);
    expect(find.byType(TextField), findsNothing);
    hassasVeriGorunmez();

    await tester.tap(find.widgetWithText(TupButon, 'Çıkış yap'));
    await tester.pumpAndSettle();

    expect(find.text('Çıkış doğrulanamadı'), findsOneWidget);
    expect(find.text('Oturum kapatıldı'), findsNothing);
    expect(alan(masaustuEtiketi), findsOneWidget);
    expect(sunucu.istekler, isEmpty);
  });

  testWidgets('bos alanlar istek gondermeden dogrulama hatasi verir', (
    tester,
  ) async {
    kur();
    await ac(tester);

    await tester.enterText(metinKutusu(masaustuEtiketi), '   ');
    await tester.enterText(metinKutusu('Şifre'), _parola);
    await tester.tap(find.widgetWithText(TupButon, 'Giriş yap'));
    await tester.pumpAndSettle();

    expect(find.text(_dogrulamaMetni), findsOneWidget);
    expect(sunucu.istekler, isEmpty);
  });

  testWidgets('gonderim sirasinda alanlar ve buton kilitlenir', (tester) async {
    kur();
    final yanit = Completer<ResponseBody>();
    sunucu.yanitla = (_) => yanit.future;
    await ac(tester);

    await doldurVeGiris(tester);
    await tester.pump();

    expect(find.byType(CircularProgressIndicator), findsOneWidget);
    expect(tester.widget<TextField>(metinKutusu('Şifre')).enabled, isFalse);
    await tester.tap(find.byType(TupButon));
    await tester.pump(const Duration(milliseconds: 100));
    expect(sunucu.istekler, hasLength(1));

    yanit.complete(_oturumYaniti());
    await tester.pumpAndSettle();
    expect(find.text('Oturum açık'), findsOneWidget);
  });

  testWidgets('basarili giris tenant gondermez, yonlendirme iddia etmez', (
    tester,
  ) async {
    kur();
    sunucu.yanitla = (_) => _oturumYaniti();
    await ac(tester);

    await doldurVeGiris(tester);
    await tester.pumpAndSettle();

    final istek = sunucu.istekler.single;
    expect(
      '${istek.method} ${istek.uri}',
      'POST http://sunucu.test/api/v1/oturumlar',
    );
    expect((jsonDecode(istek.data as String) as Map).keys.toSet(), {
      'kullaniciAdi',
      'parola',
    });
    expect(find.text('Oturum açık'), findsOneWidget);
    expect(find.textContaining('yönlendiriliyorsunuz'), findsNothing);
    expect(find.textContaining('geçiliyor'), findsNothing);
    expect(find.byType(GirisKabugu), findsOneWidget);
    hassasVeriGorunmez();
  });

  testWidgets('401 yetki hatasi temizlenmis mesaj gosterir, parola silinir', (
    tester,
  ) async {
    kur();
    sunucu.yanitla = (_) => _hata(401, 'KIMLIK_DOGRULANAMADI');
    await ac(tester);

    await doldurVeGiris(tester);
    await tester.pumpAndSettle();

    expect(find.text('Giriş tamamlanamadı'), findsOneWidget);
    expect(alanDegeri(tester, 'Şifre'), isEmpty);
    expect(alanDegeri(tester, masaustuEtiketi), _kullanici);
    hassasVeriGorunmez();
  });

  testWidgets('ag hatasi baglanti mesaji gosterir, parola silinir', (
    tester,
  ) async {
    kur();
    sunucu.yanitla = (_) => throw const SocketException('sentetik');
    await ac(tester);

    await doldurVeGiris(tester);
    await tester.pumpAndSettle();

    expect(find.text('Sunucuya bağlanılamadı'), findsOneWidget);
    expect(
      find.text('Oturum açılmadı. Bağlantınızı kontrol edip yeniden deneyin.'),
      findsOneWidget,
    );
    expect(alanDegeri(tester, 'Şifre'), isEmpty);
  });

  testWidgets('sunucu kapanisi dogrulanan cikis formu geri getirir', (
    tester,
  ) async {
    kur({_depoAnahtari: _aktifKayit()});
    sunucu.yanitla = (istek) =>
        istek.method == 'GET' ? mevcutOturumYaniti() : _sonlandirma();
    await ac(tester);
    expect(find.text('Oturum açık'), findsOneWidget);

    await tester.tap(find.widgetWithText(TupButon, 'Çıkış yap'));
    await tester.pumpAndSettle();

    final istek = sunucu.istekler.last;
    expect(sunucu.istekler, hasLength(2));
    expect('${istek.method} ${istek.path}', 'DELETE /api/v1/oturumlar/mevcut');
    expect(istek.headers['Authorization'], 'Bearer $_token');
    expect(find.text('Oturum kapatıldı'), findsOneWidget);
    expect(alan(masaustuEtiketi), findsOneWidget);
  });

  testWidgets('dogrulanamayan cikis kapandi iddia etmez', (tester) async {
    kur({_depoAnahtari: _aktifKayit()});
    sunucu.yanitla = (_) => _hata(500, 'SUNUCU_HATASI');
    await ac(tester);

    await tester.tap(find.widgetWithText(TupButon, 'Çıkış yap'));
    await tester.pumpAndSettle();

    expect(find.text('Çıkış doğrulanamadı'), findsOneWidget);
    expect(find.text('Oturum kapatıldı'), findsNothing);
    hassasVeriGorunmez();
  });
}
