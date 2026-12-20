import 'package:test/test.dart';
import 'package:tup_sync/tup_sync.dart';

const _tenant = '11111111-2222-3333-4444-555555555555';
const _cihaz = 'aaaaaaaa-bbbb-4ccc-8ddd-eeeeeeeeeeee';
const _kullanici = '12345678-9abc-4ef0-9234-56789abcdef0';

/// Uretici testleri icin minimal in-memory depo: sira sayaci + depolama.
class _Depo implements OutboxDeposu {
  final Map<String, OutboxZarf> zarflar = {};
  BigInt sira = BigInt.zero;
  int siraOkumaSayisi = 0;
  int eklemeSayisi = 0;
  bool birKezSiraCakismasi = false;

  @override
  Future<void> ekle(OutboxZarf zarf) async {
    eklemeSayisi++;
    if (birKezSiraCakismasi) {
      birKezSiraCakismasi = false;
      throw OutboxSiraCakismasi(_cihaz, BigInt.one);
    }
    zarflar[zarf.komutId] = zarf;
  }

  @override
  Future<BigInt> sonrakiCihazSirasi({
    required String tenantId,
    required String cihazId,
  }) async {
    siraOkumaSayisi++;
    return sira += BigInt.one;
  }

  @override
  dynamic noSuchMethod(Invocation invocation) =>
      throw UnimplementedError('${invocation.memberName}');
}

OfflineKomutUretici _uretici(_Depo depo) =>
    OfflineKomutUretici(depo: depo, tenantBeyani: _tenant, cihazId: _cihaz);

void main() {
  late _Depo depo;
  late OfflineKomutUretici uretici;

  setUp(() {
    depo = _Depo();
    uretici = _uretici(depo);
  });

  Future<KomutUretimSonuc> uret(
    String tip, {
    String? oncekiKomutId,
    String anahtar = 'anahtar-1',
  }) => uretici.urete(
    komutTipi: tip,
    actorKullaniciId: _kullanici,
    idempotencyKey: anahtar,
    payloadJson: '{"miktar":1}',
    oncekiKomutId: oncekiKomutId,
  );

  test('acik tip dogrulanmis Pending zarf uretir ve kuyruga yazar', () async {
    final sonuc = await uret('teslim-et');

    expect(sonuc, isA<KomutKuyrugaAlindi>());
    final zarf = (sonuc as KomutKuyrugaAlindi).zarf;
    expect(sonuc.pendingEtkili, isTrue);
    expect(zarf.durum, ZarfDurumu.pending);
    expect(zarf.komutTipi, 'teslim-et');
    expect(zarf.tenantBeyani, _tenant);
    expect(zarf.actorKullaniciId, _kullanici);
    expect(zarf.cihazSirasi, BigInt.one);
    expect(depo.zarflar[zarf.komutId], same(zarf));
  });

  test('pendingEtkili bayragi yalniz §3 alt kumesi icin true', () async {
    final pending = await uret('satis-tamamla', anahtar: 'a');
    final normal = await uret('gorev-yola-cik', anahtar: 'b');

    expect((pending as KomutKuyrugaAlindi).pendingEtkili, isTrue);
    expect((normal as KomutKuyrugaAlindi).pendingEtkili, isFalse);
  });

  test('kapali tip zarf uretmez — KomutKapali doner', () async {
    for (final tip in ['ters-satis', 'tahsilat-olustur', 'kasa-gun-kapat']) {
      final sonuc = await uret(tip);
      expect(sonuc, isA<KomutKapali>());
      expect((sonuc as KomutKapali).komutTipi, tip);
    }
    expect(depo.zarflar, isEmpty);
    expect(depo.siraOkumaSayisi, 0);
    expect(depo.eklemeSayisi, 0);
  });

  test('oncekiKomutId §4 cascade baglantisi olarak tasinir', () async {
    final ilk = (await uret('gorev-yola-cik') as KomutKuyrugaAlindi).zarf;
    final ikinci =
        (await uret('teslim-et', oncekiKomutId: ilk.komutId)
                as KomutKuyrugaAlindi)
            .zarf;

    expect(ikinci.oncekiKomutId, ilk.komutId);
    expect(ikinci.cihazSirasi, BigInt.from(2));
  });

  test('sira cakismasinda sayac yeniden okunup tek kez tekrarlanir', () async {
    depo.birKezSiraCakismasi = true;

    final sonuc = await uret('teslim-et');

    expect(sonuc, isA<KomutKuyrugaAlindi>());
    expect(depo.siraOkumaSayisi, 2);
    final zarf = (sonuc as KomutKuyrugaAlindi).zarf;
    expect(zarf.cihazSirasi, BigInt.from(2));
    expect(depo.zarflar[zarf.komutId], same(zarf));
  });

  test('EndpointYokSyncGonderici durust gecici hata dondurur', () async {
    const gonderici = EndpointYokSyncGonderici();
    final zarf = OutboxZarf(
      komutId: '00000000-0000-7000-8000-000000000001',
      idempotencyKey: 'k',
      tenantBeyani: _tenant,
      actorKullaniciId: _kullanici,
      cihazId: _cihaz,
      cihazSirasi: BigInt.one,
      komutTipi: 'teslim-et',
      payloadJson: '{}',
      olusturmaZamaniClient: DateTime.utc(2026, 1, 1),
      zarfRevizyonu: 1,
      durum: ZarfDurumu.pending,
    );
    expect(await gonderici.gonder(zarf), isA<SyncGeciciHata>());
  });
}
