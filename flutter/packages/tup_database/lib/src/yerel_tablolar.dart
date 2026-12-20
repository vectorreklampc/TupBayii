import 'package:drift/drift.dart';

/// Sozlesme §6: local read projection `son_guncelleme` ve `kaynak_revizyon`
/// tasir; TTL'siz veri `stale` rozetiyle gosterilir, authoritative degildir.
/// `stale` durumu saklanmaz — `sonGuncelleme` + yenileme politikasindan
/// turetilir; `sonGuncelleme` hic refresh yapilmamissa null kalir.
class YerelProjeksiyonlar extends Table {
  /// Projection satirinin stable kimligi, or. `musteri:{id}`, `katalog:urunler`.
  TextColumn get anahtar => text()();

  /// Kapali kume projection turu: `katalog`, `musteri`, `gorev`.
  TextColumn get kaynak => text()();

  /// Server'dan cekilen projection govdesi (JSON).
  TextColumn get veriJson => text()();

  /// Son basarili server refresh zamani; null = hic yenilenmemis (stale).
  DateTimeColumn get sonGuncelleme => dateTime().nullable()();

  /// Server tarafli revizyon — refresh karsilastirmasi ve stale
  /// degerlendirmesi icin kullanilir (sozlesme §6 `kaynak_revizyon`).
  Int64Column get kaynakRevizyon => int64()();

  /// Kabul edilmemis yerel yazim etkisi: optimistic `yerelYazimUygula`
  /// set eder, komut sonuclaninca `yerelEtkiKaldir` temizler. Isaretli
  /// satir revizyonlu refresh tarafindan ezilemez (sozlesme §6).
  BoolColumn get bekleyenYerelEtki =>
      boolean().withDefault(const Constant(false))();

  @override
  Set<Column> get primaryKey => {anahtar};
}

/// `(tenant, cihaz)` kapsamli sync metadata satiri (sozlesme §5):
/// server'in dondurdugu `sonIslenenSira` tenant bazinda saklanir —
/// tenant degisiminde onceki tenant'in sirasiyla karismaz.
class SyncDurum extends Table {
  /// Tenant kimligi — server-side `(tenant, cihaz)` sira kapsaminin
  /// local karsiligi; `DogrulanmisTenantBaglami`'nin tenant'i.
  TextColumn get tenantId => text()();

  /// Kayitli cihaz kimligi (sozlesme §2 `cihazId`).
  TextColumn get cihazId => text()();

  /// Server'in son sync kabul cevabinda dondurdugu islenen sira (§5).
  Int64Column get sonIslenenSira =>
      int64().withDefault(Constant(BigInt.zero))();

  /// Son basarili sync zamani; null = hic sync yapilmamis.
  DateTimeColumn get sonSyncZamani => dateTime().nullable()();

  @override
  Set<Column> get primaryKey => {tenantId, cihazId};
}
