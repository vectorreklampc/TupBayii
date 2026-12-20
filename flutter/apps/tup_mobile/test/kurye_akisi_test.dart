import 'dart:convert';

import 'package:material_ui/material_ui.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:tup_mobile/kurye/gorevler_ekrani.dart';
import 'package:tup_mobile/kurye/kurye_modeli.dart';
import 'package:tup_sync/tup_sync.dart';

const _tenant = '11111111-2222-3333-4444-555555555555';
const _cihaz = 'aaaaaaaa-bbbb-4ccc-8ddd-eeeeeeeeeeee';
const _kullanici = '12345678-9abc-4ef0-9234-56789abcdef0';

/// In-memory OutboxDeposu — uretim/rozet dogrulamasi icin minimal fake.
class _SahteDepo implements OutboxDeposu {
  final Map<String, OutboxZarf> zarflar = {};
  BigInt sira = BigInt.zero;

  @override
  Future<void> ekle(OutboxZarf zarf) async => zarflar[zarf.komutId] = zarf;

  @override
  Future<OutboxZarf?> zarfBul(String komutId) async => zarflar[komutId];

  @override
  Future<OutboxZarf?> siraIleZarfBul({
    required String tenantId,
    required String cihazId,
    required BigInt cihazSirasi,
  }) async {
    for (final z in zarflar.values) {
      if (z.cihazSirasi == cihazSirasi) return z;
    }
    return null;
  }

  @override
  Future<BigInt> sonrakiCihazSirasi({
    required String tenantId,
    required String cihazId,
  }) async => sira += BigInt.one;

  @override
  Future<List<OutboxZarf>> gonderimKuyrugu({
    required String tenantId,
    required String cihazId,
  }) async =>
      zarflar.values
          .where(
            (z) => z.durum == ZarfDurumu.pending && z.discardZamani == null,
          )
          .toList()
        ..sort((a, b) => a.cihazSirasi.compareTo(b.cihazSirasi));

  @override
  Future<int> staleGonderimleriSifirla({
    required String tenantId,
    required String cihazId,
    required Duration esik,
  }) async => 0;

  @override
  Future<List<OutboxZarf>> aksiyonBekleyenler({
    required String tenantId,
    required String cihazId,
  }) async => zarflar.values
      .where(
        (z) =>
            (z.durum == ZarfDurumu.rejected ||
                z.durum == ZarfDurumu.conflicted) &&
            z.discardZamani == null,
      )
      .toList();

  @override
  Future<int> bekleyenSayisi({
    required String tenantId,
    required String cihazId,
  }) async => zarflar.values
      .where(
        (z) =>
            z.durum == ZarfDurumu.pending || z.durum == ZarfDurumu.gonderiliyor,
      )
      .length;

  @override
  Future<void> gonderiliyorIsaretle(String komutId) async => zarflar[komutId] =
      zarflar[komutId]!.kopya(durum: ZarfDurumu.gonderiliyor);

  @override
  Future<void> kabulEdildiIsaretle(String komutId) async =>
      zarflar[komutId] = zarflar[komutId]!.kopya(durum: ZarfDurumu.kabulEdildi);

  @override
  Future<void> reddet(
    String komutId, {
    required String kod,
    String? mesaj,
  }) async => zarflar[komutId] = zarflar[komutId]!.kopya(
    durum: ZarfDurumu.rejected,
    terminalKod: kod,
    terminalMesaj: mesaj,
  );

  @override
  dynamic noSuchMethod(Invocation invocation) =>
      throw UnimplementedError('${invocation.memberName}');
}

SenkronBaglami _baglam(_SahteDepo depo, {SyncKoordinator? koordinator}) => (
  depo: depo,
  uretici: OfflineKomutUretici(
    depo: depo,
    tenantBeyani: _tenant,
    cihazId: _cihaz,
  ),
  koordinator: koordinator,
  tenantId: _tenant,
  cihazId: _cihaz,
);

/// Sirali sonuc donen sahte gonderici.
class _SiraGonderici implements SyncGonderici {
  _SiraGonderici(this.sonuclar);
  final List<SyncSonuc> sonuclar;
  @override
  Future<SyncSonuc> gonder(OutboxZarf zarf) async => sonuclar.removeAt(0);
}

class _Acik implements BaglantiKontrolu {
  @override
  Future<bool> cevrimiciMi() async => true;
}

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

  test('model gecersiz gecisleri kararli reddeder', () async {
    final akis = KuryeAkisModeli();
    final gorev = _gorev();

    // TeslimEt yalniz Yolda iken; bekleyende ret.
    expect(akis.teslimEt(gorev), throwsStateError);
    expect(
      akis.basarisizBildir(
        gorev,
        neden: BasarisizNedeni.musteriYok,
        kuyrugaAl: false,
      ),
      throwsStateError,
    );

    await akis.yolaCik(gorev);
    expect(gorev.durum, GorevAkisDurumu.yolda);

    // YolaCik tekrar cagrilamaz.
    expect(akis.yolaCik(gorev), throwsStateError);

    await akis.teslimEt(gorev);
    // Terminal durumda hicbir gecis kabul edilmez.
    expect(akis.teslimEt(gorev), throwsStateError);
    expect(
      akis.basarisizBildir(
        gorev,
        neden: BasarisizNedeni.diger,
        kuyrugaAl: true,
      ),
      throwsStateError,
    );
  });

  // ---------- TBP-162: kontrollu offline uretim ----------

  test('senkron baglaminda her gecis dogrulanmis zarf uretir; teslim-et '
      'oncekiKomutId zinciri + pending rozeti baglar', () async {
    final depo = _SahteDepo();
    final gorev = _gorev();
    final akis = KuryeAkisModeli(
      gorevler: [gorev],
      senkron: _baglam(depo),
      actorKullaniciId: _kullanici,
    );

    await akis.yolaCik(gorev);
    expect(depo.zarflar, hasLength(1));
    final yola = depo.zarflar.values.single;
    expect(yola.komutTipi, 'gorev-yola-cik');
    expect(yola.durum, ZarfDurumu.pending);
    expect(yola.idempotencyKey, 'gorev-yola-cik:g1');
    expect(jsonDecode(yola.payloadJson)['denemeNo'], 1);

    await akis.teslimEt(gorev);
    expect(depo.zarflar, hasLength(2));
    final teslim = depo.zarflar.values.last;
    expect(teslim.komutTipi, 'teslim-et');
    // §4 cascade: teslim-et onceki (pending) komuta baglanir.
    expect(teslim.oncekiKomutId, yola.komutId);
    expect(gorev.senkronBekliyor, isTrue);
    expect(gorev.senkronRozeti, SenkronRozetDurumu.bekliyor);
    expect(teslim.cihazSirasi, BigInt.from(2));
  });

  test('senkronDurumunuYenile kabul edilen zarf rozeti temizler, terminal '
      'zarf hata rozetine cevirir', () async {
    final depo = _SahteDepo();
    final gorev = _gorev(durum: GorevAkisDurumu.yolda);
    final hata = _gorev(id: 'g2', durum: GorevAkisDurumu.yolda);
    final akis = KuryeAkisModeli(
      gorevler: [gorev, hata],
      senkron: _baglam(depo),
      actorKullaniciId: _kullanici,
    );

    await akis.teslimEt(gorev);
    await akis.teslimEt(hata);
    expect(gorev.senkronBekliyor, isTrue);
    expect(hata.senkronBekliyor, isTrue);

    await depo.kabulEdildiIsaretle(gorev.sonKomutId!);
    await depo.reddet(hata.sonKomutId!, kod: 'FIYAT_UYUMSUZ');
    await akis.senkronDurumunuYenile();

    expect(gorev.senkronRozeti, SenkronRozetDurumu.yok);
    expect(hata.senkronRozeti, SenkronRozetDurumu.hata);
  });

  test('senkron baglami yoksa zarf uretilmez, davranis yerel kalir', () async {
    final gorev = _gorev();
    final akis = KuryeAkisModeli(gorevler: [gorev]);

    await akis.yolaCik(gorev);
    await akis.teslimEt(gorev);

    expect(gorev.durum, GorevAkisDurumu.teslimEdildi);
    expect(gorev.senkronBekliyor, isFalse);
    expect(gorev.sonKomutId, isNull);
  });

  testWidgets('teslim-et sonrasi karta SENKRON rozeti basilir', (tester) async {
    final depo = _SahteDepo();
    final gorev = _gorev();
    final akis = KuryeAkisModeli(
      gorevler: [gorev],
      senkron: _baglam(depo),
      actorKullaniciId: _kullanici,
    );

    await akis.yolaCik(gorev);
    await akis.teslimEt(gorev);
    await _ac(tester, akis);

    expect(find.text('TAMAMLANDI'), findsOneWidget);
    expect(find.text('SENKRON'), findsOneWidget);
  });

  // ---------- TBP-163: KAYIP_KOMUT yuzeyi ----------

  OutboxZarf seedZarf(int n, ZarfDurumu durum) => OutboxZarf(
    komutId: '00000000-0000-7000-8000-${n.toString().padLeft(12, '0')}',
    idempotencyKey: 'seed-$n',
    tenantBeyani: _tenant,
    actorKullaniciId: _kullanici,
    cihazId: _cihaz,
    cihazSirasi: BigInt.from(n),
    komutTipi: 'teslim-et',
    payloadJson: '{}',
    olusturmaZamaniClient: DateTime.utc(2026, 12, 20),
    zarfRevizyonu: 1,
    durum: durum,
  );

  testWidgets('kalici sira boslugu KAYIP_KOMUT bandini basar', (tester) async {
    final depo = _SahteDepo();
    // Sira 1 terminal (server hic islemedi — kalici bosluk), sira 2
    // pending; server kabulunde eksikSiralar=[1] doner.
    for (final z in [
      seedZarf(1, ZarfDurumu.rejected),
      seedZarf(2, ZarfDurumu.pending),
    ]) {
      depo.zarflar[z.komutId] = z;
    }
    final koordinator = SyncKoordinator(
      depo: depo,
      gonderici: _SiraGonderici([
        SyncKabul(sonIslenenSira: BigInt.two, eksikSiralar: [BigInt.one]),
        SyncKabul(sonIslenenSira: BigInt.from(3)),
      ]),
      baglanti: _Acik(),
    );
    final akis = KuryeAkisModeli(
      gorevler: const [],
      senkron: _baglam(depo, koordinator: koordinator),
      actorKullaniciId: _kullanici,
    );

    await akis.senkronDurumunuYenile();

    expect(akis.kayipKomutVar, isTrue);
    expect(akis.kayipSiralar, [BigInt.one]);

    // §5 sessiz kalmaz: server sonraki kabulde eksik listesini tekrar
    // donmezse bile bildirim kullanici aksiyonuna kadar korunur.
    final z3 = seedZarf(3, ZarfDurumu.pending);
    depo.zarflar[z3.komutId] = z3;
    await akis.senkronDurumunuYenile();
    expect(akis.kayipKomutVar, isTrue);
    expect(akis.kayipSiralar, [BigInt.one]);

    await _ac(tester, akis);
    expect(find.textContaining('KAYIP_KOMUT'), findsOneWidget);

    // Band dokunmasi Conflict Review'i acar ve bildirimi tuketir.
    await tester.tap(find.textContaining('KAYIP_KOMUT'));
    await tester.pumpAndSettle();
    expect(find.text('Conflict Review'), findsOneWidget);
    expect(akis.kayipKomutVar, isFalse);
  });
}
