import 'package:material_ui/material_ui.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:tup_mobile/kurye/gorevler_ekrani.dart';
import 'package:tup_mobile/kurye/kurye_modeli.dart';
import 'package:tup_mobile/senkron/conflict_review_ekrani.dart';
import 'package:tup_sync/tup_sync.dart';

/// TBP-161 Conflict Review: sozlesme §4/§6 — terminal `Rejected`/
/// `Conflicted` zarflar rozetle listelenir, "Tekrar dene" YENI zarf
/// uretir (orijinal terminal kayit immutable kalir), discard kaydi
/// koruyarak aktif listeden cikarir.

const _tenant = '11111111-1111-1111-1111-111111111111';
const _actor = '22222222-2222-2222-2222-222222222222';
const _cihaz = '33333333-3333-3333-3333-333333333333';

class _FakeOutboxDeposu implements OutboxDeposu {
  final List<OutboxZarf> zarflar = [];

  @override
  Future<void> ekle(OutboxZarf zarf) async {
    ZarfDogrulayici.dogrula(zarf);
    zarflar.add(zarf);
  }

  @override
  Future<OutboxZarf?> zarfBul(String komutId) async {
    for (final z in zarflar) {
      if (z.komutId == komutId) return z;
    }
    return null;
  }

  @override
  Future<OutboxZarf?> tekrarBul(String komutId) async {
    OutboxZarf? bulunan;
    for (final z in zarflar) {
      if (z.tekrarDenenenKomutId == komutId &&
          (bulunan == null || z.cihazSirasi > bulunan.cihazSirasi)) {
        bulunan = z;
      }
    }
    return bulunan;
  }

  @override
  Future<OutboxZarf?> siraIleZarfBul({
    required String tenantId,
    required String cihazId,
    required BigInt cihazSirasi,
  }) async {
    for (final z in zarflar) {
      if (z.tenantBeyani == tenantId &&
          z.cihazId == cihazId &&
          z.cihazSirasi == cihazSirasi) {
        return z;
      }
    }
    return null;
  }

  @override
  Future<BigInt> sonrakiCihazSirasi({
    required String tenantId,
    required String cihazId,
  }) async {
    var maks = BigInt.zero;
    for (final z in zarflar) {
      if (z.tenantBeyani == tenantId &&
          z.cihazId == cihazId &&
          z.cihazSirasi > maks) {
        maks = z.cihazSirasi;
      }
    }
    return maks + BigInt.one;
  }

  @override
  Future<List<OutboxZarf>> gonderimKuyrugu({
    required String tenantId,
    required String cihazId,
  }) async => zarflar.where((z) => z.durum == ZarfDurumu.pending).toList();

  @override
  Future<int> bekleyenSayisi({
    required String tenantId,
    required String cihazId,
  }) async => zarflar
      .where(
        (z) =>
            z.durum == ZarfDurumu.pending || z.durum == ZarfDurumu.gonderiliyor,
      )
      .length;

  @override
  Future<List<OutboxZarf>> aksiyonBekleyenler({
    required String tenantId,
    required String cihazId,
  }) async => zarflar
      .where(
        (z) =>
            (z.durum == ZarfDurumu.rejected ||
                z.durum == ZarfDurumu.conflicted) &&
            z.discardZamani == null,
      )
      .toList();

  @override
  Future<void> gonderiliyorIsaretle(String komutId) async =>
      _degistir(komutId, (z) => z.kopya(durum: ZarfDurumu.gonderiliyor));

  @override
  Future<void> kabulEdildiIsaretle(String komutId) async =>
      _degistir(komutId, (z) => z.kopya(durum: ZarfDurumu.kabulEdildi));

  @override
  Future<void> reddet(
    String komutId, {
    required String kod,
    String? mesaj,
  }) async => _degistir(
    komutId,
    (z) => z.kopya(
      durum: ZarfDurumu.rejected,
      terminalKod: kod,
      terminalMesaj: mesaj,
    ),
  );

  @override
  Future<void> conflictIsaretle(
    String komutId, {
    required String kod,
    String? mesaj,
  }) async => _degistir(
    komutId,
    (z) => z.kopya(
      durum: ZarfDurumu.conflicted,
      terminalKod: kod,
      terminalMesaj: mesaj,
    ),
  );

  @override
  Future<void> denemeBasarisiz(String komutId) async => _degistir(
    komutId,
    (z) => z.kopya(durum: ZarfDurumu.pending, denemeSayisi: z.denemeSayisi + 1),
  );

  @override
  Future<void> lisansBeklet(String komutId) async =>
      _degistir(komutId, (z) => z.kopya(durum: ZarfDurumu.pending));

  @override
  Future<void> discard(String komutId) async =>
      _degistir(komutId, (z) => z.kopya(discardZamani: DateTime.now()));

  @override
  Future<int> staleGonderimleriSifirla({
    required String tenantId,
    required String cihazId,
    required Duration esik,
  }) async => 0;

  void _degistir(String komutId, OutboxZarf Function(OutboxZarf) f) {
    final i = zarflar.indexWhere((z) => z.komutId == komutId);
    zarflar[i] = f(zarflar[i]);
  }
}

OutboxZarf _zarf({BigInt? sira}) {
  final z = ZarfDogrulayici.uret(
    idempotencyKey: ZarfDogrulayici.yeniKomutId(),
    tenantBeyani: _tenant,
    actorKullaniciId: _actor,
    cihazId: _cihaz,
    cihazSirasi: sira ?? BigInt.one,
    komutTipi: 'teslim-et',
    payloadJson: '{"gorevId":"g1"}',
  );
  return z;
}

Future<void> _ac(WidgetTester tester, _FakeOutboxDeposu depo) async {
  tester.view.physicalSize = const Size(1080, 2400);
  tester.view.devicePixelRatio = 1;
  addTearDown(tester.view.reset);
  await tester.pumpWidget(
    MaterialApp(
      home: ConflictReviewEkrani(
        depo: depo,
        tenantId: _tenant,
        cihazId: _cihaz,
      ),
    ),
  );
  await tester.pumpAndSettle();
}

void main() {
  testWidgets('terminal zarflar rozet ve kod ile listelenir', (tester) async {
    final depo = _FakeOutboxDeposu();
    final z1 = _zarf(sira: BigInt.from(5));
    final z2 = _zarf(sira: BigInt.from(6));
    depo.zarflar.addAll([
      z1.kopya(
        durum: ZarfDurumu.rejected,
        terminalKod: 'FIYAT_UYUMSUZ',
        terminalMesaj: 'Server fiyat 120 TL bekledi, zarf 115 TL tasiyor.',
      ),
      z2.kopya(
        durum: ZarfDurumu.conflicted,
        terminalKod: 'COZULEMEDI',
        terminalMesaj: 'Stok cakismasi cozumleyici bulamadi.',
        denemeSayisi: 3,
      ),
    ]);
    await _ac(tester, depo);
    expect(find.text('Çözüm bekleyen 2 komut'), findsOneWidget);
    expect(find.text('Rejected'), findsOneWidget);
    expect(find.text('Conflicted'), findsOneWidget);
    expect(find.text('FIYAT_UYUMSUZ'), findsOneWidget);
    expect(find.text('COZULEMEDI'), findsOneWidget);
    expect(find.text('Sıra 5 · 0 deneme'), findsOneWidget);
    expect(find.text('Sıra 6 · 3 deneme'), findsOneWidget);
  });

  testWidgets('bos durum gorunur', (tester) async {
    await _ac(tester, _FakeOutboxDeposu());
    expect(find.text('Çözüm bekleyen komut yok'), findsOneWidget);
  });

  testWidgets('tekrar dene yeni zarf uretir; orijinal terminal kalir', (
    tester,
  ) async {
    final depo = _FakeOutboxDeposu();
    final orijinal = _zarf(
      sira: BigInt.from(5),
    ).kopya(durum: ZarfDurumu.rejected, terminalKod: 'FIYAT_UYUMSUZ');
    depo.zarflar.add(orijinal);
    await _ac(tester, depo);
    await tester.tap(find.text('Tekrar dene'));
    await tester.pumpAndSettle();
    expect(depo.zarflar, hasLength(2));
    final yeni = depo.zarflar.last;
    expect(yeni.durum, ZarfDurumu.pending);
    expect(yeni.komutId, isNot(orijinal.komutId));
    expect(yeni.idempotencyKey, isNot(orijinal.idempotencyKey));
    expect(yeni.komutTipi, orijinal.komutTipi);
    expect(yeni.payloadJson, orijinal.payloadJson);
    expect(yeni.cihazSirasi, BigInt.from(6));
    expect(yeni.oncekiKomutId, isNull);
    expect(yeni.tekrarDenenenKomutId, orijinal.komutId);
    // §6: terminal kayit immutable — orijinal aynen korunur.
    expect(depo.zarflar.first, same(orijinal));
    // Pending rozeti gorunur.
    expect(find.text('1 bekliyor'), findsOneWidget);
  });

  testWidgets('bagimli komut retryi oncul bagini korur (§4)', (tester) async {
    final depo = _FakeOutboxDeposu();
    final onculId = ZarfDogrulayici.yeniKomutId();
    final bagimli = ZarfDogrulayici.uret(
      idempotencyKey: ZarfDogrulayici.yeniKomutId(),
      tenantBeyani: _tenant,
      actorKullaniciId: _actor,
      cihazId: _cihaz,
      cihazSirasi: BigInt.from(7),
      komutTipi: 'satis-tamamla',
      payloadJson: '{"tutar":120}',
      oncekiKomutId: onculId,
    ).kopya(durum: ZarfDurumu.rejected, terminalKod: 'BAGIMLI_REDDEDILDI');
    depo.zarflar.add(bagimli);
    await _ac(tester, depo);
    await tester.tap(find.text('Tekrar dene'));
    await tester.pumpAndSettle();
    final yeni = depo.zarflar.last;
    // Retry reddedilen zarfa degil orijinalin onculune baglanir —
    // §4: bagimli komut oncul KabulEdildi olmadan gonderilemez.
    expect(yeni.oncekiKomutId, onculId);
    expect(yeni.tekrarDenenenKomutId, bagimli.komutId);
    expect(yeni.komutId, isNot(onculId));
    expect(yeni.durum, ZarfDurumu.pending);
  });

  testWidgets('yerine-gecen varsa ikinci retry uretilmez', (tester) async {
    final depo = _FakeOutboxDeposu();
    final orijinal = _zarf(
      sira: BigInt.from(5),
    ).kopya(durum: ZarfDurumu.rejected, terminalKod: 'FIYAT_UYUMSUZ');
    depo.zarflar.add(orijinal);
    await _ac(tester, depo);
    await tester.tap(find.text('Tekrar dene'));
    await tester.pumpAndSettle();
    expect(depo.zarflar, hasLength(2));
    // Ayni terminal zarfa ikinci kez "Tekrar dene" — canli
    // yerine-gecen varken yeni zarf uretilmez (cift etki korumasi).
    await tester.tap(find.text('Tekrar dene'));
    await tester.pumpAndSettle();
    expect(depo.zarflar, hasLength(2));
  });

  testWidgets('discard kaydi korur, aktif listeden cikarir', (tester) async {
    final depo = _FakeOutboxDeposu();
    final z = _zarf().kopya(
      durum: ZarfDurumu.conflicted,
      terminalKod: 'COZULEMEDI',
    );
    depo.zarflar.add(z);
    await _ac(tester, depo);
    await tester.tap(find.text('Kaldır'));
    await tester.pumpAndSettle();
    expect(find.text('Çözüm bekleyen komut yok'), findsOneWidget);
    final kayit = await depo.zarfBul(z.komutId);
    expect(kayit, isNotNull);
    expect(kayit!.discardZamani, isNotNull);
    expect(kayit.durum, ZarfDurumu.conflicted);
  });

  testWidgets('gorevler ekraninda Senkron tile Conflict Review acar', (
    tester,
  ) async {
    final depo = _FakeOutboxDeposu();
    depo.zarflar.add(
      _zarf().kopya(durum: ZarfDurumu.rejected, terminalKod: 'FIYAT_UYUMSUZ'),
    );
    tester.view.physicalSize = const Size(1080, 2600);
    tester.view.devicePixelRatio = 1;
    addTearDown(tester.view.reset);
    await tester.pumpWidget(
      MaterialApp(
        home: KuryeGorevlerEkrani(
          akis: KuryeAkisModeli(
            kuryeAdi: 'Mehmet Kaya',
            gorevler: const [],
            actorKullaniciId: _actor,
            senkron: (
              depo: depo,
              uretici: OfflineKomutUretici(
                depo: depo,
                tenantBeyani: _tenant,
                cihazId: _cihaz,
              ),
              koordinator: null,
              tenantId: _tenant,
              cihazId: _cihaz,
            ),
          ),
        ),
      ),
    );
    await tester.pumpAndSettle();
    await tester.tap(find.byIcon(Icons.sync));
    await tester.pumpAndSettle();
    expect(find.text('Conflict Review'), findsOneWidget);
    expect(find.text('FIYAT_UYUMSUZ'), findsOneWidget);
  });
}
