import 'dart:io';

import 'package:drift/drift.dart' hide isNull, isNotNull;
import 'package:drift/native.dart';
import 'package:sqlite3/sqlite3.dart';
import 'package:test/test.dart';
import 'package:tup_database/tup_database.dart';
import 'package:tup_sync/tup_sync.dart';

const _tenant = 't1';
const _cihaz = 'c1';

OutboxZarf _zarf(
  String komutId,
  BigInt sira, {
  String? oncekiKomutId,
  String tenantId = _tenant,
  String cihazId = _cihaz,
}) => OutboxZarf(
  komutId: komutId,
  idempotencyKey: 'idem-$komutId',
  tenantBeyani: tenantId,
  actorKullaniciId: 'u1',
  cihazId: cihazId,
  cihazSirasi: sira,
  komutTipi: 'satis-tamamla',
  payloadJson: '{}',
  olusturmaZamaniClient: DateTime.utc(2026, 12, 20, 10),
  zarfRevizyonu: 1,
  durum: ZarfDurumu.pending,
  oncekiKomutId: oncekiKomutId,
);

void main() {
  // Testler kapat-ac dayaniklilik senaryosu icin sirayla birden fazla
  // veritabani instance'i acar — drift'in tek-instance uyarisi burada
  // kasitli olarak susturulur.
  driftRuntimeOptions.dontWarnAboutMultipleDatabases = true;

  late TupYerelVeritabani db;
  late DriftOutboxDeposu depo;

  setUp(() {
    db = TupYerelVeritabani(NativeDatabase.memory());
    depo = DriftOutboxDeposu(db);
  });

  tearDown(() async {
    await db.close();
  });

  test('schemaVersion 2 ve outbox_zarflari tablosu olusur', () async {
    expect(db.schemaVersion, 2);
    final tablolar = await db
        .customSelect(
          "SELECT name FROM sqlite_master WHERE type='table' ORDER BY name",
        )
        .get();
    expect(
      tablolar.map((r) => r.read<String>('name')),
      contains('outbox_zarflari'),
    );
  });

  test(
    'ekle -> gonderimKuyrugu cihazSirasi sirali, bekleyenSayisi 1',
    () async {
      await depo.ekle(_zarf('k2', BigInt.from(2)));
      await depo.ekle(_zarf('k1', BigInt.from(1)));

      final kuyruk = await depo.gonderimKuyrugu(
        tenantId: _tenant,
        cihazId: _cihaz,
      );
      expect(kuyruk.map((z) => z.komutId), ['k1', 'k2']);
      expect(await depo.bekleyenSayisi(tenantId: _tenant, cihazId: _cihaz), 2);
      // Kuyruk tenant/cihaz kapsamli.
      expect(
        await depo.gonderimKuyrugu(tenantId: 't2', cihazId: _cihaz),
        isEmpty,
      );
    },
  );

  test('ayni komutId ikinci yazim dedupe hatasi uretir', () async {
    await depo.ekle(_zarf('k1', BigInt.from(1)));
    expect(
      () => depo.ekle(_zarf('k1', BigInt.from(9))),
      throwsA(
        isA<OutboxZarfCakismasi>().having((e) => e.kod, 'kod', 'ZARF_DEDUPE'),
      ),
    );
  });

  test('ayni cihaz+sira ikinci zarf icin sira dedupe hatasi', () async {
    await depo.ekle(_zarf('k1', BigInt.from(1)));
    expect(
      () => depo.ekle(_zarf('k2', BigInt.from(1))),
      throwsA(
        isA<OutboxSiraCakismasi>().having((e) => e.kod, 'kod', 'SIRA_DEDUPE'),
      ),
    );
  });

  test('durum CHECK: kapali kume disi durum reddedilir', () async {
    expect(
      () => db
          .into(db.outboxZarflari)
          .insert(
            OutboxZarflariCompanion(
              komutId: const Value('k1'),
              idempotencyKey: const Value('i'),
              tenantBeyani: const Value(_tenant),
              actorKullaniciId: const Value('u1'),
              cihazId: const Value(_cihaz),
              cihazSirasi: Value(BigInt.from(1)),
              komutTipi: const Value('t'),
              payloadJson: const Value('{}'),
              olusturmaZamaniClient: Value(DateTime.utc(2026)),
              zarfRevizyonu: const Value(1),
              durum: const Value('Bilinmiyor'),
              kayitZamani: Value(DateTime.now()),
            ),
          ),
      throwsA(isA<SqliteException>()),
    );
  });

  test('gonderiliyor -> kabulEdildi akisi; terminal zarf immutable', () async {
    await depo.ekle(_zarf('k1', BigInt.from(1)));
    await depo.gonderiliyorIsaretle('k1');
    await depo.kabulEdildiIsaretle('k1');

    final zarf = await depo.zarfBul('k1');
    expect(zarf!.durum, ZarfDurumu.kabulEdildi);
    // Terminalden hicbir gecis yok.
    expect(
      () => depo.gonderiliyorIsaretle('k1'),
      throwsA(isA<GecersizZarfGecisiHatasi>()),
    );
    // Kabul edilmis zarf kuyruk ve rozet disinda.
    expect(
      await depo.gonderimKuyrugu(tenantId: _tenant, cihazId: _cihaz),
      isEmpty,
    );
    expect(await depo.bekleyenSayisi(tenantId: _tenant, cihazId: _cihaz), 0);
  });

  test(
    'denemeBasarisiz: Gonderiliyor -> Pending + denemeSayisi artar',
    () async {
      await depo.ekle(_zarf('k1', BigInt.from(1)));
      await depo.gonderiliyorIsaretle('k1');
      await depo.denemeBasarisiz('k1');

      final zarf = await depo.zarfBul('k1');
      expect(zarf!.durum, ZarfDurumu.pending);
      expect(zarf.denemeSayisi, 1);
      expect(zarf.sonDenemeZamani, isNotNull);
    },
  );

  test(
    'reddet terminal + bagimli zarf BAGIMLI_REDDEDILDI cascade (transitif)',
    () async {
      await depo.ekle(_zarf('a', BigInt.from(1)));
      await depo.ekle(_zarf('b', BigInt.from(2), oncekiKomutId: 'a'));
      await depo.ekle(_zarf('c', BigInt.from(3), oncekiKomutId: 'b'));
      await depo.ekle(_zarf('d', BigInt.from(4))); // bagimsiz

      await depo.gonderiliyorIsaretle('a');
      await depo.reddet('a', kod: 'YETKI', mesaj: 'revoke');

      final a = await depo.zarfBul('a');
      final b = await depo.zarfBul('b');
      final c = await depo.zarfBul('c');
      final d = await depo.zarfBul('d');
      expect(a!.durum, ZarfDurumu.rejected);
      expect(a.terminalKod, 'YETKI');
      expect(b!.durum, ZarfDurumu.rejected);
      expect(b.terminalKod, 'BAGIMLI_REDDEDILDI');
      expect(c!.durum, ZarfDurumu.rejected);
      expect(c.terminalKod, 'BAGIMLI_REDDEDILDI');
      expect(d!.durum, ZarfDurumu.pending);
      // Cascade zarf pending'den rejected'a — domain'e teslim edilmedi.
      expect(
        (await depo.gonderimKuyrugu(
          tenantId: _tenant,
          cihazId: _cihaz,
        )).map((z) => z.komutId),
        ['d'],
      );
    },
  );

  test('conflictIsaretle terminal + aksiyonBekleyenler gorunur', () async {
    await depo.ekle(_zarf('k1', BigInt.from(1)));
    await depo.gonderiliyorIsaretle('k1');
    await depo.conflictIsaretle('k1', kod: 'FIYAT_UYUMSUZ');

    final bekleyen = await depo.aksiyonBekleyenler(
      tenantId: _tenant,
      cihazId: _cihaz,
    );
    expect(bekleyen.single.komutId, 'k1');
    expect(bekleyen.single.terminalKod, 'FIYAT_UYUMSUZ');
  });

  test('discard: kayit korunur, aksiyon listesinden cikar', () async {
    await depo.ekle(_zarf('k1', BigInt.from(1)));
    await depo.gonderiliyorIsaretle('k1');
    await depo.reddet('k1', kod: 'X');

    await depo.discard('k1');
    final zarf = await depo.zarfBul('k1');
    expect(zarf, isNotNull); // terminal kayit silinmeden korunur
    expect(zarf!.durum, ZarfDurumu.rejected);
    expect(zarf.discardZamani, isNotNull);
    expect(
      await depo.aksiyonBekleyenler(tenantId: _tenant, cihazId: _cihaz),
      isEmpty,
    );
  });

  test('discard yalniz Rejected/Conflicted icin gecerli', () async {
    await depo.ekle(_zarf('k1', BigInt.from(1)));
    expect(
      () => depo.discard('k1'),
      throwsA(
        isA<DiscardGecersizHatasi>().having(
          (e) => e.kod,
          'kod',
          'ZARF_DISCARD',
        ),
      ),
    );
    await depo.gonderiliyorIsaretle('k1');
    await depo.kabulEdildiIsaretle('k1');
    expect(() => depo.discard('k1'), throwsA(isA<DiscardGecersizHatasi>()));
  });

  test('bilinmeyen komutId icin kararli hata', () async {
    expect(
      () => depo.gonderiliyorIsaretle('yok'),
      throwsA(
        isA<ZarfBulunamadiHatasi>().having(
          (e) => e.kod,
          'kod',
          'ZARF_BULUNAMADI',
        ),
      ),
    );
  });

  test('staleGonderimleriSifirla esik: taze gonderim geri alinmaz, '
      'eski deneme sifirlanir', () async {
    await depo.ekle(_zarf('k1', BigInt.from(1)));
    await depo.ekle(_zarf('k2', BigInt.from(2)));
    await depo.gonderiliyorIsaretle('k1');
    await depo.gonderiliyorIsaretle('k2');
    // k2'nin denemesini 2 saat onceye tarihle.
    await (db.update(
      db.outboxZarflari,
    )..where((t) => t.komutId.equals('k2'))).write(
      OutboxZarflariCompanion(
        sonDenemeZamani: Value(
          DateTime.now().subtract(const Duration(hours: 2)),
        ),
      ),
    );

    expect(
      await depo.staleGonderimleriSifirla(
        tenantId: _tenant,
        cihazId: _cihaz,
        esik: const Duration(minutes: 30),
      ),
      1,
    );
    // Ucusta kabul edilebilecek taze deneme Gonderiliyor'da kalir.
    expect((await depo.zarfBul('k1'))!.durum, ZarfDurumu.gonderiliyor);
    expect((await depo.zarfBul('k2'))!.durum, ZarfDurumu.pending);
  });

  test('ayni cihaz+sira farkli tenant icin bagimsiz kullanilabilir', () async {
    await depo.ekle(_zarf('k1', BigInt.from(1)));
    await depo.ekle(_zarf('k2', BigInt.from(1), tenantId: 't2'));
    expect(
      (await depo.gonderimKuyrugu(
        tenantId: 't2',
        cihazId: _cihaz,
      )).single.komutId,
      'k2',
    );
  });

  test('uygulama kapanisi kayipsiz: dosya DB kapat-ac, zarf korunur', () async {
    final dizin = await Directory.systemTemp.createTemp('tbp155_');
    final dosya = File('${dizin.path}/outbox.db');
    try {
      final db1 = TupYerelVeritabani(NativeDatabase(dosya));
      final depo1 = DriftOutboxDeposu(db1);
      await depo1.ekle(_zarf('k1', BigInt.from(1)));
      await depo1.ekle(_zarf('k2', BigInt.from(2)));
      await depo1.gonderiliyorIsaretle('k1');
      await db1.close();

      // Yeniden acilis — ayni dosya.
      final db2 = TupYerelVeritabani(NativeDatabase(dosya));
      final depo2 = DriftOutboxDeposu(db2);
      expect((await depo2.zarfBul('k1'))!.durum, ZarfDurumu.gonderiliyor);
      // Acilis recovery'si: coordinator baslamadan once esik=0 ile.
      // Kapanista Gonderiliyor'da kalan zarf kaybolmaz — Pending'e
      // sifirlanip tekrar gonderilir (ADR-008).
      expect(
        await depo2.staleGonderimleriSifirla(
          tenantId: _tenant,
          cihazId: _cihaz,
          esik: Duration.zero,
        ),
        1,
      );
      expect(
        (await depo2.gonderimKuyrugu(
          tenantId: _tenant,
          cihazId: _cihaz,
        )).map((z) => z.komutId),
        ['k1', 'k2'],
      );
      await db2.close();
    } finally {
      await dizin.delete(recursive: true);
    }
  });

  test(
    'v1 -> v2 migration: mevcut veri korunur, outbox tablosu eklenir',
    () async {
      final dizin = await Directory.systemTemp.createTemp('tbp155m_');
      final dosya = File('${dizin.path}/mig.db');
      try {
        // v1 semasini ham sqlite ile kur (outbox'suz iki tablo).
        final ham = sqlite3.open(dosya.path);
        ham.execute('''
        CREATE TABLE yerel_projeksiyonlar (
          anahtar TEXT NOT NULL PRIMARY KEY,
          kaynak TEXT NOT NULL,
          veri_json TEXT NOT NULL,
          son_guncelleme INTEGER NULL,
          kaynak_revizyon INTEGER NOT NULL
        );
        CREATE TABLE sync_durum (
          tenant_id TEXT NOT NULL,
          cihaz_id TEXT NOT NULL,
          son_islenen_sira INTEGER NOT NULL DEFAULT 0,
          son_sync_zamani INTEGER NULL,
          PRIMARY KEY (tenant_id, cihaz_id)
        );
        INSERT INTO yerel_projeksiyonlar
          (anahtar, kaynak, veri_json, kaynak_revizyon)
          VALUES ('musteri:x', 'musteri', '{}', 5);
        INSERT INTO sync_durum (tenant_id, cihaz_id, son_islenen_sira)
          VALUES ('t1', 'c1', 42);
        PRAGMA user_version = 1;
      ''');
        ham.close();

        final db2 = TupYerelVeritabani(NativeDatabase(dosya));
        final projeksiyon = await (db2.select(
          db2.yerelProjeksiyonlar,
        )).getSingle();
        expect(projeksiyon.anahtar, 'musteri:x');
        expect(projeksiyon.kaynakRevizyon, BigInt.from(5));
        final sync = await (db2.select(db2.syncDurum)).getSingle();
        expect(sync.sonIslenenSira, BigInt.from(42));

        // Yeni tablo kullanilabilir.
        await DriftOutboxDeposu(db2).ekle(_zarf('k1', BigInt.from(1)));
        expect((await DriftOutboxDeposu(db2).zarfBul('k1'))!.komutId, 'k1');
        await db2.close();
      } finally {
        await dizin.delete(recursive: true);
      }
    },
  );
}
