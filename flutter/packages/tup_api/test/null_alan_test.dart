import 'package:test/test.dart';
import 'package:tup_api/tup_api.dart';

void main() {
  const sifir = {'tutar': '0.00', 'paraBirimi': 'TRY'};

  test(
    'projection uretmemis tenant dashboard finansinda sonIsGunu null okunur',
    () {
      final finans = YoneticiDashboardFinans.fromJson({
        'sonIsGunu': null,
        'nakitGiris': sifir,
        'nakitCikis': sifir,
        'kartToplam': sifir,
        'bankaToplam': sifir,
        'kasaGunSatirSayisi': 0,
        'cariNetBakiye': sifir,
        'cariMusteriSayisi': 0,
        'uretilmeZamani': '2026-12-24T09:00:00Z',
        'kaynakVersiyon': null,
      });

      expect(finans.sonIsGunu, isNull);
      expect(finans.kaynakVersiyon, isNull);
      expect(finans.kasaGunSatirSayisi, 0);
    },
  );

  test('limitsiz ve pesin kredi sarti yaniti null alanlarla okunur', () {
    final sart = KrediSarti.fromJson({
      'musteriId': '11111111-1111-1111-1111-111111111111',
      'krediLimiti': null,
      'vadeGunu': null,
    });

    expect(sart.krediLimiti, isNull);
    expect(sart.vadeGunu, isNull);
  });

  test('kredi sarti istegi null alanlari govdeden dusurmeden gonderir', () {
    final istek = KrediSartiIstegi.fromJson({
      'krediLimiti': null,
      'vadeGunu': null,
    });

    expect(istek.toJson(), {'krediLimiti': null, 'vadeGunu': null});
  });

  test('dolu kredi sarti istegi degerlerini korur', () {
    final istek = KrediSartiIstegi.fromJson({
      'krediLimiti': {'tutar': '1500.00', 'paraBirimi': 'TRY'},
      'vadeGunu': 30,
    });

    expect(istek.krediLimiti?.tutar, '1500.00');
    expect(istek.toJson(), {
      'krediLimiti': {'tutar': '1500.00', 'paraBirimi': 'TRY'},
      'vadeGunu': 30,
    });
  });
}
