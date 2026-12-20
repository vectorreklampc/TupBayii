import 'package:drift/drift.dart';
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
@DriftDatabase(tables: [YerelProjeksiyonlar, SyncDurum, OutboxZarflari])
class TupYerelVeritabani extends _$TupYerelVeritabani {
  TupYerelVeritabani(super.executor);

  @override
  int get schemaVersion => 3;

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
    },
    // Sema evrimi bu dosyada surum bazli adimlarla buyur; yikici
    // migration (drop/recreate) local outbox kaybi uretir — yasak.
    beforeOpen: (details) async {
      await customStatement('PRAGMA foreign_keys = ON');
    },
  );
}
