import 'zarf_durumu.dart';

/// Sozlesme §2 offline command envelope + outbox metadata'si — immutable
/// tasima tipi. Alan kumesi kapalidir; `komutTipi` kapali-kume dogrulamasi
/// TBP-156 envelope modelinde yapilir.
class OutboxZarf {
  const OutboxZarf({
    required this.komutId,
    required this.idempotencyKey,
    required this.tenantBeyani,
    required this.actorKullaniciId,
    required this.cihazId,
    required this.cihazSirasi,
    required this.komutTipi,
    required this.payloadJson,
    required this.olusturmaZamaniClient,
    required this.zarfRevizyonu,
    required this.durum,
    this.oncekiKomutId,
    this.denemeSayisi = 0,
    this.sonDenemeZamani,
    this.terminalKod,
    this.terminalMesaj,
    this.discardZamani,
    this.kayitZamani,
  });

  /// Zarf kimligi; dedupe dogal anahtari (uuidv7).
  final String komutId;

  /// Domain komutunun intent anahtari; retry yeni key uretmez.
  final String idempotencyKey;

  /// Client tenant beyani — routing authority degildir.
  final String tenantBeyani;

  /// Komutu ureten kullanici.
  final String actorKullaniciId;

  /// Kayitli cihaz beyani.
  final String cihazId;

  /// Cihaz basina monoton sira.
  final BigInt cihazSirasi;

  /// §3 matrisindeki komut tip adi.
  final String komutTipi;

  /// Domain komut govdesi (JSON).
  final String payloadJson;

  /// Bilgilendirme; siralama authority'si degildir.
  final DateTime olusturmaZamaniClient;

  /// Bagli oldugu zarf (§4 `BAGIMLI_REDDEDILDI` cascade); null = bagimsiz.
  final String? oncekiKomutId;

  /// Envelope sema revizyonu.
  final int zarfRevizyonu;

  final ZarfDurumu durum;

  /// Basarisiz gonderim denemesi sayisi.
  final int denemeSayisi;

  final DateTime? sonDenemeZamani;

  /// `Rejected`/`Conflicted` sonucunun kararlı hata kodu.
  final String? terminalKod;
  final String? terminalMesaj;

  /// §6 discard: aktif kuyruktan cikarma zamani; kayit gecmiste korunur.
  final DateTime? discardZamani;

  /// Local outbox'a yazim zamani.
  final DateTime? kayitZamani;

  OutboxZarf kopya({
    ZarfDurumu? durum,
    int? denemeSayisi,
    DateTime? sonDenemeZamani,
    String? terminalKod,
    String? terminalMesaj,
    DateTime? discardZamani,
  }) => OutboxZarf(
    komutId: komutId,
    idempotencyKey: idempotencyKey,
    tenantBeyani: tenantBeyani,
    actorKullaniciId: actorKullaniciId,
    cihazId: cihazId,
    cihazSirasi: cihazSirasi,
    komutTipi: komutTipi,
    payloadJson: payloadJson,
    olusturmaZamaniClient: olusturmaZamaniClient,
    zarfRevizyonu: zarfRevizyonu,
    durum: durum ?? this.durum,
    oncekiKomutId: oncekiKomutId,
    denemeSayisi: denemeSayisi ?? this.denemeSayisi,
    sonDenemeZamani: sonDenemeZamani ?? this.sonDenemeZamani,
    terminalKod: terminalKod ?? this.terminalKod,
    terminalMesaj: terminalMesaj ?? this.terminalMesaj,
    discardZamani: discardZamani ?? this.discardZamani,
    kayitZamani: kayitZamani,
  );
}
