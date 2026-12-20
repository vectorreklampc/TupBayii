import 'package:drift/drift.dart' hide isNull, isNotNull;
import 'package:drift/native.dart';
import 'package:test/test.dart';
import 'package:tup_database/tup_database.dart';

void main() {
  late TupYerelVeritabani db;

  setUp(() {
    db = TupYerelVeritabani(NativeDatabase.memory());
  });

  tearDown(() async {
    await db.close();
  });

  test('schemaVersion 5 ve tablolar olusur', () async {
    expect(db.schemaVersion, 5);
    final tablolar = await db
        .customSelect(
          "SELECT name FROM sqlite_master WHERE type='table' ORDER BY name",
        )
        .get();
    final adlar = tablolar.map((r) => r.read<String>('name')).toList();
    expect(adlar, containsAll(<String>['yerel_projeksiyonlar', 'sync_durum']));
  });

  test(
    'projeksiyon yaz-oku; metadata alanlari dolu, sonGuncelleme null',
    () async {
      await db
          .into(db.yerelProjeksiyonlar)
          .insert(
            YerelProjeksiyonlarCompanion(
              anahtar: Value('musteri:abc'),
              kaynak: Value('musteri'),
              veriJson: Value('{"ad":"Acme"}'),
              sonGuncelleme: Value.absent(),
              kaynakRevizyon: Value(BigInt.from(7)),
            ),
          );
      final satir = await (db.select(
        db.yerelProjeksiyonlar,
      )..where((t) => t.anahtar.equals('musteri:abc'))).getSingle();
      expect(satir.kaynak, 'musteri');
      expect(satir.veriJson, '{"ad":"Acme"}');
      expect(satir.sonGuncelleme, isNull);
      expect(satir.kaynakRevizyon, BigInt.from(7));
    },
  );

  test('refresh revizyonu yukseltir ve sonGuncelleme yazar', () async {
    await db
        .into(db.yerelProjeksiyonlar)
        .insert(
          YerelProjeksiyonlarCompanion(
            anahtar: Value('gorev:liste'),
            kaynak: Value('gorev'),
            veriJson: Value('[]'),
            kaynakRevizyon: Value(BigInt.one),
          ),
        );
    final simdi = DateTime.utc(2026, 12, 20, 10);
    await (db.update(
      db.yerelProjeksiyonlar,
    )..where((t) => t.anahtar.equals('gorev:liste'))).write(
      YerelProjeksiyonlarCompanion(
        veriJson: const Value('[{"id":1}]'),
        sonGuncelleme: Value(simdi),
        kaynakRevizyon: Value(BigInt.from(2)),
      ),
    );
    final satir = await (db.select(
      db.yerelProjeksiyonlar,
    )..where((t) => t.anahtar.equals('gorev:liste'))).getSingle();
    expect(satir.kaynakRevizyon, BigInt.from(2));
    expect(satir.sonGuncelleme?.toUtc(), simdi);
    expect(satir.veriJson, '[{"id":1}]');
  });

  test(
    'sync durumu (tenant, cihaz) kapsamli; sira tenant bazinda ayrilir',
    () async {
      await db
          .into(db.syncDurum)
          .insert(
            const SyncDurumCompanion(
              tenantId: Value('tenant-a'),
              cihazId: Value('cihaz-1'),
            ),
          );
      var durum =
          await (db.select(db.syncDurum)..where(
                (t) =>
                    t.tenantId.equals('tenant-a') & t.cihazId.equals('cihaz-1'),
              ))
              .getSingle();
      expect(durum.sonIslenenSira, BigInt.zero);
      expect(durum.sonSyncZamani, isNull);

      final simdi = DateTime.utc(2026, 12, 20, 12);
      await (db.update(db.syncDurum)..where(
            (t) => t.tenantId.equals('tenant-a') & t.cihazId.equals('cihaz-1'),
          ))
          .write(
            SyncDurumCompanion(
              sonIslenenSira: Value(BigInt.from(42)),
              sonSyncZamani: Value(simdi),
            ),
          );
      durum =
          await (db.select(db.syncDurum)..where(
                (t) =>
                    t.tenantId.equals('tenant-a') & t.cihazId.equals('cihaz-1'),
              ))
              .getSingle();
      expect(durum.sonIslenenSira, BigInt.from(42));
      expect(durum.sonSyncZamani?.toUtc(), simdi);
    },
  );

  test('baska tenant ayri sira tutar; onceki tenant etkilenmez', () async {
    await db
        .into(db.syncDurum)
        .insert(
          SyncDurumCompanion(
            tenantId: const Value('tenant-a'),
            cihazId: const Value('cihaz-1'),
            sonIslenenSira: Value(BigInt.from(9)),
          ),
        );
    await db
        .into(db.syncDurum)
        .insert(
          const SyncDurumCompanion(
            tenantId: Value('tenant-b'),
            cihazId: Value('cihaz-1'),
          ),
        );
    final b =
        await (db.select(db.syncDurum)..where(
              (t) =>
                  t.tenantId.equals('tenant-b') & t.cihazId.equals('cihaz-1'),
            ))
            .getSingle();
    expect(b.sonIslenenSira, BigInt.zero);
    final a =
        await (db.select(db.syncDurum)..where(
              (t) =>
                  t.tenantId.equals('tenant-a') & t.cihazId.equals('cihaz-1'),
            ))
            .getSingle();
    expect(a.sonIslenenSira, BigInt.from(9));
  });

  test('transaction geri alinabilir', () async {
    await expectLater(
      db.transaction(() async {
        await db
            .into(db.yerelProjeksiyonlar)
            .insert(
              YerelProjeksiyonlarCompanion(
                anahtar: Value('katalog:urunler'),
                kaynak: Value('katalog'),
                veriJson: Value('[]'),
                kaynakRevizyon: Value(BigInt.one),
              ),
            );
        throw StateError('iptal');
      }),
      throwsStateError,
    );
    final sayi = await db.select(db.yerelProjeksiyonlar).get();
    expect(sayi, isEmpty);
  });
}
