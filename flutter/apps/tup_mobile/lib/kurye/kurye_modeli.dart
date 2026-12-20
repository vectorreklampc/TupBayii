import 'dart:async';
import 'dart:convert';

import 'package:flutter/foundation.dart';
import 'package:tup_sync/tup_sync.dart';

/// Kurye gorev/teslimat akisinin UI-side durum modeli (TBP-134).
///
/// Sözleşme §2.2-2.3 muhafaza eder: gorev `Atandi` iken teslimat
/// `Yuklendi -> Yolda -> TeslimEdildi|Basarisiz` akar; `BasarisizBildir`
/// yalnizca teslimat denemesini kapatir. Backend dispatch/teslimat HTTP
/// yuzeyi henuz acilmadigindan model sahte veri ile beslenir; servis
/// baglantisi endpoint karari ile eklenecek (docs/mimari/
/// Siparis-Teslimat-Filo-Sahiplik-ve-Durum-Sozlesmesi.md §5).
///
/// TBP-162: `senkron` verilirse her durum gecisi §3 `Acik` kumedeki
/// karsilik gelen komut tipinde outbox zarf uretir; uretilmeyen
/// (yerel-only) akista davranis oncekiyle aynidir.
enum GorevAkisDurumu { bekliyor, yolda, teslimEdildi, basarisiz }

/// Gorev kartindaki senkron rozeti durumu (INV-OFF-004).
enum SenkronRozetDurumu { yok, bekliyor, hata }

/// `teslimat_denemesi.basarisiz_neden` kapali kumesi (sözlesme §2.3).
enum BasarisizNedeni {
  musteriYok('Müşteri adreste yok'),
  adresHatali('Adres hatalı veya eksik'),
  odemeReddi('Ödeme reddedildi'),
  diger('Diğer');

  const BasarisizNedeni(this.etiket);
  final String etiket;

  /// Zarf payload'ina yazilan kararli kod.
  String get kod => switch (this) {
    BasarisizNedeni.musteriYok => 'musteri-yok',
    BasarisizNedeni.adresHatali => 'adres-hatali',
    BasarisizNedeni.odemeReddi => 'odeme-reddi',
    BasarisizNedeni.diger => 'diger',
  };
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

  /// Uretilen son zarfin komutId'si — §4 cascade icin sonraki zarf
  /// `oncekiKomutId`'ye bu degeri tasir.
  String? sonKomutId;

  /// `teslim-et` (§3 Pending etkili) zarfi bekliyor mu — kart rozeti.
  /// `KabulEdildi`'de temizlenir; terminal zarfta `senkronHatasi` olur.
  bool senkronBekliyor = false;
  bool senkronHatasi = false;

  int get beklenenBosToplam =>
      kalemler.fold(0, (toplam, k) => toplam + k.beklenenBos);

  int get teslimDoluToplam =>
      kalemler.fold(0, (toplam, k) => toplam + k.teslimDolu);

  SenkronRozetDurumu get senkronRozeti => senkronHatasi
      ? SenkronRozetDurumu.hata
      : senkronBekliyor
      ? SenkronRozetDurumu.bekliyor
      : SenkronRozetDurumu.yok;
}

/// Gorev listesi + teslimat denemesi gecislerinin tek sahibi.
/// Domain guard'lari yansitir: gecersiz gecis `StateError` uretir.
class KuryeAkisModeli extends ChangeNotifier {
  KuryeAkisModeli({
    this.kuryeAdi,
    List<KuryeGorev> gorevler = const [],
    this.senkron,
    this.actorKullaniciId,
  }) : gorevler = List.of(gorevler) {
    assert(
      senkron == null || actorKullaniciId != null,
      'senkron verilirse actorKullaniciId zorunlu',
    );
  }

  /// Oturumda kullanici adi tasiyan alan yok; bos birakilabilir.
  final String? kuryeAdi;
  final List<KuryeGorev> gorevler;

  /// Kontrollu offline baglami; null ise akis yalniz yerel durum uretir.
  final SenkronBaglami? senkron;

  /// Zarf `actorKullaniciId` alani (oturum sahibi).
  final String? actorKullaniciId;

  int get bekleyenSayisi =>
      gorevler.where((g) => g.durum == GorevAkisDurumu.bekliyor).length;
  int get yoldakiSayisi =>
      gorevler.where((g) => g.durum == GorevAkisDurumu.yolda).length;
  int get tamamlananSayisi =>
      gorevler.where((g) => g.durum == GorevAkisDurumu.teslimEdildi).length;

  /// Teslimat Yuklendi -> Yolda (DispatchServisi.GorevYolaCikAsync eslenigi).
  Future<void> yolaCik(KuryeGorev gorev) async {
    _beklenen(gorev, GorevAkisDurumu.bekliyor, 'YOLA_CIK');
    await _uret(
      komutTipi: 'gorev-yola-cik',
      gorev: gorev,
      idempotencyKey: 'gorev-yola-cik:${gorev.id}',
      payload: {'gorevId': gorev.id, 'denemeNo': gorev.denemeNo},
    );
    // Enqueue basarili olduktan sonra durum ilerler — basarisiz yazimda
    // gorev bekliyor'da kalir, aksiyon tamamlanmis gosterilmez.
    gorev.durum = GorevAkisDurumu.yolda;
    notifyListeners();
  }

  /// Deneme Yolda -> TeslimEdildi (TeslimEt orchestration'i TBP-135).
  /// `teslim-et` §3 Pending etkili: kabul gelene dek `senkronBekliyor`
  /// rozeti gorunur — bakiye/stok etkisi client'ta hesaplanmaz.
  Future<void> teslimEt(KuryeGorev gorev) async {
    _beklenen(gorev, GorevAkisDurumu.yolda, 'TESLIM_ET');
    final alindi = await _uret(
      komutTipi: 'teslim-et',
      gorev: gorev,
      idempotencyKey: 'teslim-et:${gorev.id}:${gorev.denemeNo}',
      payload: {
        'gorevId': gorev.id,
        'denemeNo': gorev.denemeNo,
        'alinanBos': gorev.alinanBos,
        'kalemler': [
          for (final k in gorev.kalemler)
            {
              'tupAdi': k.tupAdi,
              'teslimDolu': k.teslimDolu,
              'beklenenBos': k.beklenenBos,
            },
        ],
      },
    );
    gorev.durum = GorevAkisDurumu.teslimEdildi;
    if (alindi) gorev.senkronBekliyor = true;
    notifyListeners();
  }

  /// Deneme Yolda -> Basarisiz; yalniz denemeyi kapatir (§2.3).
  /// [kuyrugaAl] true ise gorev yeni deneme icin bekleyene doner.
  Future<void> basarisizBildir(
    KuryeGorev gorev, {
    required BasarisizNedeni neden,
    required bool kuyrugaAl,
  }) async {
    _beklenen(gorev, GorevAkisDurumu.yolda, 'BASARISIZ_BILDIR');
    await _uret(
      komutTipi: 'teslimat-basarisiz-bildir',
      gorev: gorev,
      idempotencyKey: 'teslimat-basarisiz-bildir:${gorev.id}:${gorev.denemeNo}',
      payload: {
        'gorevId': gorev.id,
        'denemeNo': gorev.denemeNo,
        'neden': neden.kod,
        'kuyrugaAl': kuyrugaAl,
      },
    );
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

  /// §5 kalici sira bosluklari — son sync raporunun `kayipSiralar`'i.
  /// Komut kaybi sessiz kalmaz: ekran `KAYIP_KOMUT` uyarisi basar.
  List<BigInt> kayipSiralar = const [];

  bool get kayipKomutVar => kayipSiralar.isNotEmpty;

  /// Uretilen zarflarin durumunu depodan tazeleyip rozetleri gunceller.
  /// `KabulEdildi` -> rozet kalkar; `Rejected`/`Conflicted` -> hata
  /// rozeti (kayit Conflict Review'da aksiyon bekler). Koordinator
  /// varsa once bir sync turu calistirir — rapor `kayipSiralar`'i
  /// besler (§5 bosluk-recovery).
  Future<void> senkronDurumunuYenile() async {
    final baglam = senkron;
    final depo = baglam?.depo;
    if (depo == null) return;
    final rapor = await baglam?.koordinator?.senkronize(
      tenantId: baglam.tenantId,
      cihazId: baglam.cihazId,
    );
    // zatenCalisiyor no-op rapor: gercek turun kayip bulgusunu ezmesin.
    if (rapor != null && rapor.durum != SyncDurumu.zatenCalisiyor) {
      _kayipGuncelle(rapor.kayipSiralar);
    }
    var degisti = false;
    for (final gorev in gorevler) {
      final komutId = gorev.sonKomutId;
      if (komutId == null || !gorev.senkronBekliyor) continue;
      final zarf = await depo.zarfBul(komutId);
      switch (zarf?.durum) {
        case ZarfDurumu.kabulEdildi:
          gorev.senkronBekliyor = false;
          degisti = true;
        case ZarfDurumu.rejected || ZarfDurumu.conflicted:
          gorev.senkronBekliyor = false;
          gorev.senkronHatasi = true;
          degisti = true;
        default:
          break;
      }
    }
    if (degisti) notifyListeners();
  }

  /// §3 `Acik` tipte zarf uretip `sonKomutId` zincirini kurar. Donen
  /// deger: zarf kuyruga alindi mi (`KomutKapali` icin false — bu
  /// akisin tipleri acik oldugundan pratikte hep true).
  Future<bool> _uret({
    required String komutTipi,
    required KuryeGorev gorev,
    required String idempotencyKey,
    required Map<String, Object?> payload,
  }) async {
    final baglam = senkron;
    if (baglam == null) return false;
    final sonuc = await baglam.uretici.urete(
      komutTipi: komutTipi,
      actorKullaniciId: actorKullaniciId!,
      idempotencyKey: idempotencyKey,
      payloadJson: jsonEncode(payload),
      oncekiKomutId: gorev.sonKomutId,
    );
    if (sonuc is KomutKuyrugaAlindi) {
      gorev.sonKomutId = sonuc.zarf.komutId;
      unawaited(
        baglam.koordinator
            ?.senkronize(tenantId: baglam.tenantId, cihazId: baglam.cihazId)
            .then(_kayipGuncelleRapor),
      );
      return true;
    }
    return false;
  }

  void _kayipGuncelleRapor(SyncRapor rapor) {
    if (rapor.durum == SyncDurumu.zatenCalisiyor) return;
    _kayipGuncelle(rapor.kayipSiralar);
  }

  void _kayipGuncelle(List<BigInt> siralar) {
    // §5 sessiz kalmaz: bildirim kullanici aksiyonuna kadar korunur.
    // Sonraki raporlar listeyi birlestirir; bos rapor (server'in eksik
    // listesini tekrar donmemesi) kaybi kullanicidan gizlemez.
    if (siralar.isEmpty) return;
    final birlesik = {...kayipSiralar, ...siralar}.toList()..sort();
    if (birlesik.length == kayipSiralar.length) return;
    kayipSiralar = List.unmodifiable(birlesik);
    notifyListeners();
  }

  /// KAYIP_KOMUT bildirimi Conflict Review'a tasinip goruldu — band
  /// kapanir; ileride olusan yeni kalici bosluklar bandi tekrar acar.
  void kayipBildirimiTuketildi() {
    if (kayipSiralar.isEmpty) return;
    kayipSiralar = const [];
    notifyListeners();
  }

  void _beklenen(KuryeGorev gorev, GorevAkisDurumu beklenen, String adim) {
    if (gorev.durum != beklenen) {
      throw StateError('GOREV_DURUM: $adim icin $beklenen gerekli');
    }
  }
}
