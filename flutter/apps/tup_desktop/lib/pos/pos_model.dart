import 'dart:math';

// TBP-126 POS ekraninin saf (widget bagimsiz) hesap tarafi: tutar
// ozeti, para gosterimi ve idempotency anahtari uretimi. Sunucu kurallari
// (odeme toplami, depozito formul) burada yalniz gosterim icin tekrarlanir;
// otorite backend'dir.

final class PosKalem {
  PosKalem({
    required this.tupTuruId,
    required this.ad,
    required this.birimFiyat,
    this.miktar = 1,
    this.bosIade = 0,
    this.depozitoBirim = 0,
  });

  final String tupTuruId;
  final String ad;
  double birimFiyat;
  int miktar;
  int bosIade;
  double depozitoBirim;

  double get tutar => miktar * birimFiyat;

  /// Depozito = (miktar − bos_iade) × birim; iade edilen bos zaten
  /// depozito tasir (satis sozlesmesi 2.1).
  double get depozitoTutari => (miktar - bosIade) * depozitoBirim;

  int get yeniGovde => miktar - bosIade;
}

final class PosOzet {
  const PosOzet({
    required this.araToplam,
    required this.depozito,
    required this.indirim,
    required this.genelToplam,
    required this.odenen,
    required this.dolu,
    required this.bos,
  });

  final double araToplam;
  final double depozito;
  final double indirim;
  final double genelToplam;
  final double odenen;
  final int dolu;
  final int bos;

  double get kalan => genelToplam - odenen;
}

PosOzet posOzetHesapla(
  List<PosKalem> kalemler,
  double indirim,
  List<double> odemeler,
) {
  var araToplam = 0.0;
  var depozito = 0.0;
  var dolu = 0;
  var bos = 0;
  for (final kalem in kalemler) {
    araToplam += kalem.tutar;
    depozito += kalem.depozitoTutari;
    dolu += kalem.miktar;
    bos += kalem.bosIade;
  }
  final odenen = odemeler.fold(0.0, (toplam, t) => toplam + t);
  return PosOzet(
    araToplam: araToplam,
    depozito: depozito,
    indirim: indirim,
    genelToplam: araToplam - indirim + depozito,
    odenen: odenen,
    dolu: dolu,
    bos: bos,
  );
}

/// `ParaTutari.tutar` icin "123.45" metni (sabit kuruşsuz parse edilemez;
/// sunucu `0.00` formatinda doner, istemci ayni bicimde gonderir).
String paraMetni(double deger) => deger.toStringAsFixed(2);

/// Figma gosterimi: binlik ayrac nokta, kuruşsuzsa tam sayi ("₺1.000",
/// "₺680"); kuruşlu ise virgul ("₺680,50").
String paraGoster(double deger) {
  final toplamKurus = (deger * 100).round();
  final kurus = toplamKurus.abs() % 100;
  final tam = toplamKurus.abs() ~/ 100;
  final basamak = tam.toString().split('').reversed.toList();
  final tamMetin = StringBuffer();
  for (var i = 0; i < basamak.length; i++) {
    if (i > 0 && i % 3 == 0) tamMetin.write('.');
    tamMetin.write(basamak[i]);
  }
  final tamKisim = tamMetin.toString().split('').reversed.join();
  final isaret = toplamKurus < 0 ? '-' : '';
  return kurus == 0
      ? '₺$isaret$tamKisim'
      : '₺$isaret$tamKisim,${kurus.toString().padLeft(2, '0')}';
}

final _binlikliGiris = RegExp(r'^0*[1-9]\d{0,2}(\.\d{3})+(,\d{0,2})?$');
final _duzGiris = RegExp(r'^(\d+([.,]\d{0,2})?|[.,]\d{1,2})$');

/// Kullanicinin yazdigi tutar; sunucu metni icin [sunucuTutariCoz]. Virgul
/// ondaliktir. Nokta, uc haneli gruplar ayiriyorsa [paraGoster] ile ayni
/// anlamda binliktir ("1.000" bin lira); bir-iki hane ayiriyorsa ondaliktir
/// ("300.50"). Baska her bicim, belirsiz "0.500" ve "1,000" dahil, null.
double? paraCoz(String metin) {
  final giris = metin.trim();
  if (_binlikliGiris.hasMatch(giris)) {
    return _sonluSayi(giris.replaceAll('.', '').replaceAll(',', '.'));
  }
  if (_duzGiris.hasMatch(giris)) {
    return _sonluSayi(giris.replaceAll(',', '.'));
  }
  return null;
}

/// `ParaTutari.tutar` metni: nokta her zaman ondalik, binlik ayrac yok,
/// negatif olabilir (musteri alacakliysa acik bakiye eksidir).
double? sunucuTutariCoz(String tutar) => _sonluSayi(tutar);

double? _sonluSayi(String metin) {
  final deger = double.tryParse(metin);
  return deger == null || !deger.isFinite ? null : deger;
}

final _rastgele = Random.secure();

/// Idempotency-Key: satis intent'i basina bir kez uretilir; yeniden
/// denemeler ayni anahtari kullanir (satis sozlesmesi: anahtar
/// intent'ten gelir, retry katmani yeni uretmez).
String idempotencyAnahtariUret() {
  final bayt = List<int>.generate(16, (_) => _rastgele.nextInt(256));
  bayt[6] = (bayt[6] & 0x0f) | 0x40;
  bayt[8] = (bayt[8] & 0x3f) | 0x80;
  String h(int b) => b.toRadixString(16).padLeft(2, '0');
  return '${h(bayt[0])}${h(bayt[1])}${h(bayt[2])}${h(bayt[3])}-'
      '${h(bayt[4])}${h(bayt[5])}-'
      '${h(bayt[6])}${h(bayt[7])}-'
      '${h(bayt[8])}${h(bayt[9])}-'
      '${bayt.sublist(10).map(h).join()}';
}
