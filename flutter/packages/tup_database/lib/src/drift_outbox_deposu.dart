import 'package:drift/drift.dart';
import 'package:sqlite3/sqlite3.dart' show SqliteException;
import 'package:tup_sync/tup_sync.dart';

import 'tup_yerel_veritabani.dart';

/// `OutboxDeposu`'nun Drift/SQLite implementasyonu — kalicilik
/// implementasyonu `tup_database` sahiplenir (`tup_sync` saf Dart kalir).
/// Terminal + cascade yazimlari tek transaction'da yapilir.
class DriftOutboxDeposu implements OutboxDeposu {
  DriftOutboxDeposu(this._db);

  final TupYerelVeritabani _db;

  $OutboxZarflariTable get _tablo => _db.outboxZarflari;

  @override
  Future<void> ekle(OutboxZarf zarf) async {
    // Sozlesme §2: kapali alan/revizyon/komut-tipi kumesi kalici sinirda
    // da garanti edilir (TBP-156).
    ZarfDogrulayici.dogrula(zarf);
    try {
      await _db
          .into(_tablo)
          .insert(
            OutboxZarflariCompanion(
              komutId: Value(zarf.komutId),
              idempotencyKey: Value(zarf.idempotencyKey),
              tenantBeyani: Value(zarf.tenantBeyani),
              actorKullaniciId: Value(zarf.actorKullaniciId),
              cihazId: Value(zarf.cihazId),
              cihazSirasi: Value(zarf.cihazSirasi),
              komutTipi: Value(zarf.komutTipi),
              payloadJson: Value(zarf.payloadJson),
              olusturmaZamaniClient: Value(zarf.olusturmaZamaniClient),
              oncekiKomutId: Value(zarf.oncekiKomutId),
              tekrarDenenenKomutId: Value(zarf.tekrarDenenenKomutId),
              zarfRevizyonu: Value(zarf.zarfRevizyonu),
              durum: Value(ZarfDurumu.pending.dbDegeri),
              denemeSayisi: Value(zarf.denemeSayisi),
              sonDenemeZamani: Value(zarf.sonDenemeZamani),
              terminalKod: Value(zarf.terminalKod),
              terminalMesaj: Value(zarf.terminalMesaj),
              discardZamani: Value(zarf.discardZamani),
              kayitZamani: Value(zarf.kayitZamani ?? DateTime.now()),
            ),
          );
    } on SqliteException catch (e) {
      // SQLITE_CONSTRAINT_PRIMARYKEY=1555, SQLITE_CONSTRAINT_UNIQUE=2067;
      // ikincisi (tenant,cihaz,sira) veya tekrar_denenen_komut_id
      // unique'inden gelebilir — sqlite hata metni kolon adini tasir.
      final kod = e.extendedResultCode;
      if (kod == 1555) {
        throw OutboxZarfCakismasi(zarf.komutId);
      }
      if (kod == 2067) {
        if (e.message.contains('tekrar_denenen_komut_id')) {
          throw OutboxTekrarCakismasi(zarf.komutId);
        }
        throw OutboxSiraCakismasi(zarf.cihazId, zarf.cihazSirasi);
      }
      rethrow;
    }
  }

  @override
  Future<OutboxZarf?> zarfBul(String komutId) async {
    final satir = await (_db.select(
      _tablo,
    )..where((t) => t.komutId.equals(komutId))).getSingleOrNull();
    return satir == null ? null : _modele(satir);
  }

  @override
  Future<OutboxZarf?> tekrarBul(String komutId) async {
    final satir =
        await (_db.select(_tablo)
              ..where((t) => t.tekrarDenenenKomutId.equals(komutId))
              ..orderBy([(t) => OrderingTerm.desc(t.cihazSirasi)])
              ..limit(1))
            .getSingleOrNull();
    return satir == null ? null : _modele(satir);
  }

  @override
  Future<OutboxZarf?> siraIleZarfBul({
    required String tenantId,
    required String cihazId,
    required BigInt cihazSirasi,
  }) async {
    final satir =
        await (_db.select(_tablo)..where(
              (t) =>
                  t.tenantBeyani.equals(tenantId) &
                  t.cihazId.equals(cihazId) &
                  t.cihazSirasi.equals(cihazSirasi),
            ))
            .getSingleOrNull();
    return satir == null ? null : _modele(satir);
  }

  @override
  Future<BigInt> sonrakiCihazSirasi({
    required String tenantId,
    required String cihazId,
  }) async {
    final son = _tablo.cihazSirasi.max();
    final satir =
        await (_db.selectOnly(_tablo)
              ..addColumns([son])
              ..where(
                _tablo.tenantBeyani.equals(tenantId) &
                    _tablo.cihazId.equals(cihazId),
              ))
            .getSingle();
    return (satir.read(son) ?? BigInt.zero) + BigInt.one;
  }

  @override
  Future<List<OutboxZarf>> gonderimKuyrugu({
    required String tenantId,
    required String cihazId,
  }) async {
    final satirlar =
        await (_db.select(_tablo)
              ..where(
                (t) =>
                    t.tenantBeyani.equals(tenantId) &
                    t.cihazId.equals(cihazId) &
                    t.durum.equals(ZarfDurumu.pending.dbDegeri) &
                    t.discardZamani.isNull(),
              )
              ..orderBy([(t) => OrderingTerm.asc(t.cihazSirasi)]))
            .get();
    return satirlar.map(_modele).toList();
  }

  @override
  Future<int> bekleyenSayisi({
    required String tenantId,
    required String cihazId,
  }) async {
    final sayi = _tablo.komutId.count();
    final satir =
        await (_db.selectOnly(_tablo)
              ..addColumns([sayi])
              ..where(
                _tablo.tenantBeyani.equals(tenantId) &
                    _tablo.cihazId.equals(cihazId) &
                    _tablo.durum.isIn([
                      ZarfDurumu.pending.dbDegeri,
                      ZarfDurumu.gonderiliyor.dbDegeri,
                    ]) &
                    _tablo.discardZamani.isNull(),
              ))
            .getSingle();
    return satir.read(sayi) ?? 0;
  }

  @override
  Future<List<OutboxZarf>> aksiyonBekleyenler({
    required String tenantId,
    required String cihazId,
  }) async {
    final satirlar =
        await (_db.select(_tablo)
              ..where(
                (t) =>
                    t.tenantBeyani.equals(tenantId) &
                    t.cihazId.equals(cihazId) &
                    t.durum.isIn([
                      ZarfDurumu.rejected.dbDegeri,
                      ZarfDurumu.conflicted.dbDegeri,
                    ]) &
                    t.discardZamani.isNull(),
              )
              ..orderBy([(t) => OrderingTerm.asc(t.cihazSirasi)]))
            .get();
    return satirlar.map(_modele).toList();
  }

  @override
  Future<void> gonderiliyorIsaretle(String komutId) =>
      _db.transaction(() async {
        final zarf = await _zorunluZarf(komutId);
        ZarfDurumGecisi.dogrula(zarf.durum, ZarfDurumu.gonderiliyor);
        final yazilan =
            await (_db.update(_tablo)..where(
                  (t) =>
                      t.komutId.equals(komutId) &
                      t.durum.equals(zarf.durum.dbDegeri),
                ))
                .write(
                  OutboxZarflariCompanion(
                    durum: Value(ZarfDurumu.gonderiliyor.dbDegeri),
                    sonDenemeZamani: Value(DateTime.now()),
                  ),
                );
        _yazimKoruma(komutId, yazilan);
      });

  @override
  Future<void> kabulEdildiIsaretle(String komutId) =>
      _gecis(komutId, ZarfDurumu.kabulEdildi);

  @override
  Future<void> reddet(String komutId, {required String kod, String? mesaj}) =>
      _terminal(komutId, ZarfDurumu.rejected, kod, mesaj);

  @override
  Future<void> conflictIsaretle(
    String komutId, {
    required String kod,
    String? mesaj,
  }) => _terminal(komutId, ZarfDurumu.conflicted, kod, mesaj);

  @override
  Future<void> denemeBasarisiz(String komutId) => _db.transaction(() async {
    final zarf = await _zorunluZarf(komutId);
    ZarfDurumGecisi.dogrula(zarf.durum, ZarfDurumu.pending);
    final yazilan =
        await (_db.update(_tablo)..where(
              (t) =>
                  t.komutId.equals(komutId) &
                  t.durum.equals(zarf.durum.dbDegeri),
            ))
            .write(
              OutboxZarflariCompanion(
                durum: Value(ZarfDurumu.pending.dbDegeri),
                denemeSayisi: Value(zarf.denemeSayisi + 1),
                sonDenemeZamani: Value(DateTime.now()),
              ),
            );
    _yazimKoruma(komutId, yazilan);
  });

  @override
  Future<void> lisansBeklet(String komutId) => _db.transaction(() async {
    final zarf = await _zorunluZarf(komutId);
    ZarfDurumGecisi.dogrula(zarf.durum, ZarfDurumu.pending);
    final yazilan =
        await (_db.update(_tablo)..where(
              (t) =>
                  t.komutId.equals(komutId) &
                  t.durum.equals(zarf.durum.dbDegeri),
            ))
            .write(
              OutboxZarflariCompanion(
                durum: Value(ZarfDurumu.pending.dbDegeri),
                sonDenemeZamani: Value(DateTime.now()),
              ),
            );
    _yazimKoruma(komutId, yazilan);
  });

  @override
  Future<void> discard(String komutId) async {
    final zarf = await _zorunluZarf(komutId);
    if (!(zarf.durum == ZarfDurumu.rejected ||
        zarf.durum == ZarfDurumu.conflicted)) {
      throw DiscardGecersizHatasi(zarf.durum.dbDegeri);
    }
    await (_db.update(_tablo)..where((t) => t.komutId.equals(komutId))).write(
      OutboxZarflariCompanion(discardZamani: Value(DateTime.now())),
    );
  }

  @override
  Future<int> staleGonderimleriSifirla({
    required String tenantId,
    required String cihazId,
    required Duration esik,
  }) {
    final sinir = DateTime.now().subtract(esik);
    return (_db.update(_tablo)..where(
          (t) =>
              t.tenantBeyani.equals(tenantId) &
              t.cihazId.equals(cihazId) &
              t.durum.equals(ZarfDurumu.gonderiliyor.dbDegeri) &
              t.discardZamani.isNull() &
              t.sonDenemeZamani.isSmallerOrEqualValue(sinir),
        ))
        .write(
          OutboxZarflariCompanion(durum: Value(ZarfDurumu.pending.dbDegeri)),
        );
  }

  /// Check-then-act yerine optimistic koruma: gecis okumasindan sonra
  /// baska bir yazici durumu degistirdiyse conditional update 0 satir
  /// yazar — gecis hatasi olarak yuzeye cik.
  void _yazimKoruma(String komutId, int yazilan) {
    if (yazilan == 0) {
      throw GecersizZarfGecisiHatasi('eszamanli', komutId);
    }
  }

  Future<OutboxZarf> _zorunluZarf(String komutId) async {
    final zarf = await zarfBul(komutId);
    if (zarf == null) throw ZarfBulunamadiHatasi(komutId);
    return zarf;
  }

  Future<void> _gecis(String komutId, ZarfDurumu hedef) =>
      _db.transaction(() async {
        final zarf = await _zorunluZarf(komutId);
        ZarfDurumGecisi.dogrula(zarf.durum, hedef);
        final yazilan =
            await (_db.update(_tablo)..where(
                  (t) =>
                      t.komutId.equals(komutId) &
                      t.durum.equals(zarf.durum.dbDegeri),
                ))
                .write(OutboxZarflariCompanion(durum: Value(hedef.dbDegeri)));
        _yazimKoruma(komutId, yazilan);
      });

  /// Terminal isaretleme + §4 cascade: zarfa `oncekiKomutId` ile bagli
  /// bekleyen komutlar `BAGIMLI_REDDEDILDI` ile cascad'lenir; cascade
  /// zincir boyunca transitiftir — hepsi tek tx'te.
  Future<void> _terminal(
    String komutId,
    ZarfDurumu durum,
    String kod,
    String? mesaj,
  ) => _db.transaction(() async {
    final zarf = await _zorunluZarf(komutId);
    ZarfDurumGecisi.dogrula(zarf.durum, durum);
    final yazilan = await _terminalYaz(
      komutId,
      durum,
      kod,
      mesaj,
      beklenenDurum: zarf.durum.dbDegeri,
    );
    _yazimKoruma(komutId, yazilan);
    if (durum == ZarfDurumu.rejected || durum == ZarfDurumu.conflicted) {
      await _bagimlilariReddet(komutId);
    }
  });

  Future<void> _bagimlilariReddet(String ebeveynKomutId) async {
    final bagimlilar =
        await (_db.select(_tablo)..where(
              (t) =>
                  t.oncekiKomutId.equals(ebeveynKomutId) &
                  t.durum.isIn([
                    ZarfDurumu.pending.dbDegeri,
                    ZarfDurumu.gonderiliyor.dbDegeri,
                  ]),
            ))
            .get();
    for (final b in bagimlilar) {
      await _terminalYaz(
        b.komutId,
        ZarfDurumu.rejected,
        'BAGIMLI_REDDEDILDI',
        'bagli oldugu zarf sonuclanamadi: $ebeveynKomutId',
      );
      await _bagimlilariReddet(b.komutId);
    }
  }

  Future<int> _terminalYaz(
    String komutId,
    ZarfDurumu durum,
    String kod,
    String? mesaj, {
    String? beklenenDurum,
  }) {
    final sorgu = _db.update(_tablo)..where((t) => t.komutId.equals(komutId));
    if (beklenenDurum != null) {
      sorgu.where((t) => t.durum.equals(beklenenDurum));
    }
    return sorgu.write(
      OutboxZarflariCompanion(
        durum: Value(durum.dbDegeri),
        terminalKod: Value(kod),
        terminalMesaj: Value(mesaj),
      ),
    );
  }

  OutboxZarf _modele(OutboxZarfiSatir s) => OutboxZarf(
    komutId: s.komutId,
    idempotencyKey: s.idempotencyKey,
    tenantBeyani: s.tenantBeyani,
    actorKullaniciId: s.actorKullaniciId,
    cihazId: s.cihazId,
    cihazSirasi: s.cihazSirasi,
    komutTipi: s.komutTipi,
    payloadJson: s.payloadJson,
    olusturmaZamaniClient: s.olusturmaZamaniClient,
    oncekiKomutId: s.oncekiKomutId,
    tekrarDenenenKomutId: s.tekrarDenenenKomutId,
    zarfRevizyonu: s.zarfRevizyonu,
    durum: ZarfDurumu.dbDegerinden(s.durum),
    denemeSayisi: s.denemeSayisi,
    sonDenemeZamani: s.sonDenemeZamani,
    terminalKod: s.terminalKod,
    terminalMesaj: s.terminalMesaj,
    discardZamani: s.discardZamani,
    kayitZamani: s.kayitZamani,
  );
}
