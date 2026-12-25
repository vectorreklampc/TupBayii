import 'dart:io';

import 'package:drift/drift.dart' hide isNull, isNotNull;
import 'package:drift/native.dart';
import 'package:sqlite3/sqlite3.dart';
import 'package:test/test.dart';
import 'package:tup_database/tup_database.dart';
import 'package:tup_sync/tup_sync.dart';

const _tenant = '11111111-2222-3333-4444-555555555555';
const _tenant2 = '66666666-7777-4888-8999-000000000000';
const _cihaz = 'aaaaaaaa-bbbb-4ccc-8ddd-eeeeeeeeeeee';
const _kullanici = '12345678-9abc-4ef0-9234-56789abcdef0';

String _id(int n) => '00000000-0000-7000-8000-${n.toString().padLeft(12, '0')}';

OutboxZarf _zarf(
  String komutId,
  BigInt sira, {
  String? oncekiKomutId,
  String? tekrarDenenenKomutId,
  String tenantId = _tenant,
  String cihazId = _cihaz,
}) => OutboxZarf(
  komutId: komutId,
  idempotencyKey: 'idem-$komutId',
  tenantBeyani: tenantId,
  actorKullaniciId: _kullanici,
  cihazId: cihazId,
  cihazSirasi: sira,
  komutTipi: 'satis-tamamla',
  payloadJson: '{}',
  olusturmaZamaniClient: DateTime.utc(2026, 12, 20, 10),
  zarfRevizyonu: 1,
  durum: ZarfDurumu.pending,
  oncekiKomutId: oncekiKomutId,
  tekrarDenenenKomutId: tekrarDenenenKomutId,
);

/// Windows'ta sqlite dosya tutamacinin serbest kalmasi `close()`'tan
/// hemen sonra gecikebilir (errno=32) — kisa retry ile temizle.
Future<void> _dizinTemizle(Directory dizin) async {
  for (var i = 0; i < 10; i++) {
    try {
      await dizin.delete(recursive: true);
      return;
    } on PathAccessException {
      await Future<void>.delayed(const Duration(milliseconds: 100));
    }
  }
  await dizin.delete(recursive: true);
}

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

  test('schemaVersion 6 ve outbox_zarflari tablosu olusur', () async {
    expect(db.schemaVersion, 6);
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
      await depo.ekle(_zarf(_id(2), BigInt.from(2)));
      await depo.ekle(_zarf(_id(1), BigInt.from(1)));

      final kuyruk = await depo.gonderimKuyrugu(
        tenantId: _tenant,
        cihazId: _cihaz,
      );
      expect(kuyruk.map((z) => z.komutId), [_id(1), _id(2)]);
      expect(await depo.bekleyenSayisi(tenantId: _tenant, cihazId: _cihaz), 2);
      // Kuyruk tenant/cihaz kapsamli.
      expect(
        await depo.gonderimKuyrugu(tenantId: _tenant2, cihazId: _cihaz),
        isEmpty,
      );
    },
  );

  test('ayni komutId ikinci yazim dedupe hatasi uretir', () async {
    await depo.ekle(_zarf(_id(1), BigInt.from(1)));
    expect(
      () => depo.ekle(_zarf(_id(1), BigInt.from(9))),
      throwsA(
        isA<OutboxZarfCakismasi>().having((e) => e.kod, 'kod', 'ZARF_DEDUPE'),
      ),
    );
  });

  test('ayni cihaz+sira ikinci zarf icin sira dedupe hatasi', () async {
    await depo.ekle(_zarf(_id(1), BigInt.from(1)));
    expect(
      () => depo.ekle(_zarf(_id(2), BigInt.from(1))),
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
              komutId: Value(_id(1)),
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
    await depo.ekle(_zarf(_id(1), BigInt.from(1)));
    await depo.gonderiliyorIsaretle(_id(1));
    await depo.kabulEdildiIsaretle(_id(1));

    final zarf = await depo.zarfBul(_id(1));
    expect(zarf!.durum, ZarfDurumu.kabulEdildi);
    // Terminalden hicbir gecis yok.
    expect(
      () => depo.gonderiliyorIsaretle(_id(1)),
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
    'lisansBeklet: Gonderiliyor -> Pending, denemeSayisi DEGISMEZ',
    () async {
      await depo.ekle(_zarf(_id(1), BigInt.from(1)));
      await depo.gonderiliyorIsaretle(_id(1));
      await depo.lisansBeklet(_id(1));

      final zarf = await depo.zarfBul(_id(1));
      expect(zarf!.durum, ZarfDurumu.pending);
      expect(zarf.denemeSayisi, 0);
      expect(zarf.sonDenemeZamani, isNotNull);
    },
  );

  test(
    'denemeBasarisiz: Gonderiliyor -> Pending + denemeSayisi artar',
    () async {
      await depo.ekle(_zarf(_id(1), BigInt.from(1)));
      await depo.gonderiliyorIsaretle(_id(1));
      await depo.denemeBasarisiz(_id(1));

      final zarf = await depo.zarfBul(_id(1));
      expect(zarf!.durum, ZarfDurumu.pending);
      expect(zarf.denemeSayisi, 1);
      expect(zarf.sonDenemeZamani, isNotNull);
    },
  );

  test(
    'reddet terminal + bagimli zarf BAGIMLI_REDDEDILDI cascade (transitif)',
    () async {
      await depo.ekle(_zarf(_id(10), BigInt.from(1)));
      await depo.ekle(_zarf(_id(11), BigInt.from(2), oncekiKomutId: _id(10)));
      await depo.ekle(_zarf(_id(12), BigInt.from(3), oncekiKomutId: _id(11)));
      await depo.ekle(_zarf(_id(13), BigInt.from(4))); // bagimsiz

      await depo.gonderiliyorIsaretle(_id(10));
      await depo.reddet(_id(10), kod: 'YETKI', mesaj: 'revoke');

      final a = await depo.zarfBul(_id(10));
      final b = await depo.zarfBul(_id(11));
      final c = await depo.zarfBul(_id(12));
      final d = await depo.zarfBul(_id(13));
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
        [_id(13)],
      );
    },
  );

  test('conflictIsaretle terminal + aksiyonBekleyenler gorunur', () async {
    await depo.ekle(_zarf(_id(1), BigInt.from(1)));
    await depo.gonderiliyorIsaretle(_id(1));
    await depo.conflictIsaretle(_id(1), kod: 'FIYAT_UYUMSUZ');

    final bekleyen = await depo.aksiyonBekleyenler(
      tenantId: _tenant,
      cihazId: _cihaz,
    );
    expect(bekleyen.single.komutId, _id(1));
    expect(bekleyen.single.terminalKod, 'FIYAT_UYUMSUZ');
  });

  test('discard: kayit korunur, aksiyon listesinden cikar', () async {
    await depo.ekle(_zarf(_id(1), BigInt.from(1)));
    await depo.gonderiliyorIsaretle(_id(1));
    await depo.reddet(_id(1), kod: 'X');

    await depo.discard(_id(1));
    final zarf = await depo.zarfBul(_id(1));
    expect(zarf, isNotNull); // terminal kayit silinmeden korunur
    expect(zarf!.durum, ZarfDurumu.rejected);
    expect(zarf.discardZamani, isNotNull);
    expect(
      await depo.aksiyonBekleyenler(tenantId: _tenant, cihazId: _cihaz),
      isEmpty,
    );
  });

  test('discard yalniz Rejected/Conflicted icin gecerli', () async {
    await depo.ekle(_zarf(_id(1), BigInt.from(1)));
    expect(
      () => depo.discard(_id(1)),
      throwsA(
        isA<DiscardGecersizHatasi>().having(
          (e) => e.kod,
          'kod',
          'ZARF_DISCARD',
        ),
      ),
    );
    await depo.gonderiliyorIsaretle(_id(1));
    await depo.kabulEdildiIsaretle(_id(1));
    expect(() => depo.discard(_id(1)), throwsA(isA<DiscardGecersizHatasi>()));
  });

  test('bilinmeyen komutId icin kararli hata', () async {
    expect(
      () => depo.gonderiliyorIsaretle(_id(99)),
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
    await depo.ekle(_zarf(_id(1), BigInt.from(1)));
    await depo.ekle(_zarf(_id(2), BigInt.from(2)));
    await depo.gonderiliyorIsaretle(_id(1));
    await depo.gonderiliyorIsaretle(_id(2));
    // k2'nin denemesini 2 saat onceye tarihle.
    await (db.update(
      db.outboxZarflari,
    )..where((t) => t.komutId.equals(_id(2)))).write(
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
    expect((await depo.zarfBul(_id(1)))!.durum, ZarfDurumu.gonderiliyor);
    expect((await depo.zarfBul(_id(2)))!.durum, ZarfDurumu.pending);
  });

  test('ayni cihaz+sira farkli tenant icin bagimsiz kullanilabilir', () async {
    await depo.ekle(_zarf(_id(1), BigInt.from(1)));
    await depo.ekle(_zarf(_id(2), BigInt.from(1), tenantId: _tenant2));
    expect(
      (await depo.gonderimKuyrugu(
        tenantId: _tenant2,
        cihazId: _cihaz,
      )).single.komutId,
      _id(2),
    );
  });

  test(
    'siraIleZarfBul (tenant,cihaz,sira) tekil cozumler — §5 reconciliation',
    () async {
      await depo.ekle(_zarf(_id(1), BigInt.from(1)));
      await depo.ekle(_zarf(_id(2), BigInt.from(2)));
      await depo.ekle(_zarf(_id(3), BigInt.from(2), tenantId: _tenant2));

      final bulunan = await depo.siraIleZarfBul(
        tenantId: _tenant,
        cihazId: _cihaz,
        cihazSirasi: BigInt.from(2),
      );
      expect(bulunan!.komutId, _id(2));

      // Tenant scope'i dogru — ayni siradaki diger tenant zarfina karismaz.
      final diger = await depo.siraIleZarfBul(
        tenantId: _tenant2,
        cihazId: _cihaz,
        cihazSirasi: BigInt.from(2),
      );
      expect(diger!.komutId, _id(3));

      // Olmayan sira null doner (kalici bosluk adayi).
      expect(
        await depo.siraIleZarfBul(
          tenantId: _tenant,
          cihazId: _cihaz,
          cihazSirasi: BigInt.from(99),
        ),
        isNull,
      );
    },
  );

  test('uygulama kapanisi kayipsiz: dosya DB kapat-ac, zarf korunur', () async {
    final dizin = await Directory.systemTemp.createTemp('tbp155_');
    final dosya = File('${dizin.path}/outbox.db');
    try {
      final db1 = TupYerelVeritabani(NativeDatabase(dosya));
      final depo1 = DriftOutboxDeposu(db1);
      await depo1.ekle(_zarf(_id(1), BigInt.from(1)));
      await depo1.ekle(_zarf(_id(2), BigInt.from(2)));
      await depo1.gonderiliyorIsaretle(_id(1));
      await db1.close();

      // Yeniden acilis — ayni dosya.
      final db2 = TupYerelVeritabani(NativeDatabase(dosya));
      final depo2 = DriftOutboxDeposu(db2);
      expect((await depo2.zarfBul(_id(1)))!.durum, ZarfDurumu.gonderiliyor);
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
        [_id(1), _id(2)],
      );
      await db2.close();
    } finally {
      await _dizinTemizle(dizin);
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
        await DriftOutboxDeposu(db2).ekle(_zarf(_id(1), BigInt.from(1)));
        expect((await DriftOutboxDeposu(db2).zarfBul(_id(1)))!.komutId, _id(1));
        await db2.close();
      } finally {
        await _dizinTemizle(dizin);
      }
    },
  );

  test('sonrakiCihazSirasi (tenant, cihaz) kapsamli monoton sayac', () async {
    expect(
      await depo.sonrakiCihazSirasi(tenantId: _tenant, cihazId: _cihaz),
      BigInt.one,
    );
    await depo.ekle(_zarf(_id(1), BigInt.from(1)));
    await depo.ekle(_zarf(_id(2), BigInt.from(7), tenantId: _tenant2));
    expect(
      await depo.sonrakiCihazSirasi(tenantId: _tenant, cihazId: _cihaz),
      BigInt.from(2),
    );
    // Baska tenant'in sirasi karismaz.
    expect(
      await depo.sonrakiCihazSirasi(tenantId: _tenant2, cihazId: _cihaz),
      BigInt.from(8),
    );
    // Baska cihazin yuksek sirasi kapsam disi: (tenant, cihaz) bazinda
    // MAX — global aggregate degil.
    const cihaz2 = 'bbbbbbbb-cccc-4ddd-8eee-ffffffffffff';
    await depo.ekle(_zarf(_id(3), BigInt.from(99), cihazId: cihaz2));
    expect(
      await depo.sonrakiCihazSirasi(tenantId: _tenant, cihazId: _cihaz),
      BigInt.from(2),
    );
    expect(
      await depo.sonrakiCihazSirasi(tenantId: _tenant, cihazId: cihaz2),
      BigInt.from(100),
    );
  });

  test(
    'ekle kapali alan/revizyon/tip kumesini kalici sinirda dogrular',
    () async {
      // Gecerli zarf normal yoluna devam eder.
      await depo.ekle(_zarf(_id(1), BigInt.from(1)));
      // Tip kumesi disi zarf kalici sinirda da reddedilir.
      final zarf2 = _zarf(_id(2), BigInt.from(2));
      expect(
        depo.ekle(
          OutboxZarf(
            komutId: zarf2.komutId,
            idempotencyKey: zarf2.idempotencyKey,
            tenantBeyani: zarf2.tenantBeyani,
            actorKullaniciId: zarf2.actorKullaniciId,
            cihazId: zarf2.cihazId,
            cihazSirasi: zarf2.cihazSirasi,
            komutTipi: 'ters-satis',
            payloadJson: zarf2.payloadJson,
            olusturmaZamaniClient: zarf2.olusturmaZamaniClient,
            zarfRevizyonu: 1,
            durum: ZarfDurumu.pending,
          ),
        ),
        throwsA(
          isA<ZarfDogrulamaHatasi>().having(
            (e) => e.kod,
            'kod',
            'KOMUT_TIPI_BILINMIYOR',
          ),
        ),
      );
      expect(await depo.zarfBul(_id(2)), isNull);
    },
  );

  test('SyncKoordinator gercek depo ile roundtrip', () async {
    await depo.ekle(_zarf(_id(1), BigInt.from(1)));
    await depo.ekle(_zarf(_id(2), BigInt.from(2)));
    final koor = SyncKoordinator(
      depo: depo,
      gonderici: _TestGonderici([const SyncKabul(), const SyncGeciciHata()]),
      baglanti: const _Cevrimici(),
    );
    final rapor = await koor.senkronize(tenantId: _tenant, cihazId: _cihaz);
    expect(rapor.durum, SyncDurumu.kismi);
    expect(rapor.kabulEdildi, 1);
    expect(rapor.geciciHata, 1);
    expect((await depo.zarfBul(_id(1)))!.durum, ZarfDurumu.kabulEdildi);
    final kalan = await depo.zarfBul(_id(2));
    expect(kalan!.durum, ZarfDurumu.pending);
    expect(kalan.denemeSayisi, 1);
  });

  test(
    'tekrarDenenenKomutId roundtrip + tekrarBul yerine-geceni doner',
    () async {
      await depo.ekle(_zarf(_id(1), BigInt.from(1)));
      await depo.reddet(_id(1), kod: 'KURAL');
      await depo.ekle(
        _zarf(_id(2), BigInt.from(2), tekrarDenenenKomutId: _id(1)),
      );
      final bulunan = await depo.tekrarBul(_id(1));
      expect(bulunan!.komutId, _id(2));
      expect(bulunan.tekrarDenenenKomutId, _id(1));
      expect(await depo.tekrarBul(_id(9)), isNull);
    },
  );

  test('ikinci tekrar denemesi TEKRAR_DEDUPE ile atomik reddedilir', () async {
    await depo.ekle(_zarf(_id(1), BigInt.from(1)));
    await depo.reddet(_id(1), kod: 'KURAL');
    await depo.ekle(
      _zarf(_id(2), BigInt.from(2), tekrarDenenenKomutId: _id(1)),
    );
    await expectLater(
      depo.ekle(_zarf(_id(3), BigInt.from(3), tekrarDenenenKomutId: _id(1))),
      throwsA(isA<OutboxTekrarCakismasi>()),
    );
    // Retry'in kendi tekrari ayri zincir — (2)'nin tekrari serbest.
    await depo.ekle(
      _zarf(_id(3), BigInt.from(3), tekrarDenenenKomutId: _id(2)),
    );
  });

  test(
    'v3 -> v5 migration: eski zarflar korunur, tekrar kolonu + unique eklenir',
    () async {
      final dizin = await Directory.systemTemp.createTemp('tbp161m_');
      final dosya = File('${dizin.path}/mig.db');
      try {
        final ham = sqlite3.open(dosya.path);
        ham.execute('''
        CREATE TABLE yerel_projeksiyonlar (
          anahtar TEXT NOT NULL PRIMARY KEY,
          kaynak TEXT NOT NULL,
          veri_json TEXT NOT NULL,
          son_guncelleme INTEGER NULL,
          kaynak_revizyon INTEGER NOT NULL,
          bekleyen_yerel_etki INTEGER NOT NULL DEFAULT 0
        );
        CREATE TABLE sync_durum (
          tenant_id TEXT NOT NULL,
          cihaz_id TEXT NOT NULL,
          son_islenen_sira INTEGER NOT NULL DEFAULT 0,
          son_sync_zamani INTEGER NULL,
          PRIMARY KEY (tenant_id, cihaz_id)
        );
        CREATE TABLE outbox_zarflari (
          komut_id TEXT NOT NULL PRIMARY KEY,
          idempotency_key TEXT NOT NULL,
          tenant_beyani TEXT NOT NULL,
          actor_kullanici_id TEXT NOT NULL,
          cihaz_id TEXT NOT NULL,
          cihaz_sirasi INTEGER NOT NULL,
          komut_tipi TEXT NOT NULL,
          payload_json TEXT NOT NULL,
          olusturma_zamani_client INTEGER NOT NULL,
          onceki_komut_id TEXT NULL,
          zarf_revizyonu INTEGER NOT NULL,
          durum TEXT NOT NULL,
          deneme_sayisi INTEGER NOT NULL DEFAULT 0,
          son_deneme_zamani INTEGER NULL,
          terminal_kod TEXT NULL,
          terminal_mesaj TEXT NULL,
          discard_zamani INTEGER NULL,
          kayit_zamani INTEGER NOT NULL,
          UNIQUE (tenant_beyani, cihaz_id, cihaz_sirasi),
          CHECK (durum IN ('Pending','Gonderiliyor','KabulEdildi','Rejected','Conflicted'))
        );
        INSERT INTO outbox_zarflari
          (komut_id, idempotency_key, tenant_beyani, actor_kullanici_id,
           cihaz_id, cihaz_sirasi, komut_tipi, payload_json,
           olusturma_zamani_client, zarf_revizyonu, durum, kayit_zamani)
          VALUES ('${_id(1)}', 'idem-1', '$_tenant', '$_kullanici',
                  '$_cihaz', 7, 'satis-tamamla', '{}', 0, 1, 'Rejected', 0);
        PRAGMA user_version = 3;
      ''');
        ham.close();

        final db2 = TupYerelVeritabani(NativeDatabase(dosya));
        final depo2 = DriftOutboxDeposu(db2);
        final eski = await depo2.zarfBul(_id(1));
        expect(eski!.durum, ZarfDurumu.rejected);
        expect(eski.tekrarDenenenKomutId, isNull);
        // Yeni kolonla yazim/tekrar zinciri calisir.
        await depo2.ekle(
          _zarf(_id(2), BigInt.from(8), tekrarDenenenKomutId: _id(1)),
        );
        expect((await depo2.tekrarBul(_id(1)))!.komutId, _id(2));
        // Migrated unique: ikinci yerine-gecen reddedilir.
        await expectLater(
          depo2.ekle(
            _zarf(_id(3), BigInt.from(9), tekrarDenenenKomutId: _id(1)),
          ),
          throwsA(isA<OutboxTekrarCakismasi>()),
        );
        await db2.close();
      } finally {
        await _dizinTemizle(dizin);
      }
    },
  );
}

class _TestGonderici implements SyncGonderici {
  _TestGonderici(this.sonuclar);
  final List<SyncSonuc> sonuclar;
  @override
  Future<SyncSonuc> gonder(OutboxZarf zarf) async => sonuclar.removeAt(0);
}

class _Cevrimici implements BaglantiKontrolu {
  const _Cevrimici();
  @override
  Future<bool> cevrimiciMi() async => true;
}
