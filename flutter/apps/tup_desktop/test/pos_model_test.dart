import 'package:flutter_test/flutter_test.dart';
import 'package:tup_desktop/pos/pos_model.dart';

/// TBP-126 POS para girisi/gosterimi: kullanicinin yazdigi tutar, ekranda
/// gosterilen Turkce bicimle ayni anlama gelmelidir.
void main() {
  group('paraCoz kullanici girisini Turkce bicimle okur', () {
    const gecerli = {
      '1.000': 1000.0,
      '1.000,50': 1000.5,
      '12.345.678,90': 12345678.9,
      '300': 300.0,
      '300,50': 300.5,
      '300,5': 300.5,
      '300.50': 300.5,
      '1000.50': 1000.5,
      '1000,50': 1000.5,
      '0': 0.0,
      '0,50': 0.5,
      ' 300 ': 300.0,
      // Alan "0" ile acilir; imlec 0'in sonundayken yazilan tutar basinda
      // sifirla gelir.
      '0300': 300.0,
      '01.000': 1000.0,
      '01.000,50': 1000.5,
      // Yazim surerken olusan ara degerler hata sayilmaz.
      '300,': 300.0,
      '300.': 300.0,
      '1.000,': 1000.0,
      ',50': 0.5,
    };
    for (final MapEntry(key: giris, value: beklenen) in gecerli.entries) {
      test('"$giris" -> $beklenen', () => expect(paraCoz(giris), beklenen));
    }
  });

  group('paraCoz belirsiz veya gecersiz girisi reddeder', () {
    const gecersiz = [
      '',
      '   ',
      'abc',
      '-5',
      '-1.000',
      '-300,50',
      // Uc hane binlik grup gibi gorunur ama bas grup sifir olamaz.
      '0.500',
      '00.500',
      '01000.000',
      // Virgul ondalik ayractir; kurus en cok iki hanedir.
      '1,000',
      '300,505',
      '1,000.50',
      '1.000.50',
      '12.34,50',
      '1.00.0',
      '1000.000',
      '1.0000',
      '300,50,1',
      ',',
      '.',
      '1e5',
      '+5',
      '1 000',
      '₺300',
      'NaN',
      'Infinity',
    ];
    for (final giris in gecersiz) {
      test('"$giris" -> null', () => expect(paraCoz(giris), isNull));
    }
  });

  group('sunucuTutariCoz API metnini okur', () {
    const gecerli = {
      '1000.00': 1000.0,
      '680.50': 680.5,
      '0.00': 0.0,
      '-250.50': -250.5,
      // Nokta burada her zaman ondaliktir; binlik ayrac kurali uygulanmaz.
      '1.000': 1.0,
    };
    for (final MapEntry(key: metin, value: beklenen) in gecerli.entries) {
      test('"$metin" -> $beklenen', () {
        expect(sunucuTutariCoz(metin), beklenen);
      });
    }
    for (final metin in ['', 'abc', '1.000,50', 'NaN', 'Infinity']) {
      test('"$metin" -> null', () => expect(sunucuTutariCoz(metin), isNull));
    }
  });

  group('paraGoster', () {
    const beklenenler = {
      '₺0': 0.0,
      '₺680': 680.0,
      '₺680,50': 680.5,
      '₺1.000': 1000.0,
      '₺1.000,50': 1000.5,
      '₺-1.000': -1000.0,
      '₺-250,50': -250.5,
      '₺-0,25': -0.25,
    };
    for (final MapEntry(key: metin, value: deger) in beklenenler.entries) {
      test('$deger -> $metin', () => expect(paraGoster(deger), metin));
    }

    test('gosterilen tutar geri yazildiginda ayni degeri verir', () {
      for (final deger in [0.5, 300.0, 999.99, 1000.0, 1000.5, 1234567.89]) {
        final gosterilen = paraGoster(deger).replaceFirst('₺', '');
        expect(paraCoz(gosterilen), deger, reason: gosterilen);
      }
    });
  });
}
