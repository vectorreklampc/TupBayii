import 'outbox_deposu.dart';
import 'outbox_zarf.dart';
import 'sync_gonderici.dart';
import 'zarf_durumu.dart';

/// Sync calisma sonucu — kapali kume.
enum SyncDurumu {
  /// Kuyruk bosaldi; bekleyen/gecici is kalmadi.
  tamamlandi,

  /// Bir kisim zarf sonuclandi ama gecici hata, backoff veya deneme
  /// siniri yuzunden is kaldi — basarisiz sync basarili gosterilemez.
  kismi,

  /// Baglanti yok; hicbir gonderim denenmedi.
  cevrimdisi,

  /// Ayni koordinatorde bir calisma zaten suruyor — ikinci cagri
  /// cift gonderim riski dogurmasin diye denemeden doner.
  zatenCalisiyor,
}

/// `senkronize` cagrisinin saydam raporu — rozet verisi ve sonuc kaniti.
/// Basarisizliklar sayisal alanlarla aciktir; `durum` bunlara gore hesaplanir.
class SyncRapor {
  const SyncRapor({
    required this.durum,
    this.kabulEdildi = 0,
    this.reddedildi = 0,
    this.conflicted = 0,
    this.geciciHata = 0,
    this.denemeSiniri = 0,
    this.lisansBeklet = 0,
    this.backoffBekliyor = 0,
    this.bagimliBekliyor = 0,
    this.staleSifirlandi = 0,
    this.kayipSiralar = const [],
  });

  final SyncDurumu durum;
  final int kabulEdildi;
  final int reddedildi;
  final int conflicted;
  final int geciciHata;

  /// `maksDeneme`'yi asan — bu calismada gonderim denenmeyen zarf.
  final int denemeSiniri;

  /// §4 gecici lisans beklemesine alinan zarf (LIC_SUSPENDED/LIC_YOK).
  final int lisansBeklet;

  /// Backoff penceresi dolmadigi icin atlanmis zarf.
  final int backoffBekliyor;

  /// `oncekiKomutId` zincirindeki oncul henuz `KabulEdildi` degil —
  /// bagimli komut oncul basarili olmadan gonderilmez.
  final int bagimliBekliyor;

  /// Kapanis kalintisi `Gonderiliyor` -> `Pending` sifirlanan zarf.
  final int staleSifirlandi;

  /// §5 kalici sira bosluklari: server `eksikSiralar` bildirdi, yerel
  /// karsiligi terminal/discard edilmis veya hic yok — komut kaybi
  /// sessiz kalmaz, `KAYIP_KOMUT` uyarisi bu listeyle yuzeye tasinir.
  final List<BigInt> kayipSiralar;
}

/// Offline outbox'un dis dunyayla tek temas noktasi (sozlesme §2, §5;
/// ADR-008). Kuyrugu `cihazSirasi` sirasiyla calistirir; sonuclari
/// `OutboxDeposu` state machine'i uzerinden yazar. Basarisiz gonderim
/// basarili gosterilemez — rapor kalan isi acikca sayar.
class SyncKoordinator {
  SyncKoordinator({
    required OutboxDeposu depo,
    required SyncGonderici gonderici,
    required BaglantiKontrolu baglanti,
    BackoffPolitikasi? backoff,
    DateTime Function()? simdi,
    this.maksDeneme = 5,
    this.staleEsik = const Duration(seconds: 30),
  }) : _depo = depo,
       _gonderici = gonderici,
       _baglanti = baglanti,
       _backoff = backoff ?? const UstelBackoff(),
       _simdi = simdi ?? DateTime.now;

  final OutboxDeposu _depo;
  final SyncGonderici _gonderici;
  final BaglantiKontrolu _baglanti;
  final BackoffPolitikasi _backoff;
  final DateTime Function() _simdi;

  /// Bir zarf icin deneme siniri (bounded retry — ADR-008).
  final int maksDeneme;

  /// `Gonderiliyor` kalintisinin stale sayilma esigi.
  /// `SyncGonderici` tarafindaki istek timeout'undan buyuk secilmelidir;
  /// aksi halde esigi asan ucan istek ikinci bir gonderim dogurabilir.
  final Duration staleEsik;

  var _calisiyor = false;

  /// Kuyrugu bir tur calistirir. Cevrimdisi ise hicbir zarf denenmez
  /// ve `SyncDurumu.cevrimdisi` doner. Ayni koordinator uzerinde bir
  /// calisma surerken ikinci cagri `SyncDurumu.zatenCalisiyor` doner —
  /// cift gonderim veya stale-reset yarisi uretmez.
  Future<SyncRapor> senkronize({
    required String tenantId,
    required String cihazId,
  }) async {
    if (_calisiyor) {
      return const SyncRapor(durum: SyncDurumu.zatenCalisiyor);
    }
    _calisiyor = true;
    try {
      return await _senkronizeIci(tenantId: tenantId, cihazId: cihazId);
    } finally {
      _calisiyor = false;
    }
  }

  Future<SyncRapor> _senkronizeIci({
    required String tenantId,
    required String cihazId,
  }) async {
    if (!await _baglanti.cevrimiciMi()) {
      return const SyncRapor(durum: SyncDurumu.cevrimdisi);
    }
    final stale = await _depo.staleGonderimleriSifirla(
      tenantId: tenantId,
      cihazId: cihazId,
      esik: staleEsik,
    );

    var rapor = SyncRapor(durum: SyncDurumu.tamamlandi, staleSifirlandi: stale);
    for (final zarf in await _depo.gonderimKuyrugu(
      tenantId: tenantId,
      cihazId: cihazId,
    )) {
      if (zarf.denemeSayisi >= maksDeneme) {
        rapor = _ar(rapor, denemeSiniri: 1);
        continue;
      }
      final onceki = zarf.oncekiKomutId;
      if (onceki != null) {
        final oncul = await _cozulmusOncul(onceki);
        if (oncul == null || oncul.durum != ZarfDurumu.kabulEdildi) {
          rapor = _ar(rapor, bagimliBekliyor: 1);
          continue;
        }
      }
      if (!_denemeVaktiGeldi(zarf)) {
        rapor = _ar(rapor, backoffBekliyor: 1);
        continue;
      }
      rapor = await _tekZarf(zarf, rapor);
    }

    final isKaldi =
        rapor.geciciHata +
            rapor.denemeSiniri +
            rapor.backoffBekliyor +
            rapor.bagimliBekliyor +
            rapor.lisansBeklet >
        0;
    return SyncRapor(
      durum: isKaldi ? SyncDurumu.kismi : SyncDurumu.tamamlandi,
      kabulEdildi: rapor.kabulEdildi,
      reddedildi: rapor.reddedildi,
      conflicted: rapor.conflicted,
      geciciHata: rapor.geciciHata,
      denemeSiniri: rapor.denemeSiniri,
      lisansBeklet: rapor.lisansBeklet,
      backoffBekliyor: rapor.backoffBekliyor,
      bagimliBekliyor: rapor.bagimliBekliyor,
      staleSifirlandi: rapor.staleSifirlandi,
      kayipSiralar: rapor.kayipSiralar,
    );
  }

  /// §4 oncul cozumu + §6 retry zinciri: baglanilan zarf terminaldeyse
  /// `tekrarDenenenKomutId` baglari uzerinden en yeni yerine-gecen
  /// zarfa iner (onculun retry'i yeni komutId tasir — bagimli retry'in
  /// kilidi ancak bu cozumle acilir). Zincir monoton ilerler; dongu
  /// imkansiz ama ziyaret setiyle garanti edilir.
  Future<OutboxZarf?> _cozulmusOncul(String komutId) async {
    final goruldu = <String>{};
    var id = komutId;
    while (goruldu.add(id)) {
      final zarf = await _depo.zarfBul(id);
      if (zarf == null) return null;
      final terminal =
          zarf.durum == ZarfDurumu.rejected ||
          zarf.durum == ZarfDurumu.conflicted;
      if (!terminal) return zarf;
      final yerine = await _depo.tekrarBul(id);
      if (yerine == null) return zarf;
      id = yerine.komutId;
    }
    return null;
  }

  /// §5 bosluk-recovery karari: server'in bildirdigi her eksik sira
  /// icin yerel karsilik cozumlenir. Pending/Gonderiliyor zarf kuyruk
  /// sirasiyla yeniden gonderilir (yeniden-gonderim aksi yok — ayni
  /// veya sonraki turda akar); terminal, discard edilmis veya hic
  /// olmayan sira kalici bosluktur ve kayip listesine girer.
  Future<List<BigInt>> _eksikleriDegerlendir(
    OutboxZarf kaynak,
    List<BigInt> eksikSiralar,
  ) async {
    final kayip = <BigInt>[];
    for (final sira in eksikSiralar) {
      final zarf = await _depo.siraIleZarfBul(
        tenantId: kaynak.tenantBeyani,
        cihazId: kaynak.cihazId,
        cihazSirasi: sira,
      );
      final bekliyor =
          zarf != null &&
          zarf.discardZamani == null &&
          (zarf.durum == ZarfDurumu.pending ||
              zarf.durum == ZarfDurumu.gonderiliyor);
      if (!bekliyor) kayip.add(sira);
    }
    return kayip;
  }

  bool _denemeVaktiGeldi(OutboxZarf zarf) {
    final son = zarf.sonDenemeZamani;
    if (son == null || zarf.denemeSayisi == 0) return true;
    return !_simdi().isBefore(son.add(_backoff.bekleme(zarf.denemeSayisi)));
  }

  Future<SyncRapor> _tekZarf(OutboxZarf zarf, SyncRapor rapor) async {
    await _depo.gonderiliyorIsaretle(zarf.komutId);
    SyncSonuc sonuc;
    try {
      sonuc = await _gonderici.gonder(zarf);
    } catch (_) {
      sonuc = const SyncGeciciHata();
    }
    switch (sonuc) {
      case SyncKabul(:final eksikSiralar):
        await _depo.kabulEdildiIsaretle(zarf.komutId);
        final kayip = await _eksikleriDegerlendir(zarf, eksikSiralar);
        return _ar(rapor, kabulEdildi: 1, kayipSiralar: kayip);
      case SyncRet(:final kod, :final mesaj):
        await _depo.reddet(zarf.komutId, kod: kod, mesaj: mesaj);
        return _ar(rapor, reddedildi: 1);
      case SyncConflict(:final kod, :final mesaj):
        await _depo.conflictIsaretle(zarf.komutId, kod: kod, mesaj: mesaj);
        return _ar(rapor, conflicted: 1);
      case SyncGeciciHata():
        await _depo.denemeBasarisiz(zarf.komutId);
        return _ar(rapor, geciciHata: 1);
      case SyncLisansBeklet():
        // §4: lisans askisinda zarf kuyrukta kalir — terminal degil,
        // deneme butcesi harcanmaz; Aktif'e donunce normal akis surer.
        await _depo.lisansBeklet(zarf.komutId);
        return _ar(rapor, lisansBeklet: 1);
    }
  }

  SyncRapor _ar(
    SyncRapor r, {
    int kabulEdildi = 0,
    int reddedildi = 0,
    int conflicted = 0,
    int geciciHata = 0,
    int denemeSiniri = 0,
    int lisansBeklet = 0,
    int backoffBekliyor = 0,
    int bagimliBekliyor = 0,
    List<BigInt> kayipSiralar = const [],
  }) => SyncRapor(
    durum: r.durum,
    kabulEdildi: r.kabulEdildi + kabulEdildi,
    reddedildi: r.reddedildi + reddedildi,
    conflicted: r.conflicted + conflicted,
    geciciHata: r.geciciHata + geciciHata,
    denemeSiniri: r.denemeSiniri + denemeSiniri,
    lisansBeklet: r.lisansBeklet + lisansBeklet,
    backoffBekliyor: r.backoffBekliyor + backoffBekliyor,
    bagimliBekliyor: r.bagimliBekliyor + bagimliBekliyor,
    staleSifirlandi: r.staleSifirlandi,
    kayipSiralar: {...r.kayipSiralar, ...kayipSiralar}.toList()..sort(),
  );
}
