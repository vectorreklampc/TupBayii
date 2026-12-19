import 'package:flutter/foundation.dart';

/// Kurye gorev/teslimat akisinin UI-side durum modeli (TBP-134).
///
/// Sözleşme §2.2-2.3 muhafaza eder: gorev `Atandi` iken teslimat
/// `Yuklendi -> Yolda -> TeslimEdildi|Basarisiz` akar; `BasarisizBildir`
/// yalnizca teslimat denemesini kapatir. Backend dispatch/teslimat HTTP
/// yuzeyi henuz acilmadigindan model sahte veri ile beslenir; servis
/// baglantisi endpoint karari ile eklenecek (docs/mimari/
/// Siparis-Teslimat-Filo-Sahiplik-ve-Durum-Sozlesmesi.md §5).
enum GorevAkisDurumu { bekliyor, yolda, teslimEdildi, basarisiz }

/// `teslimat_denemesi.basarisiz_neden` kapali kumesi (sözlesme §2.3).
enum BasarisizNedeni {
  musteriYok('Müşteri adreste yok'),
  adresHatali('Adres hatalı veya eksik'),
  odemeReddi('Ödeme reddedildi'),
  diger('Diğer');

  const BasarisizNedeni(this.etiket);
  final String etiket;
}

/// Teslimat kalemi: FULL teslim + beklenen EMPTY iadesi.
class GorevKalemi {
  const GorevKalemi({
    required this.tupAdi,
    required this.teslimDolu,
    required this.beklenenBos,
  });

  final String tupAdi;
  final int teslimDolu;
  final int beklenenBos;
}

/// Kurye görev kartının gorunum modeli.
class KuryeGorev {
  KuryeGorev({
    required this.id,
    required this.musteriAdi,
    required this.telefon,
    required this.adres,
    required this.belgeNo,
    required this.kalemler,
    this.aracDolu = 0,
    this.aracBos = 0,
    this.gecikti = false,
    this.durum = GorevAkisDurumu.bekliyor,
  });

  final String id;
  final String musteriAdi;
  final String telefon;
  final String adres;
  final String belgeNo;
  final List<GorevKalemi> kalemler;
  final int aracDolu;
  final int aracBos;
  final bool gecikti;

  GorevAkisDurumu durum;

  /// Aktif teslimat denemesinin sirasi (1'den baslar). `basarisizBildir`
  /// + kuyrugaAl ile yeni deneme acilir; kapali deneme yeniden acilmaz
  /// (sözlesme §2.3 — DenemeTekrarla yeni teslimat_denemesi satiridir).
  int denemeNo = 1;
  int alinanBos = 0;

  int get beklenenBosToplam =>
      kalemler.fold(0, (toplam, k) => toplam + k.beklenenBos);

  int get teslimDoluToplam =>
      kalemler.fold(0, (toplam, k) => toplam + k.teslimDolu);
}

/// Gorev listesi + teslimat denemesi gecislerinin tek sahibi.
/// Domain guard'lari yansitir: gecersiz gecis `StateError` uretir.
class KuryeAkisModeli extends ChangeNotifier {
  KuryeAkisModeli({this.kuryeAdi, List<KuryeGorev> gorevler = const []})
    : gorevler = List.of(gorevler);

  /// Oturumda kullanici adi tasiyan alan yok; bos birakilabilir.
  final String? kuryeAdi;
  final List<KuryeGorev> gorevler;

  int get bekleyenSayisi =>
      gorevler.where((g) => g.durum == GorevAkisDurumu.bekliyor).length;
  int get yoldakiSayisi =>
      gorevler.where((g) => g.durum == GorevAkisDurumu.yolda).length;
  int get tamamlananSayisi =>
      gorevler.where((g) => g.durum == GorevAkisDurumu.teslimEdildi).length;

  /// Teslimat Yuklendi -> Yolda (DispatchServisi.GorevYolaCikAsync eslenigi).
  void yolaCik(KuryeGorev gorev) {
    _beklenen(gorev, GorevAkisDurumu.bekliyor, 'YOLA_CIK');
    gorev.durum = GorevAkisDurumu.yolda;
    notifyListeners();
  }

  /// Deneme Yolda -> TeslimEdildi (TeslimEt orchestration'i TBP-135).
  void teslimEt(KuryeGorev gorev) {
    _beklenen(gorev, GorevAkisDurumu.yolda, 'TESLIM_ET');
    gorev.durum = GorevAkisDurumu.teslimEdildi;
    notifyListeners();
  }

  /// Deneme Yolda -> Basarisiz; yalniz denemeyi kapatir (§2.3).
  /// [kuyrugaAl] true ise gorev yeni deneme icin bekleyene doner.
  void basarisizBildir(
    KuryeGorev gorev, {
    required BasarisizNedeni neden,
    required bool kuyrugaAl,
  }) {
    _beklenen(gorev, GorevAkisDurumu.yolda, 'BASARISIZ_BILDIR');
    if (kuyrugaAl) {
      gorev.denemeNo++;
      gorev.durum = GorevAkisDurumu.bekliyor;
    } else {
      gorev.durum = GorevAkisDurumu.basarisiz;
    }
    notifyListeners();
  }

  /// Alinan EMPTY stepper sinirlari: 0..beklenen EMPTY toplami.
  void alinanBosAyarla(KuryeGorev gorev, int deger) {
    final sinirli = deger.clamp(0, gorev.beklenenBosToplam);
    if (sinirli == gorev.alinanBos) return;
    gorev.alinanBos = sinirli;
    notifyListeners();
  }

  void _beklenen(KuryeGorev gorev, GorevAkisDurumu beklenen, String adim) {
    if (gorev.durum != beklenen) {
      throw StateError('GOREV_DURUM: $adim icin $beklenen gerekli');
    }
  }
}
