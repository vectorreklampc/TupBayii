import 'dart:io';

import 'package:drift/drift.dart' hide isNull;
import 'package:drift/native.dart';
import 'package:sqlite3/sqlite3.dart';
import 'package:test/test.dart';
import 'package:tup_database/tup_database.dart';
import 'package:tup_sync/tup_sync.dart';

final _simdi = DateTime.utc(2026, 12, 20, 12);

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
  driftRuntimeOptions.dontWarnAboutMultipleDatabases = true;

  late TupYerelVeritabani db;
  late DriftProjeksiyonDeposu depo;

  setUp(() {
    db = TupYerelVeritabani(NativeDatabase.memory());
    depo = DriftProjeksiyonDeposu(db);
  });

  tearDown(() async {
    await db.close();
  });

  test('ilk yenileme uygulanir; revizyon ve sonGuncelleme yazilir', () async {
    final karar = await depo.yenilemeUygula(
      anahtar: 'musteri:1',
      kaynak: 'musteri',
      veriJson: '{"ad":"Acme"}',
      kaynakRevizyon: BigInt.from(3),
      simdi: _simdi,
    );
    expect(karar, YenilemeKarari.uygulandi);
    final satir = (await depo.oku('musteri:1'))!;
    expect(satir.veriJson, '{"ad":"Acme"}');
    expect(satir.kaynakRevizyon, BigInt.from(3));
    expect(satir.sonGuncelleme?.toUtc(), _simdi);
    expect(satir.bekleyenYerelEtki, isFalse);
  });

  test('esit/eski revizyon atlanir — satir korunur', () async {
    await depo.yenilemeUygula(
      anahtar: 'katalog:urunler',
      kaynak: 'katalog',
      veriJson: '[]',
      kaynakRevizyon: BigInt.from(5),
      simdi: _simdi,
    );
    for (final rev in <BigInt>[BigInt.from(5), BigInt.from(4)]) {
      expect(
        await depo.yenilemeUygula(
          anahtar: 'katalog:urunler',
          kaynak: 'katalog',
          veriJson: '[{"eski":true}]',
          kaynakRevizyon: rev,
          simdi: _simdi.add(const Duration(hours: 1)),
        ),
        YenilemeKarari.eskiRevizyonAtlandi,
      );
    }
    final satir = (await depo.oku('katalog:urunler'))!;
    expect(satir.veriJson, '[]');
    expect(satir.sonGuncelleme?.toUtc(), _simdi);
  });

  test('yerel yazim flag set eder; authoritative alanlar korunur', () async {
    await depo.yenilemeUygula(
      anahtar: 'musteri:2',
      kaynak: 'musteri',
      veriJson: '{"ad":"Server"}',
      kaynakRevizyon: BigInt.from(10),
      simdi: _simdi,
    );
    await depo.yerelYazimUygula(
      anahtar: 'musteri:2',
      kaynak: 'musteri',
      veriJson: '{"ad":"Yerel"}',
    );
    final satir = (await depo.oku('musteri:2'))!;
    expect(satir.veriJson, '{"ad":"Yerel"}');
    expect(satir.bekleyenYerelEtki, isTrue);
    // Yerel yazim authoritative degildir: revizyon/zaman degismez.
    expect(satir.kaynakRevizyon, BigInt.from(10));
    expect(satir.sonGuncelleme?.toUtc(), _simdi);
  });

  test(
    'bekleyen yerel etki refreshi engeller; kaldirilinca uygulanir (§6)',
    () async {
      await depo.yenilemeUygula(
        anahtar: 'gorev:9',
        kaynak: 'gorev',
        veriJson: '{"durum":"acik"}',
        kaynakRevizyon: BigInt.from(1),
        simdi: _simdi,
      );
      await depo.yerelYazimUygula(
        anahtar: 'gorev:9',
        kaynak: 'gorev',
        veriJson: '{"durum":"yerel-tamam"}',
      );
      // Yeni server revizyonu bekleyen etkiyi ezemez.
      expect(
        await depo.yenilemeUygula(
          anahtar: 'gorev:9',
          kaynak: 'gorev',
          veriJson: '{"durum":"server-kapali"}',
          kaynakRevizyon: BigInt.from(2),
          simdi: _simdi.add(const Duration(minutes: 5)),
        ),
        YenilemeKarari.yerelEtkiBekliyorAtlandi,
      );
      expect((await depo.oku('gorev:9'))!.veriJson, '{"durum":"yerel-tamam"}');

      await depo.yerelEtkiKaldir('gorev:9');
      expect((await depo.oku('gorev:9'))!.bekleyenYerelEtki, isFalse);
      // Simdi ayni revizyon artik eski sayilir mi? Hayir — yerel etki
      // sirasinda kaynakRevizyon 1'de kaldi; 2 hala yeni.
      expect(
        await depo.yenilemeUygula(
          anahtar: 'gorev:9',
          kaynak: 'gorev',
          veriJson: '{"durum":"server-kapali"}',
          kaynakRevizyon: BigInt.from(2),
          simdi: _simdi.add(const Duration(minutes: 10)),
        ),
        YenilemeKarari.uygulandi,
      );
      expect(
        (await depo.oku('gorev:9'))!.veriJson,
        '{"durum":"server-kapali"}',
      );
    },
  );

  test('yerelYazimUygula yeni satir acar — hicYenilenmedi stale', () async {
    await depo.yerelYazimUygula(
      anahtar: 'musteri:yeni',
      kaynak: 'musteri',
      veriJson: '{"ad":"Taslak"}',
    );
    final satir = (await depo.oku('musteri:yeni'))!;
    expect(satir.sonGuncelleme, isNull);
    expect(satir.bekleyenYerelEtki, isTrue);
    const politika = TazelikPolitikasi({'musteri': Duration(hours: 1)});
    expect(
      politika.degerlendir(
        kaynak: satir.kaynak,
        sonGuncelleme: satir.sonGuncelleme,
        bekleyenYerelEtki: satir.bekleyenYerelEtki,
        simdi: _simdi,
      ),
      TazelikDurumu.yerelYazimBekliyor,
    );
  });

  test(
    'eszamanli iki refresh: dusuk revizyon yuksegi ezemez (tx atomikligi)',
    () async {
      await depo.yenilemeUygula(
        anahtar: 'katalog:u',
        kaynak: 'katalog',
        veriJson: '{"r":1}',
        kaynakRevizyon: BigInt.one,
        simdi: _simdi,
      );
      // Iki refresh eszamanli: hangi tx once kilitlenirse kilitlensin
      // final kaynakRevizyon max olmalidir.
      await Future.wait([
        depo.yenilemeUygula(
          anahtar: 'katalog:u',
          kaynak: 'katalog',
          veriJson: '{"r":3}',
          kaynakRevizyon: BigInt.from(3),
          simdi: _simdi,
        ),
        depo.yenilemeUygula(
          anahtar: 'katalog:u',
          kaynak: 'katalog',
          veriJson: '{"r":2}',
          kaynakRevizyon: BigInt.from(2),
          simdi: _simdi,
        ),
      ]);
      final satir = (await depo.oku('katalog:u'))!;
      expect(satir.kaynakRevizyon, BigInt.from(3));
      expect(satir.veriJson, '{"r":3}');
    },
  );

  test(
    'eszamanli refresh + yerel yazim: flag korunur, govde yerel kalir',
    () async {
      await depo.yenilemeUygula(
        anahtar: 'musteri:r',
        kaynak: 'musteri',
        veriJson: '{"a":0}',
        kaynakRevizyon: BigInt.one,
        simdi: _simdi,
      );
      // Hangi sira calisirsa calissin: refresh bayrakli satiri ezemez
      // (once flag -> skip) veya yerel yazim en son yazar (flag=true,
      // govde=yerel). Iki sirada da sonuc ayni.
      await Future.wait([
        depo.yenilemeUygula(
          anahtar: 'musteri:r',
          kaynak: 'musteri',
          veriJson: '{"a":99}',
          kaynakRevizyon: BigInt.from(2),
          simdi: _simdi,
        ),
        depo.yerelYazimUygula(
          anahtar: 'musteri:r',
          kaynak: 'musteri',
          veriJson: '{"a":"yerel"}',
        ),
      ]);
      final satir = (await depo.oku('musteri:r'))!;
      expect(satir.bekleyenYerelEtki, isTrue);
      expect(satir.veriJson, '{"a":"yerel"}');
    },
  );

  test('yerelEtkiKaldir yoksa kararli hata', () {
    expect(
      () => depo.yerelEtkiKaldir('musteri:yok'),
      throwsA(
        isA<ProjeksiyonBulunamadiHatasi>().having(
          (e) => e.kod,
          'kod',
          'PROJEKSIYON_BULUNAMADI',
        ),
      ),
    );
  });

  test('kapat-ac dayaniklilik: flag ve revizyon korunur', () async {
    final dizin = await Directory.systemTemp.createTemp('tbp159_');
    final dosya = File('${dizin.path}/proj.db');
    try {
      final db1 = TupYerelVeritabani(NativeDatabase(dosya));
      final depo1 = DriftProjeksiyonDeposu(db1);
      await depo1.yenilemeUygula(
        anahtar: 'musteri:7',
        kaynak: 'musteri',
        veriJson: '{"a":1}',
        kaynakRevizyon: BigInt.from(8),
        simdi: _simdi,
      );
      await depo1.yerelYazimUygula(
        anahtar: 'musteri:7',
        kaynak: 'musteri',
        veriJson: '{"a":2}',
      );
      await db1.close();

      final db2 = TupYerelVeritabani(NativeDatabase(dosya));
      final depo2 = DriftProjeksiyonDeposu(db2);
      final satir = (await depo2.oku('musteri:7'))!;
      expect(satir.bekleyenYerelEtki, isTrue);
      expect(satir.veriJson, '{"a":2}');
      expect(satir.kaynakRevizyon, BigInt.from(8));
      // Kapanis sonrasi da refresh engellenir.
      expect(
        await depo2.yenilemeUygula(
          anahtar: 'musteri:7',
          kaynak: 'musteri',
          veriJson: '{"a":99}',
          kaynakRevizyon: BigInt.from(9),
          simdi: _simdi,
        ),
        YenilemeKarari.yerelEtkiBekliyorAtlandi,
      );
      await db2.close();
    } finally {
      await _dizinTemizle(dizin);
    }
  });

  test(
    'v2 -> v3 migration: bekleyen_yerel_etki default false eklenir',
    () async {
      final dizin = await Directory.systemTemp.createTemp('tbp159m_');
      final dosya = File('${dizin.path}/mig.db');
      try {
        // v2 semasini ham sqlite ile kur (bayrak kolonusuz).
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
          durum TEXT NOT NULL CHECK (
            durum IN ('Pending','Gonderiliyor','KabulEdildi','Rejected','Conflicted')
          ),
          deneme_sayisi INTEGER NOT NULL DEFAULT 0,
          son_deneme_zamani INTEGER NULL,
          terminal_kod TEXT NULL,
          terminal_mesaj TEXT NULL,
          discard_zamani INTEGER NULL,
          kayit_zamani INTEGER NOT NULL,
          UNIQUE (tenant_beyani, cihaz_id, cihaz_sirasi)
        );
        INSERT INTO yerel_projeksiyonlar
          (anahtar, kaynak, veri_json, kaynak_revizyon)
          VALUES ('katalog:u', 'katalog', '{"v":1}', 12);
        PRAGMA user_version = 2;
      ''');
        ham.close();

        final db2 = TupYerelVeritabani(NativeDatabase(dosya));
        final satir = await (db2.select(db2.yerelProjeksiyonlar)).getSingle();
        expect(satir.kaynakRevizyon, BigInt.from(12));
        expect(satir.bekleyenYerelEtki, isFalse);
        await db2.close();
      } finally {
        await _dizinTemizle(dizin);
      }
    },
  );
}
