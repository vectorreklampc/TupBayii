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

  test('musterisiz taslak satis yaniti null alanlarla okunur', () {
    final satis = Satis.fromJson({
      'satisId': '11111111-1111-1111-1111-111111111111',
      'belgeNo': null,
      'durum': 'TASLAK',
      'musteriId': null,
      'genelToplam': sifir,
      'indirimTutari': sifir,
      'indirimGerekcesi': null,
      'fiyatOnayKullaniciId': null,
      'tersSatisId': null,
      'kalemler': [
        {
          'sira': 1,
          'tupTuruId': '22222222-2222-2222-2222-222222222222',
          'miktar': 1,
          'bosIadeMiktari': 0,
          'iadeTupTuruId': null,
          'birimFiyat': sifir,
          'listeBirimFiyati': null,
          'tutar': sifir,
          'depozitoBirimTutari': sifir,
          'depozitoTutari': sifir,
          'iadeMarka': null,
          'iadeKapasiteKg': null,
          'degisimSonucu': null,
        },
      ],
      'odemeler': <Object>[],
      'olusturmaZamaniUtc': '2026-12-24T09:00:00Z',
      'tamamlanmaZamaniUtc': null,
      'iptalZamaniUtc': null,
      'tersZamaniUtc': null,
    });

    expect([
      satis.belgeNo,
      satis.musteriId,
      satis.indirimGerekcesi,
      satis.fiyatOnayKullaniciId,
      satis.tersSatisId,
      satis.tamamlanmaZamaniUtc,
      satis.iptalZamaniUtc,
      satis.tersZamaniUtc,
    ], everyElement(isNull));
    final kalem = satis.kalemler.single;
    expect([
      kalem.iadeTupTuruId,
      kalem.listeBirimFiyati,
      kalem.iadeMarka,
      kalem.iadeKapasiteKg,
      kalem.degisimSonucu,
    ], everyElement(isNull));
  });
}
