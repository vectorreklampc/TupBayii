import 'package:test/test.dart';
import 'package:tup_sync/tup_sync.dart';

const _tenant = '11111111-2222-3333-4444-555555555555';
const _cihaz = 'aaaaaaaa-bbbb-4ccc-8ddd-eeeeeeeeeeee';
const _kullanici = '12345678-9abc-4ef0-9234-56789abcdef0';
const _komutId = '00000000-0000-7000-8000-000000000001';

OutboxZarf _zarf({
  String komutId = _komutId,
  String komutTipi = 'satis-tamamla',
  int zarfRevizyonu = 1,
  String? oncekiKomutId,
  ZarfDurumu durum = ZarfDurumu.pending,
  String idempotencyKey = 'idem-1',
  String tenantBeyani = _tenant,
  String actorKullaniciId = _kullanici,
  String cihazId = _cihaz,
  BigInt? cihazSirasi,
  String payloadJson = '{}',
}) => OutboxZarf(
  komutId: komutId,
  idempotencyKey: idempotencyKey,
  tenantBeyani: tenantBeyani,
  actorKullaniciId: actorKullaniciId,
  cihazId: cihazId,
  cihazSirasi: cihazSirasi ?? BigInt.one,
  komutTipi: komutTipi,
  payloadJson: payloadJson,
  olusturmaZamaniClient: DateTime.utc(2026, 12, 20, 10),
  oncekiKomutId: oncekiKomutId,
  zarfRevizyonu: zarfRevizyonu,
  durum: durum,
);

void main() {
  group('komut tipi kumesi (§3)', () {
    test('Acik matris tipleri dogrulamayi gecer', () {
      for (final tip in KomutTipiKumesi.acik) {
        expect(
          () => ZarfDogrulayici.dogrula(_zarf(komutTipi: tip)),
          returnsNormally,
          reason: tip,
        );
      }
    });

    test('Kapali tipler zarfa alinamaz — KOMUT_TIPI_BILINMIYOR', () {
      for (final tip in [
        'ters-satis',
        'tahsilat-yaz',
        'gun-kapat',
        'duzeltme-kaydi',
        'siparis-dispatch',
        'bilinmeyen-tip',
      ]) {
        expect(
          () => ZarfDogrulayici.dogrula(_zarf(komutTipi: tip)),
          throwsA(
            isA<ZarfDogrulamaHatasi>()
                .having((e) => e.kod, 'kod', 'KOMUT_TIPI_BILINMIYOR')
                .having((e) => e.alan, 'alan', 'komutTipi'),
          ),
          reason: tip,
        );
      }
    });

    test('pendingEtkili alt kume sozlesmeyle uyumlu', () {
      expect(
        KomutTipiKumesi.pendingEtkili,
        unorderedEquals(<String>{'satis-tamamla', 'teslim-et'}),
      );
      expect(
        KomutTipiKumesi.pendingEtkili.every(KomutTipiKumesi.acikMi),
        isTrue,
      );
    });
  });

  group('alan dogrulamasi', () {
    test('gecerli zarf dogrulamayi gecer', () {
      expect(() => ZarfDogrulayici.dogrula(_zarf()), returnsNormally);
    });

    test('komutId uuidv7 biciminde olmali', () {
      for (final id in [
        'k1',
        '00000000-0000-4000-8000-000000000001', // v4
        '',
      ]) {
        expect(
          () => ZarfDogrulayici.dogrula(_zarf(komutId: id)),
          throwsA(
            isA<ZarfDogrulamaHatasi>()
                .having((e) => e.kod, 'kod', 'ZARF_ALAN')
                .having((e) => e.alan, 'alan', 'komutId'),
          ),
          reason: id,
        );
      }
    });

    test('tenantBeyani/actorKullaniciId/cihazId uuid olmali', () {
      expect(
        () => ZarfDogrulayici.dogrula(_zarf(tenantBeyani: 't1')),
        throwsA(
          isA<ZarfDogrulamaHatasi>().having(
            (e) => e.alan,
            'alan',
            'tenantBeyani',
          ),
        ),
      );
      expect(
        () => ZarfDogrulayici.dogrula(_zarf(cihazId: 'c1')),
        throwsA(
          isA<ZarfDogrulamaHatasi>().having((e) => e.alan, 'alan', 'cihazId'),
        ),
      );
    });

    test('oncekiKomutId uuidv7 biciminde olmali', () {
      expect(
        () => ZarfDogrulayici.dogrula(
          _zarf(oncekiKomutId: '00000000-0000-4000-8000-000000000002'),
        ),
        throwsA(
          isA<ZarfDogrulamaHatasi>().having(
            (e) => e.alan,
            'alan',
            'oncekiKomutId',
          ),
        ),
      );
      // uuidv7 gecer.
      expect(
        () => ZarfDogrulayici.dogrula(
          _zarf(oncekiKomutId: '00000000-0000-7000-8000-000000000002'),
        ),
        returnsNormally,
      );
    });

    test('oncekiKomutId kendine baglanamaz', () {
      expect(
        () => ZarfDogrulayici.dogrula(_zarf(oncekiKomutId: _komutId)),
        throwsA(
          isA<ZarfDogrulamaHatasi>().having(
            (e) => e.alan,
            'alan',
            'oncekiKomutId',
          ),
        ),
      );
    });

    test('bilinmeyen revizyon ZARF_REVIZYON', () {
      expect(
        () => ZarfDogrulayici.dogrula(_zarf(zarfRevizyonu: 99)),
        throwsA(
          isA<ZarfDogrulamaHatasi>()
              .having((e) => e.kod, 'kod', 'ZARF_REVIZYON')
              .having((e) => e.alan, 'alan', 'zarfRevizyonu'),
        ),
      );
    });

    test('bos idempotencyKey ve sifir sira reddedilir', () {
      expect(
        () => ZarfDogrulayici.dogrula(_zarf(idempotencyKey: '')),
        throwsA(
          isA<ZarfDogrulamaHatasi>().having(
            (e) => e.alan,
            'alan',
            'idempotencyKey',
          ),
        ),
      );
      expect(
        () => ZarfDogrulayici.dogrula(_zarf(cihazSirasi: BigInt.zero)),
        throwsA(
          isA<ZarfDogrulamaHatasi>().having(
            (e) => e.alan,
            'alan',
            'cihazSirasi',
          ),
        ),
      );
    });

    test('payloadJson gecerli JSON nesnesi olmali', () {
      for (final p in ['{bozuk', '[1,2]', '"metin"']) {
        expect(
          () => ZarfDogrulayici.dogrula(_zarf(payloadJson: p)),
          throwsA(
            isA<ZarfDogrulamaHatasi>().having(
              (e) => e.alan,
              'alan',
              'payloadJson',
            ),
          ),
          reason: p,
        );
      }
    });

    test('yeni zarf Pending disi durumla dogrulanamaz', () {
      expect(
        () => ZarfDogrulayici.dogrula(_zarf(durum: ZarfDurumu.gonderiliyor)),
        throwsA(
          isA<ZarfDogrulamaHatasi>().having((e) => e.alan, 'alan', 'durum'),
        ),
      );
    });
  });

  group('uretim', () {
    test('uret uuidv7 komutId uretir ve dogrulanmis zarf dondurur', () {
      final zarf = ZarfDogrulayici.uret(
        idempotencyKey: 'idem-x',
        tenantBeyani: _tenant,
        actorKullaniciId: _kullanici,
        cihazId: _cihaz,
        cihazSirasi: BigInt.one,
        komutTipi: 'teslim-et',
        payloadJson: '{}',
      );
      expect(zarf.durum, ZarfDurumu.pending);
      expect(zarf.komutId.length, 36);
      expect(() => ZarfDogrulayici.dogrula(zarf), returnsNormally);
      // Ard arda uretimler farkli kimlik verir.
      expect(
        zarf.komutId,
        isNot(
          ZarfDogrulayici.uret(
            idempotencyKey: 'idem-y',
            tenantBeyani: _tenant,
            actorKullaniciId: _kullanici,
            cihazId: _cihaz,
            cihazSirasi: BigInt.one,
            komutTipi: 'teslim-et',
            payloadJson: '{}',
          ).komutId,
        ),
      );
    });

    test('uret kapali tipte hata firlatir — zarf olusmaz', () {
      expect(
        () => ZarfDogrulayici.uret(
          idempotencyKey: 'i',
          tenantBeyani: _tenant,
          actorKullaniciId: _kullanici,
          cihazId: _cihaz,
          cihazSirasi: BigInt.one,
          komutTipi: 'ters-satis',
          payloadJson: '{}',
        ),
        throwsA(
          isA<ZarfDogrulamaHatasi>().having(
            (e) => e.kod,
            'kod',
            'KOMUT_TIPI_BILINMIYOR',
          ),
        ),
      );
    });
  });
}
