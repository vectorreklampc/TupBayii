import 'package:drift/drift.dart';

/// Durable offline outbox (ADR-008 + sozlesme §2). §2 envelope alanlari +
/// outbox metadata'si (durum/deneme/terminal/discard) tasir. `durum`
/// kapali kumedir; CHECK ile DB katmaninda da garanti edilir.
@DataClassName('OutboxZarfiSatir')
// IF NOT EXISTS: sema kurulup surumu yazilmadan kapanan dosya yeniden acilir.
@TableIndex.sql(
  'CREATE INDEX IF NOT EXISTS outbox_gonderim_kuyrugu ON outbox_zarflari '
  '(tenant_beyani, cihaz_id)',
)
class OutboxZarflari extends Table {
  /// Zarf kimligi (uuidv7) — dedupe dogal anahtari.
  TextColumn get komutId => text()();

  /// Domain komutunun intent anahtari.
  TextColumn get idempotencyKey => text()();

  /// Client tenant beyani — authority degildir.
  TextColumn get tenantBeyani => text()();

  /// Komutu ureten kullanici.
  TextColumn get actorKullaniciId => text()();

  /// Kayitli cihaz beyani.
  TextColumn get cihazId => text()();

  /// Cihaz basina monoton sira; (tenantBeyani, cihazId, cihazSirasi)
  /// unique — sira kapsami sozlesme §5'teki (tenant, cihaz) ile ayni.
  Int64Column get cihazSirasi => int64()();

  /// §3 matrisindeki komut tip adi.
  TextColumn get komutTipi => text()();

  /// Domain komut govdesi (JSON).
  TextColumn get payloadJson => text()();

  /// Bilgilendirme; siralama authority'si degildir.
  DateTimeColumn get olusturmaZamaniClient => dateTime()();

  /// §4 BAGIMLI_REDDEDILDI cascade baglantisi; null = bagimsiz.
  TextColumn get oncekiKomutId => text().nullable()();

  /// §6 retry baglantisi: bu zarf hangi terminal zarfin tekrar
  /// denemesidir; koordinator terminal onculu bu bagla cozumler.
  TextColumn get tekrarDenenenKomutId => text().nullable()();

  /// Envelope sema revizyonu.
  IntColumn get zarfRevizyonu => integer()();

  /// Kapali durum kumesi: Pending/Gonderiliyor/KabulEdildi/Rejected/Conflicted
  /// (table-level CHECK, asagida).
  TextColumn get durum => text()();

  /// Basarisiz gonderim denemesi sayisi.
  IntColumn get denemeSayisi => integer().withDefault(const Constant(0))();

  DateTimeColumn get sonDenemeZamani => dateTime().nullable()();

  /// Terminal sonucun kararli hata kodu (Rejected/Conflicted icin).
  TextColumn get terminalKod => text().nullable()();
  TextColumn get terminalMesaj => text().nullable()();

  /// §6 discard zamani; kayit gecmiste korunur.
  DateTimeColumn get discardZamani => dateTime().nullable()();

  /// Local outbox'a yazim zamani.
  DateTimeColumn get kayitZamani => dateTime()();

  @override
  Set<Column> get primaryKey => {komutId};

  @override
  List<Set<Column>> get uniqueKeys => [
    {tenantBeyani, cihazId, cihazSirasi},
    // §6: bir terminal zarfin en fazla bir yerine-gecen denemesi
    // olabilir — ikinci retry atomik olarak reddedilir.
    {tekrarDenenenKomutId},
  ];

  @override
  List<String> get customConstraints => const [
    "CHECK (durum IN ('Pending','Gonderiliyor','KabulEdildi','Rejected','Conflicted'))",
  ];
}
