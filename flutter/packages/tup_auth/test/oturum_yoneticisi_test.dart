import 'dart:async';
import 'dart:convert';
import 'dart:io';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:tup_api/tup_api.dart';
import 'package:tup_auth/tup_auth.dart';

const _depoAnahtari = 'tup_auth.aktif_oturum';
const _parola = 'sentetik-parola-123';
const _token = 'sentetik-erisim-tokeni';
const _oturumId = '11111111-1111-4111-8111-111111111111';

class _SahteSunucu implements HttpClientAdapter {
  _SahteSunucu(this.yanitla);

  FutureOr<ResponseBody> Function(RequestOptions istek) yanitla;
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

/// Yazma cagrisinda hassas degeri iceren platform hatasi firlatan depo.
class _YazamayanDepo extends FlutterSecureStorage {
  const _YazamayanDepo();

  @override
  Future<void> write({
    required String key,
    required String? value,
    AppleOptions? iOptions,
    AndroidOptions? aOptions,
    LinuxOptions? lOptions,
    WebOptions? webOptions,
    AppleOptions? mOptions,
    WindowsOptions? wOptions,
  }) async => throw Exception('sentetik depo hatasi: $value');
}

ResponseBody _json(int durum, Object govde) => ResponseBody.fromString(
  jsonEncode(govde),
  durum,
  headers: {
    Headers.contentTypeHeader: [Headers.jsonContentType],
  },
);

ResponseBody _hata(int durum, String kod) => _json(durum, {
  'code': kod,
  'message': 'Sentetik hata.',
  'traceId': 'trace-1',
});

ResponseBody _oturumYaniti({DateTime? sonaErme, String token = _token}) =>
    _json(201, {
      'oturumId': _oturumId,
      'accessToken': token,
      'tokenType': 'Bearer',
      'sonaErmeZamaniUtc':
          (sonaErme ?? DateTime.now().toUtc().add(const Duration(hours: 8)))
              .toIso8601String(),
    });

ResponseBody _sonlandirma() => _json(200, {
  'oturumId': _oturumId,
  'sonlandirmaZamaniUtc': DateTime.now().toUtc().toIso8601String(),
});

String _kayit(DateTime sonaErme) => jsonEncode({
  'oturumId': _oturumId,
  'erisimTokeni': _token,
  'sonaErmeZamaniUtc': sonaErme.toIso8601String(),
});

void main() {
  late _SahteSunucu sunucu;
  late OturumYoneticisi yonetici;
  const depo = FlutterSecureStorage();

  void kur(Map<String, String> depoIcerigi) {
    FlutterSecureStorage.setMockInitialValues(depoIcerigi);
    sunucu = _SahteSunucu((_) => throw StateError('beklenmeyen istek'));
    final dio = Dio(BaseOptions(baseUrl: 'http://sunucu.test'))
      ..httpClientAdapter = sunucu;
    yonetici = OturumYoneticisi(DefaultApi(dio), depo: depo);
  }

  Map<String, String> aktifKayit() => {
    _depoAnahtari: _kayit(DateTime.now().toUtc().add(const Duration(hours: 1))),
  };

  group('oturumAc', () {
    setUp(() => kur({}));

    test('basarili login oturumu guvenli depoya parolasiz yazar', () async {
      sunucu.yanitla = (_) => _oturumYaniti();

      final oturum = await yonetici.oturumAc(
        kullaniciAdi: 'pilot',
        parola: _parola,
      );

      expect(oturum.oturumId, _oturumId);
      expect(oturum.erisimTokeni, _token);
      final kayitlar = await depo.readAll();
      expect(kayitlar.keys, [_depoAnahtari]);
      expect(kayitlar[_depoAnahtari], isNot(contains(_parola)));
      expect(sunucu.istekler.single.headers['Authorization'], isNull);
      expect((await yonetici.mevcutOturum())?.oturumId, _oturumId);
    });

    test('401 login hicbir sey saklamaz ve parolayi hataya tasimaz', () async {
      sunucu.yanitla = (_) => _hata(401, 'KIMLIK_DOGRULANAMADI');

      final hata = await yonetici
          .oturumAc(kullaniciAdi: 'pilot', parola: _parola)
          .then<Object?>((_) => null, onError: (Object hata) => hata);

      expect(hata, isA<OturumHatasi>());
      final oturumHatasi = hata! as OturumHatasi;
      expect(oturumHatasi.kod, 'KIMLIK_DOGRULANAMADI');
      expect(oturumHatasi.httpDurumu, 401);
      expect(oturumHatasi.toString(), isNot(contains(_parola)));
      expect(await depo.readAll(), isEmpty);
    });

    test('baglanti hatasinda hicbir sey saklamaz', () async {
      sunucu.yanitla = (_) => throw const SocketException('sentetik kesinti');

      await expectLater(
        yonetici.oturumAc(kullaniciAdi: 'pilot', parola: _parola),
        throwsA(
          isA<OturumHatasi>().having((h) => h.kod, 'kod', 'BAGLANTI_HATASI'),
        ),
      );
      expect(await depo.readAll(), isEmpty);
    });

    test('suresi dolmus veya bos token donen yaniti saklamaz', () async {
      for (final yanit in [
        _oturumYaniti(
          sonaErme: DateTime.now().toUtc().subtract(const Duration(minutes: 1)),
        ),
        _oturumYaniti(token: ''),
      ]) {
        sunucu.yanitla = (_) => yanit;

        await expectLater(
          yonetici.oturumAc(kullaniciAdi: 'pilot', parola: _parola),
          throwsA(
            isA<OturumHatasi>().having(
              (h) => h.kod,
              'kod',
              'GECERSIZ_OTURUM_YANITI',
            ),
          ),
        );
        expect(await depo.readAll(), isEmpty);
      }
    });

    test('yeni login once mevcut oturumu sunucuda kapatir', () async {
      kur(aktifKayit());
      sunucu.yanitla = (istek) =>
          istek.method == 'DELETE' ? _sonlandirma() : _oturumYaniti();

      await yonetici.oturumAc(kullaniciAdi: 'pilot', parola: _parola);

      expect(sunucu.istekler.map((i) => '${i.method} ${i.path}'), [
        'DELETE /api/v1/oturumlar/mevcut',
        'POST /api/v1/oturumlar',
      ]);
    });

    test('onceki oturum kapatilamazsa login istegi gondermez', () async {
      for (final logoutYaniti in <ResponseBody Function(RequestOptions)>[
        (_) => _hata(500, 'SUNUCU_HATASI'),
        (_) => throw const SocketException('sentetik kesinti'),
      ]) {
        kur(aktifKayit());
        sunucu.yanitla = (istek) =>
            istek.method == 'DELETE' ? logoutYaniti(istek) : _oturumYaniti();

        final hata = await yonetici
            .oturumAc(kullaniciAdi: 'pilot', parola: _parola)
            .then<Object?>((_) => null, onError: (Object hata) => hata);

        expect(
          hata,
          isA<OturumHatasi>().having(
            (h) => h.kod,
            'kod',
            'ONCEKI_OTURUM_KAPATILAMADI',
          ),
        );
        expect(hata.toString(), isNot(contains(_parola)));
        expect(hata.toString(), isNot(contains(_token)));
        expect(sunucu.istekler.map((i) => '${i.method} ${i.path}'), [
          'DELETE /api/v1/oturumlar/mevcut',
        ]);
        expect(await depo.readAll(), isEmpty);
      }
    });

    for (final (ad, logoutYaniti, beklenenKod) in [
      ('basarili', (RequestOptions _) => _sonlandirma(), 'OTURUM_SAKLANAMADI'),
      (
        'basarisiz',
        (RequestOptions _) => _hata(500, 'SUNUCU_HATASI'),
        'OTURUM_SAKLANAMADI_SUNUCU_OTURUMU_ACIK_KALABILIR',
      ),
    ]) {
      test(
        'depo yazilamazsa yeni oturumu kapatmayi dener: telafi $ad',
        () async {
          kur({});
          yonetici = OturumYoneticisi(
            DefaultApi(
              Dio(BaseOptions(baseUrl: 'http://sunucu.test'))
                ..httpClientAdapter = sunucu,
            ),
            depo: const _YazamayanDepo(),
          );
          sunucu.yanitla = (istek) =>
              istek.method == 'DELETE' ? logoutYaniti(istek) : _oturumYaniti();

          final hata = await yonetici
              .oturumAc(kullaniciAdi: 'pilot', parola: _parola)
              .then<Object?>((_) => null, onError: (Object hata) => hata);

          expect(
            hata,
            isA<OturumHatasi>().having((h) => h.kod, 'kod', beklenenKod),
          );
          expect(hata.toString(), isNot(contains(_parola)));
          expect(hata.toString(), isNot(contains(_token)));
          expect(sunucu.istekler.map((i) => '${i.method} ${i.path}'), [
            'POST /api/v1/oturumlar',
            'DELETE /api/v1/oturumlar/mevcut',
          ]);
          expect(
            sunucu.istekler.last.headers['Authorization'],
            'Bearer $_token',
          );
          expect(await depo.readAll(), isEmpty);

          sunucu.yanitla = (istek) =>
              istek.method == 'DELETE' ? _sonlandirma() : _oturumYaniti();
          await expectLater(
            yonetici.oturumAc(kullaniciAdi: 'pilot', parola: _parola),
            throwsA(isA<OturumHatasi>()),
          );
          expect(
            sunucu.istekler.length,
            4,
            reason: 'sira sonraki islemi calistirir',
          );
        },
      );
    }
  });

  group('mevcutOturum', () {
    test('suresi dolmus oturumu silip null doner', () async {
      kur({
        _depoAnahtari: _kayit(
          DateTime.now().toUtc().subtract(const Duration(seconds: 1)),
        ),
      });

      expect(await yonetici.mevcutOturum(), isNull);
      expect(await depo.readAll(), isEmpty);
    });

    test('bozuk kaydi silip null doner', () async {
      kur({_depoAnahtari: '{bozuk'});

      expect(await yonetici.mevcutOturum(), isNull);
      expect(await depo.readAll(), isEmpty);
    });

    test('metin gosterimi token icermez', () async {
      kur(aktifKayit());

      final oturum = await yonetici.mevcutOturum();

      expect(oturum.toString(), isNot(contains(_token)));
    });
  });

  group('oturumKapat', () {
    test('sunucu onayladiginda tokeni gondererek yerel kaydi siler', () async {
      kur(aktifKayit());
      sunucu.yanitla = (_) => _sonlandirma();

      expect(await yonetici.oturumKapat(), isTrue);
      expect(sunucu.istekler.single.headers['Authorization'], 'Bearer $_token');
      expect(await depo.readAll(), isEmpty);
    });

    test('sunucu hatasinda da yerel kaydi siler ve false doner', () async {
      kur(aktifKayit());
      sunucu.yanitla = (_) => _hata(500, 'SUNUCU_HATASI');

      expect(await yonetici.oturumKapat(), isFalse);
      expect(await depo.readAll(), isEmpty);
    });

    test('baglanti hatasinda da yerel kaydi siler ve false doner', () async {
      kur(aktifKayit());
      sunucu.yanitla = (_) => throw const SocketException('sentetik kesinti');

      expect(await yonetici.oturumKapat(), isFalse);
      expect(await depo.readAll(), isEmpty);
    });

    test('401 zaten kapanmis oturum olarak kabul edilir', () async {
      kur(aktifKayit());
      sunucu.yanitla = (_) => _hata(401, 'KIMLIK_DOGRULANAMADI');

      expect(await yonetici.oturumKapat(), isTrue);
      expect(await depo.readAll(), isEmpty);
    });

    test('suresi dolmus oturum icin sunucuya istek atmaz', () async {
      kur({
        _depoAnahtari: _kayit(
          DateTime.now().toUtc().subtract(const Duration(minutes: 1)),
        ),
      });

      expect(await yonetici.oturumKapat(), isTrue);
      expect(sunucu.istekler, isEmpty);
      expect(await depo.readAll(), isEmpty);
    });
  });

  group('oturumIptalEt', () {
    const digerOturumId = '22222222-2222-4222-8222-222222222222';

    test('baska oturumu iptal eder, mevcut oturumu korur', () async {
      kur(aktifKayit());
      sunucu.yanitla = (_) => _sonlandirma();

      await yonetici.oturumIptalEt(digerOturumId);

      expect(sunucu.istekler.single.path, '/api/v1/oturumlar/$digerOturumId');
      expect(sunucu.istekler.single.headers['Authorization'], 'Bearer $_token');
      expect(await yonetici.mevcutOturum(), isNotNull);
    });

    test('404 hatasini kodlu tasir, mevcut oturumu korur', () async {
      kur(aktifKayit());
      sunucu.yanitla = (_) => _hata(404, 'KAYNAK_BULUNAMADI');

      await expectLater(
        yonetici.oturumIptalEt(digerOturumId),
        throwsA(
          isA<OturumHatasi>().having((h) => h.httpDurumu, 'httpDurumu', 404),
        ),
      );
      expect(await yonetici.mevcutOturum(), isNotNull);
    });

    test('401 yerel oturumu siler', () async {
      kur(aktifKayit());
      sunucu.yanitla = (_) => _hata(401, 'KIMLIK_DOGRULANAMADI');

      await expectLater(
        yonetici.oturumIptalEt(digerOturumId),
        throwsA(isA<OturumHatasi>()),
      );
      expect(await depo.readAll(), isEmpty);
    });

    test('kendi oturumunu iptal edince yerel kaydi siler', () async {
      kur(aktifKayit());
      sunucu.yanitla = (_) => _sonlandirma();

      await yonetici.oturumIptalEt(_oturumId);

      expect(await depo.readAll(), isEmpty);
    });

    test('aktif oturum yokken istek atmadan hata verir', () async {
      kur({});

      await expectLater(
        yonetici.oturumIptalEt(digerOturumId),
        throwsA(isA<OturumHatasi>().having((h) => h.kod, 'kod', 'OTURUM_YOK')),
      );
      expect(sunucu.istekler, isEmpty);
    });
  });

  group('eszamanli islemler', () {
    setUp(() => kur({}));

    List<String> istekSirasi() =>
        sunucu.istekler.map((i) => '${i.method} ${i.path}').toList();

    test(
      'login beklerken baslayan logout yeni tokeni geri diriltmez',
      () async {
        final loginGeldi = Completer<void>();
        final loginYaniti = Completer<ResponseBody>();
        sunucu.yanitla = (istek) {
          if (istek.method == 'POST') {
            loginGeldi.complete();
            return loginYaniti.future;
          }
          return _sonlandirma();
        };

        final giris = yonetici.oturumAc(kullaniciAdi: 'pilot', parola: _parola);
        await loginGeldi.future;
        final cikis = yonetici.oturumKapat();
        final okuma = yonetici.mevcutOturum();
        await Future<void>.delayed(Duration.zero);
        expect(istekSirasi(), ['POST /api/v1/oturumlar']);

        loginYaniti.complete(_oturumYaniti());

        expect((await giris).erisimTokeni, _token);
        expect(await cikis, isTrue);
        expect(await okuma, isNull);
        expect(istekSirasi(), [
          'POST /api/v1/oturumlar',
          'DELETE /api/v1/oturumlar/mevcut',
        ]);
        expect(sunucu.istekler.last.headers['Authorization'], 'Bearer $_token');
        expect(await yonetici.mevcutOturum(), isNull);
        expect(await depo.readAll(), isEmpty);
      },
    );

    test('basarisiz islem sonraki islemlerin sirasini bozmaz', () async {
      final ilkLoginGeldi = Completer<void>();
      final ilkLoginYaniti = Completer<ResponseBody>();
      sunucu.yanitla = (istek) {
        if (!ilkLoginGeldi.isCompleted) {
          ilkLoginGeldi.complete();
          return ilkLoginYaniti.future;
        }
        return _oturumYaniti();
      };

      final ilk = yonetici
          .oturumAc(kullaniciAdi: 'pilot', parola: 'yanlis-parola')
          .then<Object?>((_) => null, onError: (Object hata) => hata);
      await ilkLoginGeldi.future;
      final ikinci = yonetici.oturumAc(kullaniciAdi: 'pilot', parola: _parola);
      await Future<void>.delayed(Duration.zero);
      expect(istekSirasi(), ['POST /api/v1/oturumlar']);

      ilkLoginYaniti.complete(_hata(401, 'KIMLIK_DOGRULANAMADI'));

      expect(
        await ilk,
        isA<OturumHatasi>().having((h) => h.kod, 'kod', 'KIMLIK_DOGRULANAMADI'),
      );
      expect((await ikinci).erisimTokeni, _token);
      expect(istekSirasi(), [
        'POST /api/v1/oturumlar',
        'POST /api/v1/oturumlar',
      ]);
      expect((await yonetici.mevcutOturum())?.oturumId, _oturumId);
    });
  });
}
