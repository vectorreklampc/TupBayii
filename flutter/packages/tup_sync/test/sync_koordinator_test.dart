import 'dart:async';

import 'package:test/test.dart';
import 'package:tup_sync/tup_sync.dart';

const _tenant = '11111111-2222-3333-4444-555555555555';
const _cihaz = 'aaaaaaaa-bbbb-4ccc-8ddd-eeeeeeeeeeee';
const _kullanici = '12345678-9abc-4ef0-9234-56789abcdef0';

String _id(int n) => '00000000-0000-7000-8000-${n.toString().padLeft(12, '0')}';

OutboxZarf _zarf(
  int n, {
  int denemeSayisi = 0,
  DateTime? sonDenemeZamani,
  String? oncekiKomutId,
  String? tekrarDenenenKomutId,
}) => OutboxZarf(
  komutId: _id(n),
  idempotencyKey: 'idem-$n',
  tenantBeyani: _tenant,
  actorKullaniciId: _kullanici,
  cihazId: _cihaz,
  cihazSirasi: BigInt.from(n),
  komutTipi: 'satis-tamamla',
  payloadJson: '{}',
  olusturmaZamaniClient: DateTime.utc(2026, 12, 20),
  zarfRevizyonu: 1,
  durum: ZarfDurumu.pending,
  oncekiKomutId: oncekiKomutId,
  tekrarDenenenKomutId: tekrarDenenenKomutId,
  denemeSayisi: denemeSayisi,
  sonDenemeZamani: sonDenemeZamani,
);

/// In-memory OutboxDeposu — portun state-machine semantigini takir eder.
class _BellekDepo implements OutboxDeposu {
  final Map<String, OutboxZarf> _zarflar = {};
  int staleCagri = 0;

  void _koy(OutboxZarf z, ZarfDurumu hedef, {DateTime? deneme}) {
    _zarflar[z.komutId] = z.kopya(
      durum: hedef,
      denemeSayisi: z.denemeSayisi,
      sonDenemeZamani: deneme ?? z.sonDenemeZamani,
      terminalKod: z.terminalKod,
      terminalMesaj: z.terminalMesaj,
    );
  }

  @override
  Future<void> ekle(OutboxZarf zarf) async => _zarflar[zarf.komutId] = zarf;

  @override
  Future<OutboxZarf?> zarfBul(String komutId) async => _zarflar[komutId];

  @override
  Future<OutboxZarf?> tekrarBul(String komutId) async {
    OutboxZarf? bulunan;
    for (final z in _zarflar.values) {
      if (z.tekrarDenenenKomutId == komutId &&
          (bulunan == null || z.cihazSirasi > bulunan.cihazSirasi)) {
        bulunan = z;
      }
    }
    return bulunan;
  }

  @override
  Future<OutboxZarf?> siraIleZarfBul({
    required String tenantId,
    required String cihazId,
    required BigInt cihazSirasi,
  }) async {
    for (final z in _zarflar.values) {
      if (z.tenantBeyani == tenantId &&
          z.cihazId == cihazId &&
          z.cihazSirasi == cihazSirasi) {
        return z;
      }
    }
    return null;
  }

  @override
  Future<BigInt> sonrakiCihazSirasi({
    required String tenantId,
    required String cihazId,
  }) async => BigInt.one;

  @override
  Future<List<OutboxZarf>> gonderimKuyrugu({
    required String tenantId,
    required String cihazId,
  }) async =>
      _zarflar.values
          .where(
            (z) =>
                z.tenantBeyani == tenantId &&
                z.cihazId == cihazId &&
                z.durum == ZarfDurumu.pending &&
                z.discardZamani == null,
          )
          .toList()
        ..sort((a, b) => a.cihazSirasi.compareTo(b.cihazSirasi));

  @override
  Future<int> bekleyenSayisi({
    required String tenantId,
    required String cihazId,
  }) async =>
      (await gonderimKuyrugu(tenantId: tenantId, cihazId: cihazId)).length;

  @override
  Future<List<OutboxZarf>> aksiyonBekleyenler({
    required String tenantId,
    required String cihazId,
  }) async => [];

  @override
  Future<void> gonderiliyorIsaretle(String komutId) async =>
      _koy(_zarflar[komutId]!, ZarfDurumu.gonderiliyor);

  @override
  Future<void> kabulEdildiIsaretle(String komutId) async =>
      _koy(_zarflar[komutId]!, ZarfDurumu.kabulEdildi);

  @override
  Future<void> reddet(
    String komutId, {
    required String kod,
    String? mesaj,
  }) async {
    final z = _zarflar[komutId]!;
    _zarflar[komutId] = z.kopya(
      durum: ZarfDurumu.rejected,
      terminalKod: kod,
      terminalMesaj: mesaj,
    );
    // Cascade — port semantigini takir eder.
    for (final b in _zarflar.values.where(
      (z) =>
          z.oncekiKomutId == komutId &&
          (z.durum == ZarfDurumu.pending || z.durum == ZarfDurumu.gonderiliyor),
    )) {
      await reddet(b.komutId, kod: 'BAGIMLI_REDDEDILDI', mesaj: komutId);
    }
  }

  @override
  Future<void> conflictIsaretle(
    String komutId, {
    required String kod,
    String? mesaj,
  }) async {
    final z = _zarflar[komutId]!;
    _zarflar[komutId] = z.kopya(
      durum: ZarfDurumu.conflicted,
      terminalKod: kod,
      terminalMesaj: mesaj,
    );
  }

  @override
  Future<void> lisansBeklet(String komutId) async {
    final z = _zarflar[komutId]!;
    _zarflar[komutId] = z.kopya(durum: ZarfDurumu.pending);
  }

  @override
  Future<void> denemeBasarisiz(String komutId) async {
    final z = _zarflar[komutId]!;
    _zarflar[komutId] = OutboxZarf(
      komutId: z.komutId,
      idempotencyKey: z.idempotencyKey,
      tenantBeyani: z.tenantBeyani,
      actorKullaniciId: z.actorKullaniciId,
      cihazId: z.cihazId,
      cihazSirasi: z.cihazSirasi,
      komutTipi: z.komutTipi,
      payloadJson: z.payloadJson,
      olusturmaZamaniClient: z.olusturmaZamaniClient,
      zarfRevizyonu: z.zarfRevizyonu,
      durum: ZarfDurumu.pending,
      oncekiKomutId: z.oncekiKomutId,
      denemeSayisi: z.denemeSayisi + 1,
      sonDenemeZamani: DateTime(2026, 12, 20, 12),
    );
  }

  @override
  Future<void> discard(String komutId) async {}

  @override
  Future<int> staleGonderimleriSifirla({
    required String tenantId,
    required String cihazId,
    required Duration esik,
  }) async {
    staleCagri++;
    var sayi = 0;
    for (final z in _zarflar.values.toList()) {
      if (z.durum == ZarfDurumu.gonderiliyor && z.discardZamani == null) {
        _koy(z, ZarfDurumu.pending);
        sayi++;
      }
    }
    return sayi;
  }
}

class _SiraGonderici implements SyncGonderici {
  _SiraGonderici(this.sonuclar);
  final List<SyncSonuc> sonuclar;
  final List<String> gonderilen = [];

  @override
  Future<SyncSonuc> gonder(OutboxZarf zarf) async {
    gonderilen.add(zarf.komutId);
    return sonuclar.removeAt(0);
  }
}

/// Gonderimi disaridan kilitlenebilir — reentrancy testi icin.
class _BlokeGonderici implements SyncGonderici {
  _BlokeGonderici(this.kapi);
  final Completer<SyncSonuc> kapi;
  @override
  Future<SyncSonuc> gonder(OutboxZarf zarf) => kapi.future;
}

class _Baglanti implements BaglantiKontrolu {
  _Baglanti(this.cevrimici);
  bool cevrimici;
  @override
  Future<bool> cevrimiciMi() async => cevrimici;
}

void main() {
  late _BellekDepo depo;
  late _SiraGonderici gonderici;
  late _Baglanti baglanti;
  late SyncKoordinator koor;

  var saat = DateTime(2026, 12, 20, 12);

  SyncKoordinator kur() => SyncKoordinator(
    depo: depo,
    gonderici: gonderici,
    baglanti: baglanti,
    simdi: () => saat,
  );

  setUp(() {
    depo = _BellekDepo();
    gonderici = _SiraGonderici([]);
    baglanti = _Baglanti(true);
    koor = kur();
  });

  test('cevrimdisi: hicbir gonderim denenmez, durum cevrimdisi', () async {
    baglanti.cevrimici = false;
    await depo.ekle(_zarf(1));
    final rapor = await koor.senkronize(tenantId: _tenant, cihazId: _cihaz);
    expect(rapor.durum, SyncDurumu.cevrimdisi);
    expect(gonderici.gonderilen, isEmpty);
    expect((await depo.zarfBul(_id(1)))!.durum, ZarfDurumu.pending);
  });

  test('kabul akisi: zarf terminal olur, rapor tamamlandi', () async {
    await depo.ekle(_zarf(1));
    await depo.ekle(_zarf(2));
    gonderici.sonuclar.addAll([const SyncKabul(), const SyncKabul()]);
    final rapor = await koor.senkronize(tenantId: _tenant, cihazId: _cihaz);
    expect(rapor.durum, SyncDurumu.tamamlandi);
    expect(rapor.kabulEdildi, 2);
    expect(gonderici.gonderilen, [_id(1), _id(2)]);
    expect((await depo.zarfBul(_id(1)))!.durum, ZarfDurumu.kabulEdildi);
  });

  test('gonderim sirasi cihazSirasi sirali degil kuyruk sirali', () async {
    await depo.ekle(_zarf(2));
    await depo.ekle(_zarf(1));
    gonderici.sonuclar.addAll([const SyncKabul(), const SyncKabul()]);
    await koor.senkronize(tenantId: _tenant, cihazId: _cihaz);
    expect(gonderici.gonderilen, [_id(1), _id(2)]);
  });

  test('ret: terminal kod yazar, basarisiz sync basarili sayilmaz', () async {
    await depo.ekle(_zarf(1));
    gonderici.sonuclar.add(const SyncRet('YETKI', mesaj: 'revoke'));
    final rapor = await koor.senkronize(tenantId: _tenant, cihazId: _cihaz);
    expect(rapor.reddedildi, 1);
    expect((await depo.zarfBul(_id(1)))!.terminalKod, 'YETKI');
    // Terminal ret is birakmaz — rapor tamamlandi (gecici/backoff yok).
    expect(rapor.durum, SyncDurumu.tamamlandi);
  });

  test('conflict sonucu zarf Conflicted olur', () async {
    await depo.ekle(_zarf(1));
    gonderici.sonuclar.add(const SyncConflict('FIYAT_UYUMSUZ'));
    final rapor = await koor.senkronize(tenantId: _tenant, cihazId: _cihaz);
    expect(rapor.conflicted, 1);
    expect((await depo.zarfBul(_id(1)))!.durum, ZarfDurumu.conflicted);
  });

  test('gecici hata: Pending\'e doner, rapor kismi', () async {
    await depo.ekle(_zarf(1));
    gonderici.sonuclar.add(const SyncGeciciHata('timeout'));
    final rapor = await koor.senkronize(tenantId: _tenant, cihazId: _cihaz);
    expect(rapor.durum, SyncDurumu.kismi);
    expect(rapor.geciciHata, 1);
    final zarf = await depo.zarfBul(_id(1));
    expect(zarf!.durum, ZarfDurumu.pending);
    expect(zarf.denemeSayisi, 1);
  });

  test('gonderici istisna firlatirsa gecici hata sayilir', () async {
    await depo.ekle(_zarf(1));
    gonderici.sonuclar.add(const SyncGeciciHata());
    final rapor = await koor.senkronize(tenantId: _tenant, cihazId: _cihaz);
    expect(rapor.geciciHata, 1);
    expect(rapor.durum, SyncDurumu.kismi);
  });

  test(
    'lisansBeklet: zarf pending kalir, butce harcanmaz, aktiflesince kabul',
    () async {
      await depo.ekle(_zarf(1));
      gonderici.sonuclar.add(const SyncLisansBeklet('LIC_SUSPENDED'));
      var rapor = await koor.senkronize(tenantId: _tenant, cihazId: _cihaz);
      expect(rapor.lisansBeklet, 1);
      expect(rapor.durum, SyncDurumu.kismi);
      var zarf = await depo.zarfBul(_id(1));
      expect(zarf!.durum, ZarfDurumu.pending);
      expect(zarf.denemeSayisi, 0);

      // Aski uzun surse de retry butcesi harcanmaz — kuyrukta kalir (§4).
      gonderici.sonuclar.add(const SyncLisansBeklet('LIC_SUSPENDED'));
      await koor.senkronize(tenantId: _tenant, cihazId: _cihaz);
      expect((await depo.zarfBul(_id(1)))!.denemeSayisi, 0);

      gonderici.sonuclar.add(const SyncKabul());
      rapor = await koor.senkronize(tenantId: _tenant, cihazId: _cihaz);
      expect(rapor.kabulEdildi, 1);
      expect((await depo.zarfBul(_id(1)))!.durum, ZarfDurumu.kabulEdildi);
    },
  );

  test('bounded retry: maksDeneme ustu zarf atlanir', () async {
    await depo.ekle(_zarf(1, denemeSayisi: 5));
    await depo.ekle(_zarf(2));
    gonderici.sonuclar.add(const SyncKabul());
    final rapor = await koor.senkronize(tenantId: _tenant, cihazId: _cihaz);
    expect(rapor.denemeSiniri, 1);
    expect(gonderici.gonderilen, [_id(2)]);
    expect(rapor.durum, SyncDurumu.kismi);
  });

  test('backoff: pencere dolmadan deneme yapilmaz', () async {
    // denemeSayisi=1, son deneme 5 sn once -> baz 2sn backoff doldu.
    await depo.ekle(
      _zarf(
        1,
        denemeSayisi: 1,
        sonDenemeZamani: saat.subtract(const Duration(seconds: 5)),
      ),
    );
    // denemeSayisi=2, son deneme 5 sn once -> 4sn backoff doldu.
    await depo.ekle(
      _zarf(
        2,
        denemeSayisi: 2,
        sonDenemeZamani: saat.subtract(const Duration(seconds: 5)),
      ),
    );
    // denemeSayisi=1, son deneme 1 sn once -> 2sn backoff dolmadi.
    await depo.ekle(
      _zarf(
        3,
        denemeSayisi: 1,
        sonDenemeZamani: saat.subtract(const Duration(seconds: 1)),
      ),
    );
    gonderici.sonuclar.addAll([const SyncKabul(), const SyncKabul()]);
    final rapor = await koor.senkronize(tenantId: _tenant, cihazId: _cihaz);
    expect(gonderici.gonderilen, [_id(1), _id(2)]);
    expect(rapor.backoffBekliyor, 1);
    expect(rapor.durum, SyncDurumu.kismi);
  });

  test(
    'bagimlilik: oncul gecici hata alirsa bagimli ayni turda gonderilmez',
    () async {
      await depo.ekle(_zarf(1));
      await depo.ekle(_zarf(2, oncekiKomutId: _id(1)));
      gonderici.sonuclar.add(const SyncGeciciHata());
      final rapor = await koor.senkronize(tenantId: _tenant, cihazId: _cihaz);
      expect(gonderici.gonderilen, [_id(1)]);
      expect(rapor.bagimliBekliyor, 1);
      expect(rapor.durum, SyncDurumu.kismi);
      expect((await depo.zarfBul(_id(2)))!.durum, ZarfDurumu.pending);
    },
  );

  test(
    'bagimlilik: oncul kabul edilirse bagimli ayni turda gonderilir',
    () async {
      await depo.ekle(_zarf(1));
      await depo.ekle(_zarf(2, oncekiKomutId: _id(1)));
      gonderici.sonuclar.addAll([const SyncKabul(), const SyncKabul()]);
      final rapor = await koor.senkronize(tenantId: _tenant, cihazId: _cihaz);
      expect(gonderici.gonderilen, [_id(1), _id(2)]);
      expect(rapor.durum, SyncDurumu.tamamlandi);
    },
  );

  test('bagimlilik: oncul reject edilirse bagimli cascade ile duser', () async {
    await depo.ekle(_zarf(1));
    await depo.ekle(_zarf(2, oncekiKomutId: _id(1)));
    gonderici.sonuclar.add(const SyncRet('KURAL'));
    final rapor = await koor.senkronize(tenantId: _tenant, cihazId: _cihaz);
    expect(gonderici.gonderilen, [_id(1)]);
    final bagimli = await depo.zarfBul(_id(2));
    expect(bagimli!.durum, ZarfDurumu.rejected);
    expect(bagimli.terminalKod, 'BAGIMLI_REDDEDILDI');
    expect(rapor.reddedildi, 1);
  });

  test(
    'retry zinciri: terminal onculun kabul edilen tekrari bagimliyi acar',
    () async {
      // Oncul (1) terminal Rejected; retry'i (3) Pending — once gonderilir.
      // Bagimli retry (4) eski oncul id'sine bagli; cozum 1 -> 3 -> kabul.
      await depo.ekle(_zarf(1).kopya(durum: ZarfDurumu.rejected));
      await depo.ekle(_zarf(3, tekrarDenenenKomutId: _id(1)));
      await depo.ekle(_zarf(4, oncekiKomutId: _id(1)));
      gonderici.sonuclar.addAll([const SyncKabul(), const SyncKabul()]);
      final rapor = await koor.senkronize(tenantId: _tenant, cihazId: _cihaz);
      expect(gonderici.gonderilen, [_id(3), _id(4)]);
      expect(rapor.durum, SyncDurumu.tamamlandi);
    },
  );

  test(
    'retry zinciri: terminal oncul yerine-gecensiz kalirsa bagimli bloklu',
    () async {
      await depo.ekle(_zarf(1).kopya(durum: ZarfDurumu.rejected));
      await depo.ekle(_zarf(4, oncekiKomutId: _id(1)));
      final rapor = await koor.senkronize(tenantId: _tenant, cihazId: _cihaz);
      expect(gonderici.gonderilen, isEmpty);
      expect(rapor.bagimliBekliyor, 1);
      expect(rapor.durum, SyncDurumu.kismi);
    },
  );

  test(
    'retry zinciri: iki halka (oncul retry + oncul-retry retry) cozulur',
    () async {
      // (1) terminal; (3) = retry of 1, terminal; (5) = retry of 3, Pending.
      // Bagimli (6) eski oncul (1)'e bagli — cozum 1 -> 3 -> 5.
      await depo.ekle(_zarf(1).kopya(durum: ZarfDurumu.rejected));
      await depo.ekle(
        _zarf(
          3,
          tekrarDenenenKomutId: _id(1),
        ).kopya(durum: ZarfDurumu.conflicted),
      );
      await depo.ekle(_zarf(5, tekrarDenenenKomutId: _id(3)));
      await depo.ekle(_zarf(6, oncekiKomutId: _id(1)));
      gonderici.sonuclar.addAll([const SyncKabul(), const SyncKabul()]);
      final rapor = await koor.senkronize(tenantId: _tenant, cihazId: _cihaz);
      expect(gonderici.gonderilen, [_id(5), _id(6)]);
      expect(rapor.durum, SyncDurumu.tamamlandi);
    },
  );

  test(
    'eszamanli ikinci cagri zatenCalisiyor doner — cift gonderim yok',
    () async {
      await depo.ekle(_zarf(1));
      final kapi = Completer<SyncSonuc>();
      final koorBloke = SyncKoordinator(
        depo: depo,
        gonderici: _BlokeGonderici(kapi),
        baglanti: baglanti,
        simdi: () => saat,
      );
      final ilk = koorBloke.senkronize(tenantId: _tenant, cihazId: _cihaz);
      // Ilk calisma gonderimde bloklu — ikinci cagri hemen donmeli.
      await Future<void>.delayed(Duration.zero);
      final ikinci = await koorBloke.senkronize(
        tenantId: _tenant,
        cihazId: _cihaz,
      );
      expect(ikinci.durum, SyncDurumu.zatenCalisiyor);
      kapi.complete(const SyncKabul());
      expect((await ilk).durum, SyncDurumu.tamamlandi);
    },
  );

  test(
    'kapanis kalintisi Gonderiliyor zarf stale reset ile yakalanir',
    () async {
      await depo.ekle(_zarf(1));
      await depo.gonderiliyorIsaretle(_id(1));
      await depo.ekle(_zarf(2));
      gonderici.sonuclar.addAll([const SyncKabul(), const SyncKabul()]);
      final rapor = await koor.senkronize(tenantId: _tenant, cihazId: _cihaz);
      expect(depo.staleCagri, 1);
      expect(rapor.staleSifirlandi, 1);
      expect(gonderici.gonderilen, [_id(1), _id(2)]);
      expect(rapor.durum, SyncDurumu.tamamlandi);
    },
  );

  // ---------- TBP-163: reconnect reconciliation (§5) ----------

  test(
    'reconnect: terminal zarfin eksik sirasi kalici bosluk — kayipSiralar',
    () async {
      // Cihaz offline'da 1 ve 2 uretmis; 1 reddedilmis (terminal),
      // 2 sonradan kabul — server eksikSiralar=[1] bildiriyor.
      await depo.ekle(_zarf(1).kopya(durum: ZarfDurumu.rejected));
      await depo.ekle(_zarf(2));
      gonderici.sonuclar.add(
        SyncKabul(sonIslenenSira: BigInt.two, eksikSiralar: [BigInt.one]),
      );
      final rapor = await koor.senkronize(tenantId: _tenant, cihazId: _cihaz);
      expect(rapor.durum, SyncDurumu.tamamlandi);
      expect(rapor.kayipSiralar, [BigInt.one]);
    },
  );

  test(
    'reconnect: yerelde hic olmayan eksik sira kalici bosluk — kayip',
    () async {
      // Baska bir kurulumda uretilmis sira; bu cihaz kaydinda yok.
      await depo.ekle(_zarf(3));
      gonderici.sonuclar.add(
        SyncKabul(
          sonIslenenSira: BigInt.from(3),
          eksikSiralar: [BigInt.one, BigInt.two],
        ),
      );
      final rapor = await koor.senkronize(tenantId: _tenant, cihazId: _cihaz);
      expect(rapor.kayipSiralar, [BigInt.one, BigInt.two]);
    },
  );

  test(
    'reconnect: discard edilmis terminal zarf de kalici bosluk sayilir',
    () async {
      await depo.ekle(
        _zarf(1).kopya(durum: ZarfDurumu.conflicted, discardZamani: saat),
      );
      await depo.ekle(_zarf(2));
      gonderici.sonuclar.add(
        SyncKabul(sonIslenenSira: BigInt.two, eksikSiralar: [BigInt.one]),
      );
      final rapor = await koor.senkronize(tenantId: _tenant, cihazId: _cihaz);
      expect(rapor.kayipSiralar, [BigInt.one]);
    },
  );

  test(
    'reconnect: pending eksik sira kayip degil — kuyruk yeniden gonderir',
    () async {
      // 1 bu turda gecici hata aldi (server hic gormedi), 2 kabul —
      // server eksikSiralar=[1] bildirir ama zarf Pending: kayip degil,
      // sonraki turda tekrar gonderilir.
      await depo.ekle(_zarf(1));
      await depo.ekle(_zarf(2));
      gonderici.sonuclar.addAll([
        const SyncGeciciHata('timeout'),
        SyncKabul(sonIslenenSira: BigInt.two, eksikSiralar: [BigInt.one]),
      ]);
      final rapor = await koor.senkronize(tenantId: _tenant, cihazId: _cihaz);
      expect(rapor.kayipSiralar, isEmpty);
      expect(rapor.durum, SyncDurumu.kismi);
      expect((await depo.zarfBul(_id(1)))!.durum, ZarfDurumu.pending);

      // Reconnect sonrasi ikinci tur: backoff penceresi dolmus,
      // 1 yeniden gonderilir, bosluk kapanir.
      saat = saat.add(const Duration(minutes: 1));
      gonderici.sonuclar.add(
        SyncKabul(sonIslenenSira: BigInt.two, eksikSiralar: const []),
      );
      final ikinci = await koor.senkronize(tenantId: _tenant, cihazId: _cihaz);
      expect(gonderici.gonderilen, [_id(1), _id(2), _id(1)]);
      expect(ikinci.durum, SyncDurumu.tamamlandi);
      expect(ikinci.kayipSiralar, isEmpty);
      expect((await depo.zarfBul(_id(1)))!.durum, ZarfDurumu.kabulEdildi);
    },
  );

  test('UstelBackoff ust sinirina kisitli', () {
    const b = UstelBackoff(
      baz: Duration(seconds: 2),
      ust: Duration(seconds: 10),
    );
    expect(b.bekleme(0), Duration.zero);
    expect(b.bekleme(1), const Duration(seconds: 2));
    expect(b.bekleme(2), const Duration(seconds: 4));
    expect(b.bekleme(3), const Duration(seconds: 8));
    expect(b.bekleme(4), const Duration(seconds: 10));
    expect(b.bekleme(99), const Duration(seconds: 10));
  });
}
