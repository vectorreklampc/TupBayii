import 'dart:io';

import 'package:drift/drift.dart';
import 'package:drift/native.dart';

import 'bekleyen_gonderim_tablosu.dart';
import 'outbox_tablosu.dart';
import 'yerel_tablolar.dart';

part 'tup_yerel_veritabani.g.dart';

/// Cihazdaki durabil local store (sozlesme §1): read projection cache'i,
/// sync metadata'si ve durable offline outbox'un sema sahibi. Authoritative
/// degildir; server revizyonlu refresh ile beslenir (§6). Senkronizasyon
/// kararlari `tup_sync`'tedir.
///
/// v2: `outbox_zarflari` eklendi (TBP-155 durable outbox, ADR-008).
/// v3: `yerel_projeksiyonlar.bekleyen_yerel_etki` eklendi (TBP-159
/// stale/refresh, sozlesme §6).
/// v6: `bekleyen_gonderimler` eklendi (TBP-162 gonderim oncesi kayit).
@DriftDatabase(
  tables: [YerelProjeksiyonlar, SyncDurum, OutboxZarflari, BekleyenGonderimler],
)
class TupYerelVeritabani extends _$TupYerelVeritabani {
  TupYerelVeritabani(super.executor);

  /// Kalici depo: dosya ve ust dizini yoksa olusur, SQLite ayri isolate'te
  /// calisir.
  TupYerelVeritabani.dosyada(File dosya)
    : super(NativeDatabase.createInBackground(dosya));

  @override
  int get schemaVersion => 6;

  @override
  MigrationStrategy get migration => MigrationStrategy(
    onCreate: (m) => m.createAll(),
    onUpgrade: (m, from, to) async {
      if (from < 2) {
        await m.createTable(outboxZarflari);
      }
      if (from < 3) {
        await m.addColumn(
          yerelProjeksiyonlar,
          yerelProjeksiyonlar.bekleyenYerelEtki,
        );
      }
      if (from >= 2 && from < 4) {
        // Tablo v2'de geldi; v4 yalniz kolon ekler. from<2'de
        // createTable zaten guncel (v4) sekli kurar — ikinci
        // addColumn "duplicate column" uretirdi.
        await m.addColumn(outboxZarflari, outboxZarflari.tekrarDenenenKomutId);
      }
      if (from >= 2 && from < 5) {
        // Tek-retry tekilligi: tablo eski surumlerden geldiyse index
        // eklenir; taze createTable uniqueKeys'i zaten tasir.
        await customStatement(
          'CREATE UNIQUE INDEX IF NOT EXISTS uq_outbox_tekrar '
          'ON outbox_zarflari (tekrar_denenen_komut_id)',
        );
      }
      if (from < 6) {
        await m.createTable(bekleyenGonderimler);
        await m.createIndex(uqBekleyenAcik);
      }
    },
    // Sema evrimi bu dosyada surum bazli adimlarla buyur; yikici
    // migration (drop/recreate) local outbox kaybi uretir — yasak.
    beforeOpen: (details) async {
      await customStatement('PRAGMA foreign_keys = ON');
    },
  );
}
