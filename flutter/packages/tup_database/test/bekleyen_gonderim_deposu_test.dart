import 'dart:io';

import 'package:drift/native.dart';
import 'package:sqlite3/sqlite3.dart';
import 'package:test/test.dart';
import 'package:tup_database/tup_database.dart';

const _ali = '11111111-1111-4111-8111-111111111111';
const _veli = '22222222-2222-4222-8222-222222222222';

/// TBP-162: sonucu bilinmeyen satis, uygulama kapansa da ayni anahtar ve
/// govdeyle yeniden gonderilebilmelidir.
void main() {
  late TupYerelVeritabani db;
  late BekleyenGonderimDeposu depo;

  setUp(() {
    db = TupYerelVeritabani(NativeDatabase.memory());
    depo = BekleyenGonderimDeposu(db);
  });
  tearDown(() => db.close());

  Future<BekleyenGonderim> ac(
    String kullaniciId,
    String anahtar, [
    String govde = '{}',
  ]) => depo.ac(
    kullaniciId: kullaniciId,
    idempotencyKey: anahtar,
    istekJson: govde,
  );

  test(
    'uygulama kapanip acilinca kayit ayni anahtar ve govdeyle durur',
    () async {
      final dizin = await Directory.systemTemp.createTemp('tbp162_');
      addTearDown(() => dizin.delete(recursive: true));
      final dosya = File('${dizin.path}/alt/yerel.db');

      final ilk = TupYerelVeritabani.dosyada(dosya);
      await BekleyenGonderimDeposu(ilk).ac(
        kullaniciId: _ali,
        idempotencyKey: 'anahtar-1',
        istekJson: '{"taslak":false,"not":"çöğüş"}',
      );
      await ilk.close();

      final ikinci = TupYerelVeritabani.dosyada(dosya);
      final kayit = await BekleyenGonderimDeposu(ikinci).acikKayit(_ali);
      await ikinci.close();
      expect(kayit?.idempotencyKey, 'anahtar-1');
      expect(kayit?.istekJson, '{"taslak":false,"not":"çöğüş"}');
    },
  );

  test('yazilan kayit geri doner', () async {
    final yazilan = await ac(_ali, 'anahtar-1', '{"a":1}');
    expect(await depo.acikKayit(_ali), yazilan);
  });

  test('sonuclanan kayit silinir', () async {
    await ac(_ali, 'anahtar-1');
    await depo.sil('anahtar-1');
    expect(await depo.acikKayit(_ali), isNull);
    expect(await db.select(db.bekleyenGonderimler).get(), isEmpty);
  });

  test('kapatilan kayit acik sayilmaz ama satiri korunur', () async {
    await ac(_ali, 'anahtar-1', '{"taslak":true}');
    await depo.kapat('anahtar-1');

    expect(await depo.acikKayit(_ali), isNull);
    final satir = await db.select(db.bekleyenGonderimler).getSingle();
    expect(satir.istekJson, '{"taslak":true}');
    expect(satir.kapatmaZamani, isNotNull);
  });

  test('kullanicinin acik kaydi varken ikincisi yazilamaz', () async {
    await ac(_ali, 'anahtar-1');
    await expectLater(ac(_ali, 'anahtar-2'), throwsA(anything));
    expect((await depo.acikKayit(_ali))?.idempotencyKey, 'anahtar-1');

    await depo.kapat('anahtar-1');
    await ac(_ali, 'anahtar-2');
    expect((await depo.acikKayit(_ali))?.idempotencyKey, 'anahtar-2');
  });

  test(
    'baska kullanicinin kaydi gosterilmez, yalniz varligi bilinir',
    () async {
      await ac(_ali, 'anahtar-1');
      expect(await depo.acikKayit(_veli), isNull);
      expect(await depo.baskasininAcikKaydiVar(_veli), isTrue);
      expect(await depo.baskasininAcikKaydiVar(_ali), isFalse);

      await depo.kapat('anahtar-1');
      expect(await depo.baskasininAcikKaydiVar(_veli), isFalse);
    },
  );

  test('v5 -> v6 migration: eski veri korunur, tek acik kayit kurali '
      'gecerlidir', () async {
    final dizin = await Directory.systemTemp.createTemp('tbp162m_');
    addTearDown(() => dizin.delete(recursive: true));
    final dosya = File('${dizin.path}/mig.db');
    final guncel = TupYerelVeritabani(NativeDatabase(dosya));
    await guncel.customSelect('SELECT 1').get();
    await guncel.close();
    // v5 dosyasi: yeni tablo ve index yok, eski veri var.
    final ham = sqlite3.open(dosya.path);
    ham.execute('''
      DROP TABLE bekleyen_gonderimler;
      INSERT INTO sync_durum (tenant_id, cihaz_id, son_islenen_sira)
        VALUES ('t1', 'c1', 42);
      PRAGMA user_version = 5;
    ''');
    ham.close();

    final yeni = TupYerelVeritabani(NativeDatabase(dosya));
    addTearDown(yeni.close);
    final yeniDepo = BekleyenGonderimDeposu(yeni);
    expect(
      (await yeni.select(yeni.syncDurum).getSingle()).sonIslenenSira,
      BigInt.from(42),
    );
    await yeniDepo.ac(kullaniciId: _ali, idempotencyKey: 'a', istekJson: '{}');
    await expectLater(
      yeniDepo.ac(kullaniciId: _ali, idempotencyKey: 'b', istekJson: '{}'),
      throwsA(anything),
    );
  });

  // Surec, sema kurulduktan sonra ve surum yazilmadan kapanabilir; dosya
  // acilamazsa satis ekrani da acilmaz.
  for (final surum in [0, 5]) {
    test('surumu $surum kalmis tam sema yeniden acilir', () async {
      final dizin = await Directory.systemTemp.createTemp('tbp162y_');
      addTearDown(() => dizin.delete(recursive: true));
      final dosya = File('${dizin.path}/yarim.db');
      final ilk = TupYerelVeritabani(NativeDatabase(dosya));
      await BekleyenGonderimDeposu(
        ilk,
      ).ac(kullaniciId: _ali, idempotencyKey: 'a', istekJson: '{}');
      await ilk.close();
      sqlite3.open(dosya.path)
        ..execute('PRAGMA user_version = $surum')
        ..close();

      final yeni = TupYerelVeritabani(NativeDatabase(dosya));
      addTearDown(yeni.close);
      final kayit = await BekleyenGonderimDeposu(yeni).acikKayit(_ali);
      expect(kayit?.idempotencyKey, 'a');
    });
  }
}
