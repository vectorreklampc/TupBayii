import 'package:drift/drift.dart';
import 'yerel_tablolar.dart';

part 'tup_yerel_veritabani.g.dart';

/// Cihazdaki durabil local store (sozlesme §1): read projection cache'i ve
/// sync metadata'sinin sema sahibi. Authoritative degildir; server revizyonlu
/// refresh ile beslenir (§6). Senkronizasyon kararlari `tup_sync`'tedir.
@DriftDatabase(tables: [YerelProjeksiyonlar, SyncDurum])
class TupYerelVeritabani extends _$TupYerelVeritabani {
  TupYerelVeritabani(super.executor);

  @override
  int get schemaVersion => 1;

  @override
  MigrationStrategy get migration => MigrationStrategy(
    onCreate: (m) => m.createAll(),
    // Sema evrimi bu dosyada surum bazli adimlarla buyur; yikici
    // migration (drop/recreate) local outbox kaybi uretir — yasak.
    beforeOpen: (details) async {
      await customStatement('PRAGMA foreign_keys = ON');
    },
  );
}
