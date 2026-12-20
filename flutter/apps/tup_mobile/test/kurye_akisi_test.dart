import 'package:material_ui/material_ui.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:tup_mobile/kurye/gorevler_ekrani.dart';
import 'package:tup_mobile/kurye/kurye_modeli.dart';

/// TBP-134 kurye akisi widget katmani: Figma 32:37 / 32:92 / 70:526
/// ekranlarinin durum gecisleri, sozlesme §2.2-2.3 guard'lari ve
/// stepper sinirlari dogrulanir. Backend yuzeyi yok; model sahte
/// gorevlerle beslenir.
KuryeGorev _gorev({
  String id = 'g1',
  String belgeNo = 'ORD-2026-000121',
  GorevAkisDurumu durum = GorevAkisDurumu.bekliyor,
  int beklenenBos = 1,
  bool gecikti = false,
}) {
  return KuryeGorev(
    id: id,
    musteriAdi: 'Kara Market',
    telefon: '0532 456 78 90',
    adres: 'Merkez Mah. Atatürk Cad. No:25',
    belgeNo: belgeNo,
    kalemler: [
      GorevKalemi(
        tupAdi: '12 KG Ev Tüpü',
        teslimDolu: 1,
        beklenenBos: beklenenBos,
      ),
    ],
    aracDolu: 18,
    aracBos: 7,
    gecikti: gecikti,
    durum: durum,
  );
}

Future<void> _ac(WidgetTester tester, KuryeAkisModeli akis) async {
  // Liste lazy-build ettiginden gorev kartlarinin gorunur olmasi icin
  // telefon oraninda genis bir test yuzeyi kullanilir.
  tester.view.physicalSize = const Size(1080, 2600);
  tester.view.devicePixelRatio = 1;
  addTearDown(tester.view.reset);
  await tester.pumpWidget(MaterialApp(home: KuryeGorevlerEkrani(akis: akis)));
  await tester.pumpAndSettle();
}

void main() {
  testWidgets('gorev listesi kartlari ve ozet sayaclari gorunur', (
    tester,
  ) async {
    final akis = KuryeAkisModeli(
      kuryeAdi: 'Mehmet Kaya',
      gorevler: [
        _gorev(),
        _gorev(id: 'g2', belgeNo: 'ORD-2026-000122', gecikti: true),
        _gorev(
          id: 'g3',
          belgeNo: 'ORD-2026-000123',
          durum: GorevAkisDurumu.yolda,
        ),
      ],
    );

    await _ac(tester, akis);

    expect(find.text('Mehmet Kaya'), findsOneWidget);
    expect(find.text('Bugünkü görevlerin hazır.'), findsOneWidget);
    expect(find.text('BEKLİYOR'), findsOneWidget);
    expect(find.text('GECİKEN'), findsOneWidget);
    expect(find.text('YOLDA'), findsOneWidget);
    expect(find.text('Teslimatı Aç'), findsNWidgets(3));
  });

  testWidgets('bekleyen filtre chipi yalniz bekleyen kartlari gosterir', (
    tester,
  ) async {
    final akis = KuryeAkisModeli(
      gorevler: [
        _gorev(belgeNo: 'ORD-2026-000121'),
        _gorev(
          id: 'g2',
          belgeNo: 'ORD-2026-000122',
          durum: GorevAkisDurumu.yolda,
        ),
      ],
    );

    await _ac(tester, akis);
    // Ozet kartindaki 'Bekleyen' etiketiyle cakisir; chip ikinci eslesme.
    await tester.tap(find.text('Bekleyen').last);
    await tester.pumpAndSettle();

    expect(find.text('ORD-2026-000121'), findsOneWidget);
    expect(find.text('ORD-2026-000122'), findsNothing);
  });

  testWidgets('detayda yola cik -> teslim et akisi karti tamamlandi yapar', (
    tester,
  ) async {
    final gorev = _gorev();
    final akis = KuryeAkisModeli(gorevler: [gorev]);

    await _ac(tester, akis);
    await tester.tap(find.text('Teslimatı Aç'));
    await tester.pumpAndSettle();

    // Bekliyor durumunda tek aksiyon: Yola Çık.
    expect(find.text('Yola Çık'), findsOneWidget);
    expect(find.text('Teslim Et'), findsNothing);
    expect(find.text('Başarısız'), findsNothing);

    await tester.tap(find.text('Yola Çık'));
    await tester.pumpAndSettle();

    // Yolda durumunda Figma aksiyon bari: Başarısız + Teslim Et.
    expect(find.text('Teslim Et'), findsOneWidget);
    expect(find.text('Başarısız'), findsOneWidget);
    expect(find.text('Yola Çık'), findsNothing);

    await tester.tap(find.text('Teslim Et'));
    await tester.pumpAndSettle();

    expect(find.text('TAMAMLANDI'), findsOneWidget);
    expect(gorev.durum, GorevAkisDurumu.teslimEdildi);
  });

  testWidgets('alinan EMPTY stepper beklenen toplamla sinirlanir', (
    tester,
  ) async {
    final gorev = _gorev(beklenenBos: 1);
    final akis = KuryeAkisModeli(gorevler: [gorev]);

    await _ac(tester, akis);
    await tester.tap(find.text('Teslimatı Aç'));
    await tester.pumpAndSettle();

    await tester.tap(find.byIcon(Icons.add));
    await tester.pumpAndSettle();
    await tester.tap(find.byIcon(Icons.add));
    await tester.pumpAndSettle();

    // Beklenen EMPTY 1; ust sinir asilamaz.
    expect(gorev.alinanBos, 1);

    await tester.tap(find.byIcon(Icons.remove));
    await tester.pumpAndSettle();
    await tester.tap(find.byIcon(Icons.remove));
    await tester.pumpAndSettle();

    // Alt sinir 0.
    expect(gorev.alinanBos, 0);
  });

  testWidgets('basarisiz ekrani neden secilmeden kaydedemez; kuyruga al '
      'seciliyse gorev bekleyene doner', (tester) async {
    final gorev = _gorev(durum: GorevAkisDurumu.yolda);
    final akis = KuryeAkisModeli(gorevler: [gorev]);

    await _ac(tester, akis);
    await tester.tap(find.text('Teslimatı Aç'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Başarısız'));
    await tester.pumpAndSettle();

    expect(find.text('Teslimat Başarısız'), findsOneWidget);
    expect(find.text('Araç stoku değişmez'), findsOneWidget);
    expect(find.text('Yeniden teslimat kuyruğuna al'), findsOneWidget);

    // Neden secilmeden buton pasif kalir.
    final kaydetIlk = tester.widget<FilledButton>(
      find.widgetWithText(FilledButton, 'Başarısız Kaydet'),
    );
    expect(kaydetIlk.onPressed, isNull);

    // Kapali kume dropdown'dan neden sec.
    await tester.tap(find.text('Neden seçin'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Müşteri adreste yok').last);
    await tester.pumpAndSettle();

    final kaydet = tester.widget<FilledButton>(
      find.widgetWithText(FilledButton, 'Başarısız Kaydet'),
    );
    expect(kaydet.onPressed, isNotNull);
    await tester.tap(find.text('Başarısız Kaydet'));
    await tester.pumpAndSettle();

    // Basarisiz ekrani kapandi; toggle acik oldugundan gorev
    // yeniden kuyrukta (bekliyor) gorunur — yeni deneme numarasiyla.
    expect(find.text('Teslimat Detayı'), findsOneWidget);
    expect(gorev.durum, GorevAkisDurumu.bekliyor);
    expect(gorev.denemeNo, 2);
    expect(find.text('Yola Çık'), findsOneWidget);
  });

  testWidgets('kuyruga al kapaliysa basarisiz kaydi gorevi terminal yapar', (
    tester,
  ) async {
    final gorev = _gorev(durum: GorevAkisDurumu.yolda);
    final akis = KuryeAkisModeli(gorevler: [gorev]);

    await _ac(tester, akis);
    await tester.tap(find.text('Teslimatı Aç'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Başarısız'));
    await tester.pumpAndSettle();

    await tester.tap(find.byType(Switch));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Neden seçin'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Adres hatalı veya eksik').last);
    await tester.pumpAndSettle();
    await tester.tap(find.text('Başarısız Kaydet'));
    await tester.pumpAndSettle();

    expect(gorev.durum, GorevAkisDurumu.basarisiz);
    expect(find.text('Görev kapatıldı'), findsOneWidget);
  });

  test('model gecersiz gecisleri kararli reddeder', () {
    final akis = KuryeAkisModeli();
    final gorev = _gorev();

    // TeslimEt yalniz Yolda iken; bekleyende ret.
    expect(() => akis.teslimEt(gorev), throwsStateError);
    expect(
      () => akis.basarisizBildir(
        gorev,
        neden: BasarisizNedeni.musteriYok,
        kuyrugaAl: false,
      ),
      throwsStateError,
    );

    akis.yolaCik(gorev);
    expect(gorev.durum, GorevAkisDurumu.yolda);

    // YolaCik tekrar cagrilamaz.
    expect(() => akis.yolaCik(gorev), throwsStateError);

    akis.teslimEt(gorev);
    // Terminal durumda hicbir gecis kabul edilmez.
    expect(() => akis.teslimEt(gorev), throwsStateError);
    expect(
      () => akis.basarisizBildir(
        gorev,
        neden: BasarisizNedeni.diger,
        kuyrugaAl: true,
      ),
      throwsStateError,
    );
  });
}
