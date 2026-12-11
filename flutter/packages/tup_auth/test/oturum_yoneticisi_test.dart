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

/// Secilen islemlerde hassas degeri (token) iceren platform hatasi firlatan,
/// digerlerinde mock depoya devreden depo. [geciciOkumaHatasi] kadar okuma
/// basarisiz olur, sonra okuma duzelir. [kismiYazma] degerin yarisini yazip
/// hata firlatir.
class _ArizaliDepo extends FlutterSecureStorage {
  _ArizaliDepo({
    this.okuma = false,
    this.yazma = false,
    this.silme = false,
    this.kismiYazma = false,
    this.geciciOkumaHatasi = 0,
  });

  final bool okuma;
  final bool yazma;
  bool silme;
  bool kismiYazma;
  int geciciOkumaHatasi;

  @override
  Future<String?> read({
    required String key,
    AppleOptions? iOptions,
    AndroidOptions? aOptions,
    LinuxOptions? lOptions,
    WebOptions? webOptions,
    AppleOptions? mOptions,
    WindowsOptions? wOptions,
  }) async {
    final deger = await super.read(key: key);
    if (okuma || geciciOkumaHatasi-- > 0) {
      throw Exception('sentetik okuma hatasi: $deger');
    }
    return deger;
  }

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
  }) async {
    if (yazma) throw Exception('sentetik depo hatasi: $value');
    if (kismiYazma && value != null) {
      await super.write(key: key, value: value.substring(0, value.length ~/ 2));
      throw Exception('sentetik kismi yazma hatasi: $value');
    }
    await super.write(key: key, value: value);
  }

  @override
  Future<void> delete({
    required String key,
    AppleOptions? iOptions,
    AndroidOptions? aOptions,
    LinuxOptions? lOptions,
    WebOptions? webOptions,
    AppleOptions? mOptions,
    WindowsOptions? wOptions,
  }) async {
    if (silme) {
      throw Exception('sentetik silme hatasi: ${await super.read(key: key)}');
    }
    await super.delete(key: key);
  }
}

Matcher _hassasVeriIcermez() => isA<Object>().having(
  (h) => h.toString(),
  'toString',
  allOf(isNot(contains(_token)), isNot(contains(_parola))),
);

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

  void kur(
    Map<String, String> depoIcerigi, {
    FlutterSecureStorage yoneticiDeposu = depo,
  }) {
    FlutterSecureStorage.setMockInitialValues(depoIcerigi);
    sunucu = _SahteSunucu((_) => throw StateError('beklenmeyen istek'));
    final dio = Dio(BaseOptions(baseUrl: 'http://sunucu.test'))
      ..httpClientAdapter = sunucu;
    yonetici = OturumYoneticisi(DefaultApi(dio), depo: yoneticiDeposu);
  }

  Future<Object?> hatasi(Future<Object?> islem) =>
      islem.then<Object?>((_) => null, onError: (Object hata) => hata);

  Matcher oturumHatasi(String kod) => allOf(
    isA<OturumHatasi>().having((h) => h.kod, 'kod', kod),
    _hassasVeriIcermez(),
  );

  List<String> istekSirasi() =>
      sunucu.istekler.map((i) => '${i.method} ${i.path}').toList();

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

    for (final (ad, logoutYaniti)
        in <(String, ResponseBody Function(RequestOptions))>[
          ('500', (_) => _hata(500, 'SUNUCU_HATASI')),
          ('ag hatasi', (_) => throw const SocketException('sentetik kesinti')),
        ]) {
      test(
        'onceki oturum kapatilamazsa ($ad) kayit korunur, tekrar login '
        'her defasinda once eski tokenle DELETE eder ve POST etmez',
        () async {
          kur(aktifKayit());
          var agDuzeldi = false;
          sunucu.yanitla = (istek) => istek.method == 'DELETE'
              ? (agDuzeldi ? _sonlandirma() : logoutYaniti(istek))
              : _oturumYaniti(token: 'yeni-token');

          for (var deneme = 1; deneme <= 2; deneme++) {
            expect(
              await hatasi(
                yonetici.oturumAc(kullaniciAdi: 'pilot', parola: _parola),
              ),
              oturumHatasi('ONCEKI_OTURUM_KAPATILAMADI'),
            );
            expect(
              istekSirasi(),
              List.filled(deneme, 'DELETE /api/v1/oturumlar/mevcut'),
            );
            expect(
              sunucu.istekler.map((i) => i.headers['Authorization']),
              everyElement('Bearer $_token'),
            );
            expect((await depo.readAll()).keys, [_depoAnahtari]);
          }

          agDuzeldi = true;
          final oturum = await yonetici.oturumAc(
            kullaniciAdi: 'pilot',
            parola: _parola,
          );
          expect(istekSirasi().skip(2), [
            'DELETE /api/v1/oturumlar/mevcut',
            'POST /api/v1/oturumlar',
          ]);
          expect(sunucu.istekler[2].headers['Authorization'], 'Bearer $_token');
          expect(oturum.erisimTokeni, 'yeni-token');
        },
      );
    }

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
          kur({}, yoneticiDeposu: _ArizaliDepo(yazma: true));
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
          // Kapanisi dogrulanamayan oturum unutulmaz: sonraki login once onu
          // kapatir; sira sonraki islemi calistirir.
          expect(istekSirasi().skip(2), [
            if (beklenenKod != 'OTURUM_SAKLANAMADI')
              'DELETE /api/v1/oturumlar/mevcut',
            'POST /api/v1/oturumlar',
            'DELETE /api/v1/oturumlar/mevcut',
          ]);
        },
      );
    }

    for (final (ad, logoutYaniti) in <(String, ResponseBody Function())>[
      ('500', () => _hata(500, 'SUNUCU_HATASI')),
      ('ag hatasi', () => throw const SocketException('sentetik kesinti')),
    ]) {
      test('kismi yazma ve belirsiz telafide ($ad) token kaybolmaz; ikinci '
          'login eski oturumu kapatmadan POST etmez', () async {
        final arizaliDepo = _ArizaliDepo(kismiYazma: true);
        kur({}, yoneticiDeposu: arizaliDepo);
        var sunucuDuzeldi = false;
        var yeniToken = _token;
        sunucu.yanitla = (istek) => istek.method == 'DELETE'
            ? (sunucuDuzeldi ? _sonlandirma() : logoutYaniti())
            : _oturumYaniti(token: yeniToken);

        expect(
          await hatasi(
            yonetici.oturumAc(kullaniciAdi: 'pilot', parola: _parola),
          ),
          oturumHatasi('OTURUM_SAKLANAMADI_SUNUCU_OTURUMU_ACIK_KALABILIR'),
        );
        expect(istekSirasi(), [
          'POST /api/v1/oturumlar',
          'DELETE /api/v1/oturumlar/mevcut',
        ]);
        expect(
          await hatasi(yonetici.mevcutOturum()),
          oturumHatasi('OTURUM_BOZUK'),
        );

        arizaliDepo.kismiYazma = false;
        yeniToken = 'yeni-token';
        expect(
          await hatasi(
            yonetici.oturumAc(kullaniciAdi: 'pilot', parola: _parola),
          ),
          oturumHatasi('ONCEKI_OTURUM_KAPATILAMADI'),
        );
        expect(istekSirasi().skip(2), ['DELETE /api/v1/oturumlar/mevcut']);
        expect(sunucu.istekler.last.headers['Authorization'], 'Bearer $_token');

        sunucuDuzeldi = true;
        final oturum = await yonetici.oturumAc(
          kullaniciAdi: 'pilot',
          parola: _parola,
        );
        expect(istekSirasi().skip(3), [
          'DELETE /api/v1/oturumlar/mevcut',
          'POST /api/v1/oturumlar',
        ]);
        expect(sunucu.istekler[3].headers['Authorization'], 'Bearer $_token');
        expect(oturum.erisimTokeni, 'yeni-token');
        expect((await yonetici.mevcutOturum())?.erisimTokeni, 'yeni-token');
      });
    }

    test('kismi yazma ve belirsiz telafiden sonra logout bellekteki tokenle '
        'sunucuyu kapatir ve bozuk kaydi temizler', () async {
      kur({}, yoneticiDeposu: _ArizaliDepo(kismiYazma: true));
      var sunucuDuzeldi = false;
      sunucu.yanitla = (istek) => istek.method == 'DELETE'
          ? (sunucuDuzeldi ? _sonlandirma() : _hata(500, 'SUNUCU_HATASI'))
          : _oturumYaniti();

      await hatasi(yonetici.oturumAc(kullaniciAdi: 'pilot', parola: _parola));
      sunucuDuzeldi = true;

      expect(await yonetici.oturumKapat(), isTrue);
      expect(istekSirasi().skip(2), ['DELETE /api/v1/oturumlar/mevcut']);
      expect(sunucu.istekler.last.headers['Authorization'], 'Bearer $_token');
      expect(await depo.readAll(), isEmpty);
    });

    for (final (ad, logoutYaniti) in <(String, ResponseBody Function())>[
      ('500', () => _hata(500, 'SUNUCU_HATASI')),
      ('ag hatasi', () => throw const SocketException('sentetik kesinti')),
    ]) {
      test('kismi yazma sonrasi logout DELETE basarisizsa ($ad) token '
          'bellekte kalir; sonraki login POST etmez', () async {
        final arizaliDepo = _ArizaliDepo(kismiYazma: true);
        kur({}, yoneticiDeposu: arizaliDepo);
        var sunucuDuzeldi = false;
        sunucu.yanitla = (istek) => istek.method == 'DELETE'
            ? (sunucuDuzeldi ? _sonlandirma() : logoutYaniti())
            : _oturumYaniti();

        await hatasi(yonetici.oturumAc(kullaniciAdi: 'pilot', parola: _parola));
        arizaliDepo.kismiYazma = false;
        expect(await yonetici.oturumKapat(), isFalse);
        expect(await depo.readAll(), isEmpty);
        expect(istekSirasi().skip(2), ['DELETE /api/v1/oturumlar/mevcut']);

        expect(
          await hatasi(
            yonetici.oturumAc(kullaniciAdi: 'pilot', parola: _parola),
          ),
          oturumHatasi('ONCEKI_OTURUM_KAPATILAMADI'),
        );
        expect(istekSirasi().skip(3), ['DELETE /api/v1/oturumlar/mevcut']);
        expect(
          sunucu.istekler.skip(1).map((i) => i.headers['Authorization']),
          everyElement('Bearer $_token'),
        );

        sunucuDuzeldi = true;
        await yonetici.oturumAc(kullaniciAdi: 'pilot', parola: _parola);
        expect(istekSirasi().skip(4), [
          'DELETE /api/v1/oturumlar/mevcut',
          'POST /api/v1/oturumlar',
        ]);
        expect(sunucu.istekler[4].headers['Authorization'], 'Bearer $_token');
      });
    }

    test('bozuk kayitta login POST etmez ve kaydi korur', () async {
      kur({_depoAnahtari: '{bozuk $_token'});
      sunucu.yanitla = (_) => _oturumYaniti();

      expect(
        await hatasi(yonetici.oturumAc(kullaniciAdi: 'pilot', parola: _parola)),
        oturumHatasi('ONCEKI_OTURUM_KAPATILAMADI'),
      );
      expect(sunucu.istekler, isEmpty);
      expect((await depo.readAll()).keys, [_depoAnahtari]);
    });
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

    test('bozuk kaydi silmez, tokensiz kodlu hata verir', () async {
      kur({_depoAnahtari: '{bozuk $_token'});

      expect(
        await hatasi(yonetici.mevcutOturum()),
        oturumHatasi('OTURUM_BOZUK'),
      );
      expect((await depo.readAll()).keys, [_depoAnahtari]);
    });

    test('metin gosterimi token icermez', () async {
      kur(aktifKayit());

      final oturum = await yonetici.mevcutOturum();

      expect(oturum.toString(), isNot(contains(_token)));
    });
  });

  group('kayitliOturumuDogrula', () {
    ResponseBody mevcutOturumYaniti({String oturumId = _oturumId}) =>
        _json(200, {
          'oturumId': oturumId,
          'kullaniciId': '22222222-2222-4222-8222-222222222222',
          'sonaErmeZamaniUtc': DateTime.now()
              .toUtc()
              .add(const Duration(hours: 1))
              .toIso8601String(),
        });

    test('kayit yoksa istek gondermeden null doner', () async {
      kur({});

      expect(await yonetici.kayitliOturumuDogrula(), isNull);
      expect(sunucu.istekler, isEmpty);
    });

    test('suresi dolmus kaydi istek gondermeden siler', () async {
      kur({
        _depoAnahtari: _kayit(
          DateTime.now().toUtc().subtract(const Duration(seconds: 1)),
        ),
      });

      expect(await yonetici.kayitliOturumuDogrula(), isNull);
      expect(sunucu.istekler, isEmpty);
      expect(await depo.readAll(), isEmpty);
    });

    test('bozuk kayitta istek gondermez, kaydi korur', () async {
      kur({_depoAnahtari: '{bozuk $_token'});

      expect(
        await hatasi(yonetici.kayitliOturumuDogrula()),
        oturumHatasi('OTURUM_BOZUK'),
      );
      expect(sunucu.istekler, isEmpty);
      expect((await depo.readAll()).keys, [_depoAnahtari]);
    });

    test(
      '200 yaniti kayitli oturumu tokenle GET edip dogrulanmis sayar',
      () async {
        kur(aktifKayit());
        sunucu.yanitla = (_) => mevcutOturumYaniti();

        final sonuc = await yonetici.kayitliOturumuDogrula();

        expect(sonuc?.oturum.oturumId, _oturumId);
        expect(sonuc?.sunucudaDogrulandi, isTrue);
        expect(istekSirasi(), ['GET /api/v1/oturumlar/mevcut']);
        expect(
          sunucu.istekler.single.headers['Authorization'],
          'Bearer $_token',
        );
        expect((await depo.readAll()).keys, [_depoAnahtari]);
      },
    );

    test('baska oturum kimligi donen 200 dogrulanmis sayilmaz, kayit '
        'silinmez', () async {
      kur(aktifKayit());
      sunucu.yanitla = (_) =>
          mevcutOturumYaniti(oturumId: '33333333-3333-4333-8333-333333333333');

      final sonuc = await yonetici.kayitliOturumuDogrula();

      expect(sonuc?.sunucudaDogrulandi, isFalse);
      expect((await depo.readAll()).keys, [_depoAnahtari]);
    });

    test('401 kaydi siler ve null doner (fail-closed)', () async {
      kur(aktifKayit());
      sunucu.yanitla = (_) => _hata(401, 'KIMLIK_DOGRULANAMADI');

      expect(await yonetici.kayitliOturumuDogrula(), isNull);
      expect(await depo.readAll(), isEmpty);
      expect(await yonetici.mevcutOturum(), isNull);
    });

    test('401 sonrasi kayit silinemezse tokensiz kodlu hata verir', () async {
      final arizali = _ArizaliDepo(silme: true);
      kur(aktifKayit(), yoneticiDeposu: arizali);
      sunucu.yanitla = (_) => _hata(401, 'KIMLIK_DOGRULANAMADI');

      expect(
        await hatasi(yonetici.kayitliOturumuDogrula()),
        oturumHatasi('OTURUM_SILINEMEDI'),
      );
    });

    for (final (ad, yanit) in <(String, ResponseBody Function())>[
      ('500', () => _hata(500, 'SUNUCU_HATASI')),
      ('503', () => _hata(503, 'SUNUCU_HATASI')),
      ('403', () => _hata(403, 'YETKISIZ')),
      ('ag hatasi', () => throw const SocketException('sentetik kesinti')),
      ('yonlendirme', () => ResponseBody.fromString('', 302)),
    ]) {
      test('$ad kaydi silmez, oturumu dogrulanmamis doner', () async {
        kur(aktifKayit());
        sunucu.yanitla = (_) => yanit();

        final sonuc = await yonetici.kayitliOturumuDogrula();

        expect(sonuc?.oturum.oturumId, _oturumId);
        expect(sonuc?.sunucudaDogrulandi, isFalse);
        expect((await depo.readAll()).keys, [_depoAnahtari]);
        expect(sonuc.toString(), isNot(contains(_token)));
      });
    }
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

    for (final (ad, logoutYaniti) in <(String, ResponseBody Function())>[
      ('500', () => _hata(500, 'SUNUCU_HATASI')),
      ('ag hatasi', () => throw const SocketException('sentetik kesinti')),
    ]) {
      test('kapatilamayan oturum ($ad) unutulmaz: sonraki login once eski '
          'tokenle DELETE eder, basarisizsa POST etmez', () async {
        kur(aktifKayit());
        var sunucuDuzeldi = false;
        sunucu.yanitla = (istek) => istek.method == 'DELETE'
            ? (sunucuDuzeldi ? _sonlandirma() : logoutYaniti())
            : _oturumYaniti(token: 'yeni-token');

        expect(await yonetici.oturumKapat(), isFalse);
        expect(await yonetici.mevcutOturum(), isNull);

        expect(
          await hatasi(
            yonetici.oturumAc(kullaniciAdi: 'pilot', parola: _parola),
          ),
          oturumHatasi('ONCEKI_OTURUM_KAPATILAMADI'),
        );
        expect(istekSirasi(), [
          'DELETE /api/v1/oturumlar/mevcut',
          'DELETE /api/v1/oturumlar/mevcut',
        ]);

        sunucuDuzeldi = true;
        final oturum = await yonetici.oturumAc(
          kullaniciAdi: 'pilot',
          parola: _parola,
        );
        expect(istekSirasi().skip(2), [
          'DELETE /api/v1/oturumlar/mevcut',
          'POST /api/v1/oturumlar',
        ]);
        expect(
          sunucu.istekler.take(3).map((i) => i.headers['Authorization']),
          everyElement('Bearer $_token'),
        );
        expect(oturum.erisimTokeni, 'yeni-token');
      });
    }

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

    test('bozuk kaydi siler, kapanis dogrulanamaz: false doner', () async {
      kur({_depoAnahtari: '{bozuk'});

      expect(await yonetici.oturumKapat(), isFalse);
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

  group('parolaDegistir', () {
    test('degistirme zamani doner, yerel kayit korunur', () async {
      kur(aktifKayit());
      final zaman = DateTime.now().toUtc();
      sunucu.yanitla = (_) =>
          _json(200, {'degistirmeZamaniUtc': zaman.toIso8601String()});

      final sonuc = await yonetici.parolaDegistir(
        mevcutParola: _parola,
        yeniParola: 'yeni-at-pil-zimba',
      );

      expect(sonuc, zaman);
      expect(sunucu.istekler.single.path, '/api/v1/oturumlar/mevcut/parola');
      expect(sunucu.istekler.single.method, 'POST');
      expect(sunucu.istekler.single.headers['Authorization'], 'Bearer $_token');
      expect(await yonetici.mevcutOturum(), isNotNull);
    });

    test(
      'govde alan adlari contract ile eslesir, token govdeye yazilmaz',
      () async {
        kur(aktifKayit());
        sunucu.yanitla = (_) => _json(200, {
          'degistirmeZamaniUtc': DateTime.now().toUtc().toIso8601String(),
        });

        await yonetici.parolaDegistir(
          mevcutParola: _parola,
          yeniParola: 'yeni-at-pil-zimba',
        );

        final govde =
            jsonDecode(sunucu.istekler.single.data as String)
                as Map<String, dynamic>;
        expect(govde.keys.toSet(), {'mevcutParola', 'yeniParola'});
        expect(jsonEncode(govde), isNot(contains(_token)));
      },
    );

    test('401 kaydi korur, sunucu hata koduyla firlatir', () async {
      kur(aktifKayit());
      sunucu.yanitla = (_) => _hata(401, 'KIMLIK_DOGRULANAMADI');

      await expectLater(
        yonetici.parolaDegistir(
          mevcutParola: 'yanlis-eski-parola',
          yeniParola: 'yeni-at-pil-zimba',
        ),
        throwsA(
          isA<OturumHatasi>()
              .having((h) => h.kod, 'kod', 'KIMLIK_DOGRULANAMADI')
              .having((h) => h.httpDurumu, 'httpDurumu', 401),
        ),
      );
      // 401 belirsiz (yanlis parola ya da olu oturum); token korunur.
      expect(await depo.readAll(), isNotEmpty);
    });

    test('aktif oturum yokken istek atmadan OTURUM_YOK', () async {
      kur({});

      await expectLater(
        yonetici.parolaDegistir(
          mevcutParola: _parola,
          yeniParola: 'yeni-at-pil-zimba',
        ),
        throwsA(isA<OturumHatasi>().having((h) => h.kod, 'kod', 'OTURUM_YOK')),
      );
      expect(sunucu.istekler, isEmpty);
    });
  });

  group('oturumlariListele', () {
    ResponseBody listeYaniti() => _json(200, {
      'data': [
        {
          'oturumId': _oturumId,
          'baslangicZamaniUtc': DateTime.now().toUtc().toIso8601String(),
          'sonaErmeZamaniUtc': DateTime.now()
              .toUtc()
              .add(const Duration(hours: 1))
              .toIso8601String(),
          'mevcutMu': true,
        },
      ],
      'pagination': {
        'page': 1,
        'pageSize': 20,
        'totalItems': 1,
        'totalPages': 1,
      },
    });

    test('sayfali listeyi doner ve bearer basligi gonderir', () async {
      kur(aktifKayit());
      sunucu.yanitla = (_) => listeYaniti();

      final sonuc = await yonetici.oturumlariListele(sayfa: 1, sayfaBoyutu: 20);

      expect(sonuc.data.single.oturumId, _oturumId);
      expect(sonuc.data.single.mevcutMu, isTrue);
      expect(sonuc.pagination.totalItems, 1);
      expect(sunucu.istekler.single.path, '/api/v1/oturumlar');
      expect(sunucu.istekler.single.uri.queryParameters['page'], '1');
      expect(sunucu.istekler.single.headers['Authorization'], 'Bearer $_token');
    });

    test('401 yerel oturumu siler', () async {
      kur(aktifKayit());
      sunucu.yanitla = (_) => _hata(401, 'KIMLIK_DOGRULANAMADI');

      await expectLater(
        yonetici.oturumlariListele(),
        throwsA(isA<OturumHatasi>()),
      );
      expect(await depo.readAll(), isEmpty);
    });

    test('aktif oturum yokken istek atmadan OTURUM_YOK', () async {
      kur({});

      await expectLater(
        yonetici.oturumlariListele(),
        throwsA(isA<OturumHatasi>().having((h) => h.kod, 'kod', 'OTURUM_YOK')),
      );
      expect(sunucu.istekler, isEmpty);
    });
  });

  group('eszamanli islemler', () {
    setUp(() => kur({}));

    test(
      'parolaDegistir beklerken baslayan oturumlariListele siraya girer',
      () async {
        kur(aktifKayit());
        final parolaGeldi = Completer<void>();
        final parolaYaniti = Completer<ResponseBody>();
        sunucu.yanitla = (istek) {
          if (istek.method == 'POST') {
            parolaGeldi.complete();
            return parolaYaniti.future;
          }
          return _json(200, {
            'data': <Object>[],
            'pagination': {
              'page': 1,
              'pageSize': 20,
              'totalItems': 0,
              'totalPages': 0,
            },
          });
        };

        final degistir = yonetici.parolaDegistir(
          mevcutParola: _parola,
          yeniParola: 'yeni-at-pil-zimba',
        );
        await parolaGeldi.future;
        final listele = yonetici.oturumlariListele();
        await Future<void>.delayed(Duration.zero);
        // Listele parola yanitini beklemeden istek atmaz.
        expect(istekSirasi(), ['POST /api/v1/oturumlar/mevcut/parola']);

        parolaYaniti.complete(
          _json(200, {
            'degistirmeZamaniUtc': DateTime.now().toUtc().toIso8601String(),
          }),
        );

        await degistir;
        await listele;
        expect(istekSirasi(), [
          'POST /api/v1/oturumlar/mevcut/parola',
          'GET /api/v1/oturumlar',
        ]);
      },
    );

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

  group('depo okuma/silme hatalari', () {
    test('okuma hatasi tokeni tasimayan kodlu hataya cevrilir', () async {
      kur(aktifKayit(), yoneticiDeposu: _ArizaliDepo(okuma: true));

      expect(
        await hatasi(yonetici.mevcutOturum()),
        oturumHatasi('OTURUM_OKUNAMADI'),
      );
      expect(sunucu.istekler, isEmpty);
      expect((await depo.readAll()).keys, [_depoAnahtari]);
    });

    test(
      'okuma hatasinda logout kaydi korur, duzelince tokenle kapatir',
      () async {
        kur(aktifKayit(), yoneticiDeposu: _ArizaliDepo(geciciOkumaHatasi: 1));
        sunucu.yanitla = (_) => _sonlandirma();

        expect(await yonetici.oturumKapat(), isFalse);
        expect(sunucu.istekler, isEmpty);
        expect((await depo.readAll()).keys, [_depoAnahtari]);

        expect(await yonetici.oturumKapat(), isTrue);
        expect(istekSirasi(), ['DELETE /api/v1/oturumlar/mevcut']);
        expect(
          sunucu.istekler.single.headers['Authorization'],
          'Bearer $_token',
        );
        expect(await depo.readAll(), isEmpty);
      },
    );

    test(
      'gecici okuma hatasindan sonraki login eski oturum kapanmadan POST etmez',
      () async {
        kur(aktifKayit(), yoneticiDeposu: _ArizaliDepo(geciciOkumaHatasi: 1));
        sunucu.yanitla = (istek) => istek.method == 'DELETE'
            ? _sonlandirma()
            : _oturumYaniti(token: 'yeni-token');

        expect(
          await hatasi(
            yonetici.oturumAc(kullaniciAdi: 'pilot', parola: _parola),
          ),
          oturumHatasi('ONCEKI_OTURUM_KAPATILAMADI'),
        );
        expect(sunucu.istekler, isEmpty);

        await yonetici.oturumAc(kullaniciAdi: 'pilot', parola: _parola);
        expect(istekSirasi(), [
          'DELETE /api/v1/oturumlar/mevcut',
          'POST /api/v1/oturumlar',
        ]);
        expect(
          sunucu.istekler.first.headers['Authorization'],
          'Bearer $_token',
        );
      },
    );

    for (final (ad, logoutYaniti, beklenenKod) in [
      ('kapatir', (RequestOptions _) => _sonlandirma(), 'OTURUM_SILINEMEDI'),
      (
        'kapatamaz',
        (RequestOptions _) => _hata(500, 'SUNUCU_HATASI'),
        'OTURUM_SILINEMEDI_SUNUCU_OTURUMU_ACIK_KALABILIR',
      ),
    ]) {
      test('silme hatasinda logout sunucuyu $ad ve kodlu hata verir', () async {
        kur(aktifKayit(), yoneticiDeposu: _ArizaliDepo(silme: true));
        sunucu.yanitla = logoutYaniti;

        expect(await hatasi(yonetici.oturumKapat()), oturumHatasi(beklenenKod));
        expect(istekSirasi(), ['DELETE /api/v1/oturumlar/mevcut']);
        expect(
          sunucu.istekler.single.headers['Authorization'],
          'Bearer $_token',
        );
      });
    }

    test('suresi dolmus kayit silinemezse kodlu hata verir', () async {
      kur({
        _depoAnahtari: _kayit(
          DateTime.now().toUtc().subtract(const Duration(minutes: 1)),
        ),
      }, yoneticiDeposu: _ArizaliDepo(silme: true));

      expect(
        await hatasi(yonetici.mevcutOturum()),
        oturumHatasi('OTURUM_SILINEMEDI'),
      );
    });

    for (final (ad, arizaliDepo) in [
      ('okunamazsa', _ArizaliDepo(okuma: true)),
      ('silinemezse', _ArizaliDepo(silme: true)),
      ('okunamaz ve silinemezse', _ArizaliDepo(okuma: true, silme: true)),
    ]) {
      test('onceki oturum $ad login istegi gonderilmez', () async {
        kur(aktifKayit(), yoneticiDeposu: arizaliDepo);
        sunucu.yanitla = (istek) =>
            istek.method == 'DELETE' ? _sonlandirma() : _oturumYaniti();

        expect(
          await hatasi(
            yonetici.oturumAc(kullaniciAdi: 'pilot', parola: _parola),
          ),
          oturumHatasi('ONCEKI_OTURUM_KAPATILAMADI'),
        );
        expect(istekSirasi(), isNot(contains('POST /api/v1/oturumlar')));
      });
    }

    test('login: sunucu kapanisi dogrulanip kayit silinemezse POST etmez, '
        'silme duzelince eski tokenle tekrar DELETE edip devam eder', () async {
      final arizaliDepo = _ArizaliDepo(silme: true);
      kur(aktifKayit(), yoneticiDeposu: arizaliDepo);
      sunucu.yanitla = (istek) => istek.method == 'DELETE'
          ? _hata(401, 'KIMLIK_DOGRULANAMADI')
          : _oturumYaniti(token: 'yeni-token');

      expect(
        await hatasi(yonetici.oturumAc(kullaniciAdi: 'pilot', parola: _parola)),
        oturumHatasi('ONCEKI_OTURUM_KAPATILAMADI'),
      );
      expect(istekSirasi(), ['DELETE /api/v1/oturumlar/mevcut']);
      expect((await depo.readAll()).keys, [_depoAnahtari]);

      arizaliDepo.silme = false;
      final oturum = await yonetici.oturumAc(
        kullaniciAdi: 'pilot',
        parola: _parola,
      );
      expect(istekSirasi(), [
        'DELETE /api/v1/oturumlar/mevcut',
        'DELETE /api/v1/oturumlar/mevcut',
        'POST /api/v1/oturumlar',
      ]);
      expect(
        sunucu.istekler.map((i) => i.headers['Authorization']).take(2),
        everyElement('Bearer $_token'),
      );
      expect(oturum.erisimTokeni, 'yeni-token');
    });

    test('kendi oturumu iptal edilip kayit silinemezse kodlu hata', () async {
      kur(aktifKayit(), yoneticiDeposu: _ArizaliDepo(silme: true));
      sunucu.yanitla = (_) => _sonlandirma();

      expect(
        await hatasi(yonetici.oturumIptalEt(_oturumId)),
        oturumHatasi('OTURUM_SILINEMEDI'),
      );
    });
  });
}
