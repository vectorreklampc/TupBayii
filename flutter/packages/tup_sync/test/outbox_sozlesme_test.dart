import 'package:test/test.dart';
import 'package:tup_sync/tup_sync.dart';

void main() {
  group('ZarfDurumu kapali kume', () {
    test('db degerleri sozlesme §2 kumesiyle birebir', () {
      expect(
        ZarfDurumu.values.map((d) => d.dbDegeri),
        unorderedEquals(<String>[
          'Pending',
          'Gonderiliyor',
          'KabulEdildi',
          'Rejected',
          'Conflicted',
        ]),
      );
    });

    test('bilinmeyen durum degeri sessizce kabul edilmez', () {
      expect(() => ZarfDurumu.dbDegerinden('Bilinmiyor'), throwsArgumentError);
    });

    test('terminal durumlar: KabulEdildi, Rejected, Conflicted', () {
      expect(ZarfDurumu.pending.terminal, isFalse);
      expect(ZarfDurumu.gonderiliyor.terminal, isFalse);
      expect(ZarfDurumu.kabulEdildi.terminal, isTrue);
      expect(ZarfDurumu.rejected.terminal, isTrue);
      expect(ZarfDurumu.conflicted.terminal, isTrue);
    });
  });

  group('ZarfDurumGecisi', () {
    test('izinli gecisler', () {
      expect(
        ZarfDurumGecisi.gecerliMi(ZarfDurumu.pending, ZarfDurumu.gonderiliyor),
        isTrue,
      );
      for (final hedef in [
        ZarfDurumu.pending, // retry
        ZarfDurumu.kabulEdildi,
        ZarfDurumu.rejected,
        ZarfDurumu.conflicted,
      ]) {
        expect(
          ZarfDurumGecisi.gecerliMi(ZarfDurumu.gonderiliyor, hedef),
          isTrue,
          reason: 'gonderiliyor -> ${hedef.dbDegeri}',
        );
      }
      // §4 BAGIMLI_REDDEDILDI cascade
      expect(
        ZarfDurumGecisi.gecerliMi(ZarfDurumu.pending, ZarfDurumu.rejected),
        isTrue,
      );
    });

    test('terminal zarf immutable — terminalden gecis yok', () {
      for (final terminal in [
        ZarfDurumu.kabulEdildi,
        ZarfDurumu.rejected,
        ZarfDurumu.conflicted,
      ]) {
        for (final hedef in ZarfDurumu.values) {
          expect(
            ZarfDurumGecisi.gecerliMi(terminal, hedef),
            isFalse,
            reason: '${terminal.dbDegeri} -> ${hedef.dbDegeri}',
          );
        }
      }
    });

    test('pending -> kabulEdildi/conflicted dogrudan gecis yok', () {
      for (final hedef in [ZarfDurumu.kabulEdildi, ZarfDurumu.conflicted]) {
        expect(ZarfDurumGecisi.gecerliMi(ZarfDurumu.pending, hedef), isFalse);
      }
    });

    test('dogrula gecersiz gecis icin kararli hata uretir', () {
      expect(
        () =>
            ZarfDurumGecisi.dogrula(ZarfDurumu.kabulEdildi, ZarfDurumu.pending),
        throwsA(
          isA<GecersizZarfGecisiHatasi>().having(
            (e) => e.kod,
            'kod',
            'ZARF_GECIS',
          ),
        ),
      );
    });
  });
}
