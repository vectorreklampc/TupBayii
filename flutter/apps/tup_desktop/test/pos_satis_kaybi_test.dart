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

import 'sahte_bekleyenler.dart';

/// TBP-162: ag hatasi alan satis sessizce kaybolmaz — ya kuyruktadir ya da
/// sonucu netlesene kadar cihazda durur ve kullaniciya gosterilir. Cikis, gercek giris kabugu ve oturum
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

  /// Acilista oturum sahibi okunamaz; satis kaydi kimseye baglanamaz.
  var oturumSahibiOkunamaz = false;
  var kullaniciId = _kasiyer;

  /// Tek kasa acilista kendiliginden secilir.
  var kasalar = [_merkezKasa];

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
          'kullaniciId': kullaniciId,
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
        'GET /api/v1/kasalar' => {'data': kasalar, 'pagination': _sayfalama},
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
/// ikinci kayit uretir, bu yuzden kart bunu soyler.
const _belirsizSonuc = 'sunucuya işlenmiş olabilir';

const _kasiyer = '12345678-9abc-4ef0-9234-56789abcdef0';
const _digerKasiyer = '99999999-9abc-4ef0-9234-56789abcdef0';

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

const _satisKarti = 'Sonucu bilinmeyen satış';
const _yenidenGonder = 'Yeniden gönder';
const _kaydiKapat = 'Kaydı kapat';

const _para = {'tutar': '680.00', 'paraBirimi': 'TRY'};
const _sifir = {'tutar': '0.00', 'paraBirimi': 'TRY'};
final _kabul = (
  durum: 201,
  tur: 'application/json',
  govde: jsonEncode({
    'satisId': 'satis-1',
    'belgeNo': 'SAT-2026-000184',
    'durum': 'TAMAMLANDI',
    'genelToplam': _para,
    'indirimTutari': _sifir,
    'kalemler': [
      {
        'sira': 1,
        'tupTuruId': 'tur-1',
        'miktar': 1,
        'bosIadeMiktari': 0,
        'birimFiyat': _para,
        'tutar': _para,
        'depozitoBirimTutari': _sifir,
        'depozitoTutari': _sifir,
      },
    ],
    'odemeler': [
      {'sira': 1, 'odemeTuru': 'NAKIT', 'tutar': _para},
    ],
    'olusturmaZamaniUtc': '2026-01-01T00:00:00Z',
  }),
);

({int durum, String tur, String govde}) _ret(int durum, String kod) =>
    (durum: durum, tur: 'application/json', govde: jsonEncode({'code': kod}));

const _tenant = '11111111-2222-3333-4444-555555555555';
const _cihaz = 'aaaaaaaa-bbbb-4ccc-8ddd-eeeeeeeeeeee';

/// Uygulamayi bastan acar, giris yapar ve POS'a gelir. Ayni [bekleyenler]
/// ile yeniden cagirmak uygulamanin kapatilip acilmasidir.
Future<void> _posAc(
  WidgetTester tester,
  _SahteSunucu sunucu, {
  required SahteBekleyenler bekleyenler,
  _SahteDepo? depo,
  FlutterSecureStorage oturumDeposu = const FlutterSecureStorage(),
  Size yuzey = const Size(1600, 900),
}) async {
  await tester.pumpWidget(const SizedBox());
  FlutterSecureStorage.setMockInitialValues({});
  tester.view.physicalSize = yuzey;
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
          bekleyenler: bekleyenler,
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
}

/// Musteri secer ve tek kalem girer; musterisiz satis tamamlanmaz.
Future<void> _kalemGir(WidgetTester tester, {String fiyat = '680'}) async {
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
    fiyat,
  );
  await tester.pump();
}

/// Giris yapar, POS'u acar, musteri secer ve 680 TL'lik tek kalem girer.
Future<void> _girisYapKalemGir(
  WidgetTester tester,
  _SahteSunucu sunucu, {
  SahteBekleyenler? bekleyenler,
  _SahteDepo? depo,
  FlutterSecureStorage oturumDeposu = const FlutterSecureStorage(),
}) async {
  await _posAc(
    tester,
    sunucu,
    bekleyenler: bekleyenler ?? SahteBekleyenler(),
    depo: depo,
    oturumDeposu: oturumDeposu,
  );
  await _kalemGir(tester);
}

Future<void> _kasaSec(WidgetTester tester, String etiket) async {
  await tester.tap(find.byType(DropdownMenu<Kasa>));
  await tester.pumpAndSettle();
  await tester.tap(find.text(etiket).last);
  await tester.pumpAndSettle();
}

Future<void> _bas(WidgetTester tester, String dugme) async {
  await tester.tap(find.text(dugme).hitTestable());
  await tester.pumpAndSettle();
}

/// Cihazdaki kayit, sunucuya giden istegin anahtarini ve govdesini tasir.
void _kayitGonderilenIstektir(
  SahteBekleyenler bekleyenler,
  _SahteSunucu sunucu,
) {
  final kayit = bekleyenler.satirlar.values.single;
  expect(kayit.kullaniciId, _kasiyer);
  expect(kayit.idempotencyKey, sunucu.satisAnahtarlari.last);
  expect(jsonDecode(kayit.istekJson), sunucu.satisGovdeleri.last);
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
    final bekleyenler = SahteBekleyenler();
    final sunucu = _SahteSunucu()..satisBekletme = Completer();
    await _girisYapKalemGir(
      tester,
      sunucu,
      depo: depo,
      bekleyenler: bekleyenler,
    );

    await tester.tap(find.text('Satışı Tamamla'));
    await tester.pump();
    await tester.tap(find.text('Çıkış'));
    await _ilerlet(tester);
    sunucu.satisBekletme.complete();
    await tester.pumpAndSettle();

    _zarfGonderilenIstektir(depo, sunucu);
    // Istegi artik zarf tasir; ayni satis iki yerden gonderilmez.
    expect(bekleyenler.satirlar, isEmpty);
    expect(find.text(_satisKarti), findsNothing);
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

  // Reddi de kimse gormedi: kayit durur, kasiyer nedeni sonraki acilista
  // yeniden gondererek ogrenir.
  for (final (durum, depo, yanit, beklenen) in [
    ('kuyruga yazilamayan', _SahteDepo()..bozuk = true, null, isStateError),
    ('kuyrugu bagli olmayan', null, null, isA<DioException>()),
    ('reddedilen', null, _ret(422, 'SATIS_ODEME'), isA<DioException>()),
  ]) {
    testWidgets('ekran kapaliyken $durum satisin hatasi yutulmaz, satis '
        'sonraki acilista gorunur', (tester) async {
      final bekleyenler = SahteBekleyenler();
      final sunucu = _SahteSunucu()
        ..satisBekletme = Completer()
        ..satisYaniti = yanit;
      await _girisYapKalemGir(
        tester,
        sunucu,
        depo: depo,
        bekleyenler: bekleyenler,
      );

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
      _kayitGonderilenIstektir(bekleyenler, sunucu);

      await _posAc(tester, sunucu, bekleyenler: bekleyenler);
      expect(find.text(_satisKarti), findsOneWidget);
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

  for (final (dugme, baslik, kart, sonuc) in [
    (
      'Satışı Tamamla',
      'Satışın sonucu bilinmiyor',
      _satisKarti,
      'Satış tamamlandı',
    ),
    (
      'Taslağa Kaydet',
      'Taslağın sonucu bilinmiyor',
      'Sonucu bilinmeyen taslak',
      'Taslak kaydedildi',
    ),
  ]) {
    testWidgets('yanitsiz "$dugme" uygulama yeniden acilinca ayni anahtar ve '
        'govdeyle gonderilir', (tester) async {
      final bekleyenler = SahteBekleyenler();
      final sunucu = _SahteSunucu();
      await _girisYapKalemGir(tester, sunucu, bekleyenler: bekleyenler);

      await _bas(tester, dugme);
      expect(find.text(baslik), findsOneWidget);
      expect(find.text(kart), findsOneWidget);
      expect(find.text('25.12 14:32 • 1 kalem • ₺680'), findsOneWidget);
      expect(find.textContaining(_belirsizSonuc), findsOneWidget);
      // Satis kartta durur; form ikinci kez gonderilemesin diye bosalir.
      expect(find.widgetWithText(TextField, 'Birim fiyat ₺'), findsNothing);
      _kayitGonderilenIstektir(bekleyenler, sunucu);

      await _posAc(tester, sunucu, bekleyenler: bekleyenler);
      expect(find.text(kart), findsOneWidget);
      expect(find.text('25.12 14:32 • 1 kalem • ₺680'), findsOneWidget);

      sunucu.satisYaniti = _kabul;
      await _bas(tester, _yenidenGonder);
      expect(sunucu.satisAnahtarlari, hasLength(2));
      expect(sunucu.satisAnahtarlari.toSet(), hasLength(1));
      expect(sunucu.satisGovdeleri.last, sunucu.satisGovdeleri.first);
      expect(find.text(sonuc), findsOneWidget);
      expect(find.text(kart), findsNothing);
      expect(bekleyenler.satirlar, isEmpty);
    });

    testWidgets('"$dugme" cihaza yazilamazsa sunucuya gonderilmez', (
      tester,
    ) async {
      final bekleyenler = SahteBekleyenler()..yazilamaz = true;
      final sunucu = _SahteSunucu()..satisYaniti = _kabul;
      await _girisYapKalemGir(tester, sunucu, bekleyenler: bekleyenler);

      await _bas(tester, dugme);
      expect(sunucu.istekler, isNot(contains(_satisYolu)));
      expect(find.textContaining('sunucuya gönderilmedi'), findsOneWidget);
      expect(find.text('₺680'), findsWidgets);

      bekleyenler.yazilamaz = false;
      await _bas(tester, dugme);
      expect(find.text(sonuc), findsOneWidget);
      expect(bekleyenler.satirlar, isEmpty);
    });
  }

  testWidgets('kayit, istek sonuclanmadan once cihazdadir', (tester) async {
    final bekleyenler = SahteBekleyenler();
    final sunucu = _SahteSunucu()..satisBekletme = Completer();
    await _girisYapKalemGir(tester, sunucu, bekleyenler: bekleyenler);

    await tester.tap(find.text('Satışı Tamamla'));
    await _ilerlet(tester);
    _kayitGonderilenIstektir(bekleyenler, sunucu);

    sunucu.satisBekletme.complete();
    await tester.pumpAndSettle();
  });

  // Ilk gonderim islenmis olabilir: sonraki ret onu islenmemis kilmaz.
  for (final (yanit, neden) in [
    (_ret(401, 'UNAUTHORIZED'), 'UNAUTHORIZED'),
    (_ret(422, 'STOK_YETERSIZ'), 'Araçta yeterli dolu tüp yok.'),
    (_ret(422, 'KASA_UYGUNSUZ'), 'satış yoksa kaydı kapatıp baştan girin'),
    (null, 'bağlanılamadı'),
  ]) {
    testWidgets('yeniden gonderimde "$neden" kaydi silmez', (tester) async {
      final bekleyenler = SahteBekleyenler();
      final sunucu = _SahteSunucu();
      await _girisYapKalemGir(tester, sunucu, bekleyenler: bekleyenler);
      await _bas(tester, 'Satışı Tamamla');

      sunucu.satisYaniti = yanit;
      await _bas(tester, _yenidenGonder);

      expect(sunucu.satisAnahtarlari, hasLength(2));
      expect(find.textContaining(neden), findsOneWidget);
      expect(find.text(_satisKarti), findsOneWidget);
      expect(find.text(_yenidenGonder).hitTestable(), findsOneWidget);
      _kayitGonderilenIstektir(bekleyenler, sunucu);
    });
  }

  testWidgets('sonucu bilinmeyen satis varken yeni satis gonderilmez; yeniden '
      'gonderim yeni sepeti bozmaz', (tester) async {
    final sunucu = _SahteSunucu();
    await _girisYapKalemGir(tester, sunucu);
    await _bas(tester, 'Satışı Tamamla');
    await _kalemGir(tester, fiyat: '700');

    for (final dugme in ['Satışı Tamamla', 'Taslağa Kaydet']) {
      await _bas(tester, dugme);
      expect(sunucu.satisAnahtarlari, hasLength(1));
      expect(find.textContaining('Önce sonucu bilinmeyen'), findsOneWidget);
    }

    sunucu.satisYaniti = _kabul;
    await _bas(tester, _yenidenGonder);
    expect(find.text('₺700'), findsWidgets);

    await _bas(tester, 'Satışı Tamamla');
    expect(sunucu.satisAnahtarlari, hasLength(3));
    expect(sunucu.satisAnahtarlari.toSet(), hasLength(2));
  });

  testWidgets('yeniden gonderim, sonradan secilen kasayi ve yeni sepeti degil '
      'kayittaki istegi tasir', (tester) async {
    final sunucu = _SahteSunucu()..kasalar = [_merkezKasa, _sanayiKasa];
    await _posAc(tester, sunucu, bekleyenler: SahteBekleyenler());
    await _kasaSec(tester, 'Merkez Şube • Kasa 01');
    await _kalemGir(tester);
    await _bas(tester, 'Satışı Tamamla');

    await _kasaSec(tester, 'Sanayi Şube • Kasa 02');
    await _kalemGir(tester, fiyat: '700');
    sunucu.satisYaniti = _kabul;
    await _bas(tester, _yenidenGonder);
    expect(sunucu.satisAnahtarlari, hasLength(2));
    expect(sunucu.satisAnahtarlari.toSet(), hasLength(1));
    expect(sunucu.satisGovdeleri.first['kasaId'], 'kasa-1');
    expect(sunucu.satisGovdeleri.last, sunucu.satisGovdeleri.first);

    // Secim gercekten degismisti: yeni satis ikinci kasaya yazilir.
    await _bas(tester, 'Satışı Tamamla');
    expect(sunucu.satisGovdeleri.last['kasaId'], 'kasa-2');
    expect(sunucu.satisGovdeleri.last['subeId'], 'sube-2');
  });

  testWidgets('kayit yalniz onayla kapanir, satiri cihazda kalir ve yeni satis '
      'yeni anahtarla gider', (tester) async {
    final bekleyenler = SahteBekleyenler();
    final sunucu = _SahteSunucu();
    await _girisYapKalemGir(tester, sunucu, bekleyenler: bekleyenler);
    await _bas(tester, 'Satışı Tamamla');

    await _bas(tester, _kaydiKapat);
    expect(find.textContaining('ikinci kayıt oluşturabilir'), findsOneWidget);
    await _bas(tester, 'Vazgeç');
    expect(find.text(_satisKarti), findsOneWidget);
    expect(bekleyenler.satirlar.values.single.kapatmaZamani, isNull);

    await _bas(tester, _kaydiKapat);
    await _bas(tester, 'Kapat');
    expect(find.text(_satisKarti), findsNothing);
    expect(bekleyenler.satirlar.values.single.kapatmaZamani, isNotNull);
    expect(sunucu.satisAnahtarlari, hasLength(1));

    sunucu.satisYaniti = _kabul;
    await _kalemGir(tester);
    await _bas(tester, 'Satışı Tamamla');
    expect(find.text('Satış tamamlandı'), findsOneWidget);
    expect(sunucu.satisAnahtarlari.toSet(), hasLength(2));
  });

  testWidgets('yeniden gonderimle ayni karede basilan "Kaydı kapat" islenmez', (
    tester,
  ) async {
    final bekleyenler = SahteBekleyenler();
    final sunucu = _SahteSunucu();
    await _girisYapKalemGir(tester, sunucu, bekleyenler: bekleyenler);
    await _bas(tester, 'Satışı Tamamla');

    sunucu.satisYaniti = _kabul;
    await tester.tap(find.text(_yenidenGonder));
    await tester.tap(find.text(_kaydiKapat));
    await tester.pumpAndSettle();

    expect(find.text('Kayıt kapatılsın mı?'), findsNothing);
    expect(find.text('Satış tamamlandı'), findsOneWidget);
    expect(bekleyenler.satirlar, isEmpty);
  });

  testWidgets('kapatma yazilirken yeniden gonderilemez', (tester) async {
    final bekleyenler = SahteBekleyenler()..kapatBekletme = Completer();
    final sunucu = _SahteSunucu();
    await _girisYapKalemGir(tester, sunucu, bekleyenler: bekleyenler);
    await _bas(tester, 'Satışı Tamamla');

    await _bas(tester, _kaydiKapat);
    await tester.tap(find.text('Kapat'));
    await _ilerlet(tester);
    await tester.tap(find.text(_yenidenGonder));
    await _ilerlet(tester);
    expect(sunucu.satisAnahtarlari, hasLength(1));

    bekleyenler.kapatBekletme.complete();
    await tester.pumpAndSettle();
    expect(find.text(_satisKarti), findsNothing);
  });

  testWidgets('kapatma cihaza yazilamazsa kart acik kalir', (tester) async {
    final bekleyenler = SahteBekleyenler();
    await _girisYapKalemGir(tester, _SahteSunucu(), bekleyenler: bekleyenler);
    await _bas(tester, 'Satışı Tamamla');

    bekleyenler.yazilamaz = true;
    await _bas(tester, _kaydiKapat);
    await _bas(tester, 'Kapat');
    expect(find.text('Kayıt kapatılamadı'), findsOneWidget);
    expect(find.text(_satisKarti), findsOneWidget);
  });

  testWidgets(
    'baska kasiyerin kaydi ayrintisiz bildirilir, satisi engellemez',
    (tester) async {
      final bekleyenler = SahteBekleyenler();
      final sunucu = _SahteSunucu();
      await _girisYapKalemGir(tester, sunucu, bekleyenler: bekleyenler);
      await _bas(tester, 'Satışı Tamamla');

      sunucu
        ..kullaniciId = _digerKasiyer
        ..satisYaniti = _kabul;
      await _posAc(tester, sunucu, bekleyenler: bekleyenler);
      expect(find.text(_satisKarti), findsNothing);
      expect(find.text(_yenidenGonder), findsNothing);
      expect(find.textContaining('₺680'), findsNothing);
      expect(find.textContaining('başka bir kullanıcının'), findsOneWidget);

      await _kalemGir(tester);
      await _bas(tester, 'Satışı Tamamla');
      expect(find.text('Satış tamamlandı'), findsOneWidget);
      expect(bekleyenler.satirlar.values.single.kullaniciId, _kasiyer);
    },
  );

  for (final (durum, boz)
      in <(String, void Function(_SahteSunucu, SahteBekleyenler, bool))>[
        ('oturum sahibi', (s, _, bozuk) => s.oturumSahibiOkunamaz = bozuk),
        ('cihaz kaydi', (_, b, bozuk) => b.okunamaz = bozuk),
      ]) {
    testWidgets('$durum okunamazsa POS acilmaz, yeniden denenebilir', (
      tester,
    ) async {
      final bekleyenler = SahteBekleyenler();
      final sunucu = _SahteSunucu();
      boz(sunucu, bekleyenler, true);
      await _posAc(tester, sunucu, bekleyenler: bekleyenler);
      expect(find.text('POS verileri yüklenemedi'), findsOneWidget);
      expect(find.text('Satışı Tamamla'), findsNothing);

      boz(sunucu, bekleyenler, false);
      await _bas(tester, 'Yeniden dene');
      expect(find.text('Satışı Tamamla'), findsOneWidget);
    });
  }

  // Silinemeyen kayit yeni satisi engeller; gizli kalirsa kasiyer nedenini
  // goremez. Ayni satis formda da kalirsa iki anahtarla iki kez gonderilir.
  for (final (yanit, baslik) in [
    (_kabul, 'Satış tamamlandı'),
    (_ret(422, 'SATIS_ODEME'), 'Satış tamamlanamadı'),
  ]) {
    testWidgets('"$baslik" sonrasi silinemeyen kayit formdan karta gecer ve '
        'kapatilabilir', (tester) async {
      final bekleyenler = SahteBekleyenler()..silinemez = true;
      final sunucu = _SahteSunucu()..satisYaniti = yanit;
      await _girisYapKalemGir(tester, sunucu, bekleyenler: bekleyenler);

      await _bas(tester, 'Satışı Tamamla');
      expect(find.text(baslik), findsOneWidget);
      expect(find.text(_satisKarti), findsOneWidget);
      expect(find.widgetWithText(TextField, 'Birim fiyat ₺'), findsNothing);

      bekleyenler.silinemez = false;
      await _bas(tester, _kaydiKapat);
      await _bas(tester, 'Kapat');
      sunucu.satisYaniti = _kabul;
      await _kalemGir(tester);
      await _bas(tester, 'Satışı Tamamla');
      expect(find.text('Satış tamamlandı'), findsOneWidget);
      expect(find.text(_satisKarti), findsNothing);
    });
  }

  // Sunucu ayni anahtarda kaydin bugunku halini doner; kart gunler sonra
  // acilmis olabilir.
  for (final (dugme, durum, baslik, yanlis) in [
    ('Satışı Tamamla', 'IPTAL', 'Satış iptal edilmiş', 'Satış tamamlandı'),
    ('Satışı Tamamla', 'TERS', 'Satış iptal edilmiş', 'Satış tamamlandı'),
    ('Taslağa Kaydet', 'IPTAL', 'Taslak iptal edilmiş', 'Taslak kaydedildi'),
  ]) {
    testWidgets('"$dugme" kaydi yeniden gonderildiginde sunucuda $durum ise '
        '"$baslik" gorunur', (tester) async {
      final bekleyenler = SahteBekleyenler();
      final sunucu = _SahteSunucu();
      await _girisYapKalemGir(tester, sunucu, bekleyenler: bekleyenler);
      await _bas(tester, dugme);

      sunucu.satisYaniti = (
        durum: 201,
        tur: _kabul.tur,
        govde: _kabul.govde.replaceFirst('TAMAMLANDI', durum),
      );
      await _bas(tester, _yenidenGonder);

      expect(find.text(yanlis), findsNothing);
      expect(find.text(baslik), findsOneWidget);
      expect(find.text(_yenidenGonder), findsNothing);
      expect(bekleyenler.satirlar, isEmpty);
    });
  }

  // Kapatan kasiyer satisi bastan girmis olabilir; eski kart gonderilirse
  // satis ikinci kez islenir ve kapatma izi silinir.
  testWidgets('baska pencerede kapatilan kayit buradan gonderilmez', (
    tester,
  ) async {
    final bekleyenler = SahteBekleyenler();
    final sunucu = _SahteSunucu();
    await _girisYapKalemGir(tester, sunucu, bekleyenler: bekleyenler);
    await _bas(tester, 'Satışı Tamamla');
    await bekleyenler.kapat(bekleyenler.satirlar.keys.single);

    sunucu.satisYaniti = _kabul;
    await _bas(tester, _yenidenGonder);

    expect(sunucu.satisAnahtarlari, hasLength(1));
    expect(find.textContaining('başka bir pencerede'), findsOneWidget);
    expect(find.text(_satisKarti), findsNothing);
    expect(bekleyenler.satirlar.values.single.kapatmaZamani, isNotNull);
  });

  testWidgets('yeniden gonderirken cihaz kaydi okunamazsa istek gitmez, kart '
      'kalir', (tester) async {
    final bekleyenler = SahteBekleyenler();
    final sunucu = _SahteSunucu();
    await _girisYapKalemGir(tester, sunucu, bekleyenler: bekleyenler);
    await _bas(tester, 'Satışı Tamamla');

    bekleyenler.okunamaz = true;
    await _bas(tester, _yenidenGonder);

    expect(sunucu.satisAnahtarlari, hasLength(1));
    expect(find.text('Kayıt gönderilmedi'), findsOneWidget);
    expect(find.text(_satisKarti), findsOneWidget);
  });

  testWidgets('ekran kapaliyken cihaza yazilamayan satisin hatasi yutulmaz', (
    tester,
  ) async {
    final bekleyenler = SahteBekleyenler()
      ..yazilamaz = true
      ..acBekletme = Completer();
    final sunucu = _SahteSunucu();
    await _girisYapKalemGir(tester, sunucu, bekleyenler: bekleyenler);

    final yayilan = <Object>[];
    await runZonedGuarded(
      () => tester.tap(find.text('Satışı Tamamla')),
      (hata, _) => yayilan.add(hata),
    );
    await tester.pump();
    await tester.pumpWidget(const SizedBox());
    bekleyenler.acBekletme.complete();
    await tester.pumpAndSettle();

    expect(yayilan, [isStateError]);
    expect(sunucu.istekler, isNot(contains(_satisYolu)));
  });

  testWidgets('baska pencerede acilan kayit bu pencerede de karta gelir', (
    tester,
  ) async {
    final bekleyenler = SahteBekleyenler();
    final sunucu = _SahteSunucu();
    await _girisYapKalemGir(tester, sunucu, bekleyenler: bekleyenler);
    await bekleyenler.ac(
      kullaniciId: _kasiyer,
      idempotencyKey: 'diger-pencere',
      istekJson: '{"kalemler":[]}',
    );

    await _bas(tester, 'Satışı Tamamla');

    expect(sunucu.istekler, isNot(contains(_satisYolu)));
    expect(find.text(_satisKarti), findsOneWidget);
    expect(find.textContaining('Önce sonucu bilinmeyen'), findsOneWidget);
    // Bu penceredeki satis hic gonderilmedi; formda kalir.
    expect(find.text('₺680'), findsWidgets);
  });

  testWidgets('icerigi okunamayan kayit gonderilmez ama kapatilabilir', (
    tester,
  ) async {
    final bekleyenler = SahteBekleyenler();
    await bekleyenler.ac(
      kullaniciId: _kasiyer,
      idempotencyKey: 'eski',
      istekJson: '{"kalemler":"bozuk"}',
    );
    final sunucu = _SahteSunucu();
    await _posAc(tester, sunucu, bekleyenler: bekleyenler);

    expect(find.text(_satisKarti), findsOneWidget);
    await _bas(tester, _yenidenGonder);
    expect(sunucu.istekler, isNot(contains(_satisYolu)));
    await _bas(tester, _kaydiKapat);
    await _bas(tester, 'Kapat');
    expect(find.text(_satisKarti), findsNothing);
  });

  testWidgets('dar pencerede kart tasmaz; kart ve satis dugmeleri tiklanir', (
    tester,
  ) async {
    final bekleyenler = SahteBekleyenler();
    await bekleyenler.ac(
      kullaniciId: _digerKasiyer,
      idempotencyKey: 'diger',
      istekJson: '{}',
    );
    final sunucu = _SahteSunucu();
    await _posAc(
      tester,
      sunucu,
      bekleyenler: bekleyenler,
      yuzey: const Size(1264, 681),
    );
    await _kalemGir(tester);
    await _bas(tester, 'Satışı Tamamla');
    await _kalemGir(tester);
    await tester.tap(find.text('Parçalı'));
    await tester.pumpAndSettle();

    for (final dugme in [
      _yenidenGonder,
      _kaydiKapat,
      'Taslağa Kaydet',
      'Satışı Tamamla',
    ]) {
      expect(find.text(dugme).hitTestable(), findsOneWidget);
    }
  });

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
      final bekleyenler = SahteBekleyenler();
      await _girisYapKalemGir(
        tester,
        sunucu,
        depo: _SahteDepo(),
        bekleyenler: bekleyenler,
      );

      await tester.tap(find.text(dugme));
      await tester.pumpAndSettle();

      expect(find.text(baslik), findsOneWidget);
      expect(find.textContaining(_belirsizSonuc), findsNothing);
      // Ret kesindir: form duzeltilmek uzere acik kalir, kayit silinir.
      expect(find.text('₺680'), findsWidgets);
      expect(bekleyenler.satirlar, isEmpty);

      sunucu.satisYaniti = _kabul;
      await _bas(tester, dugme);
      expect(sunucu.satisAnahtarlari.toSet(), hasLength(1));
      expect(bekleyenler.satirlar, isEmpty);
    });
  }

  testWidgets('anahtar cakismasi onceki gonderimin kayitli oldugunu gosterir; '
      'kayit silinmez', (tester) async {
    final bekleyenler = SahteBekleyenler();
    final sunucu = _SahteSunucu();
    await _girisYapKalemGir(tester, sunucu, bekleyenler: bekleyenler);
    await _bas(tester, 'Satışı Tamamla');

    sunucu.satisYaniti = _ret(409, 'SATIS_IDEMPOTENCY_CONFLICT');
    await _bas(tester, _yenidenGonder);

    expect(sunucu.satisAnahtarlari.toSet(), hasLength(1));
    expect(find.text('Önceki gönderim sunucuda kayıtlı'), findsOneWidget);
    expect(find.text('Satış tamamlanamadı'), findsNothing);
    // Ayni anahtarla yeniden denemek yine cakisir; onerilmez.
    expect(find.textContaining('yeniden deneyin'), findsNothing);
    expect(find.text(_satisKarti), findsOneWidget);
    _kayitGonderilenIstektir(bekleyenler, sunucu);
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
      expect(find.textContaining('₺680'), findsWidgets);

      depo.bozuk = false;
      await _bas(tester, _yenidenGonder);

      expect(sunucu.satisAnahtarlari, hasLength(2));
      expect(sunucu.satisAnahtarlari.toSet(), hasLength(1));
      _zarfGonderilenIstektir(depo, sunucu);
    });
  }
}
