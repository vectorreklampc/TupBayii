// Sozlesme §6 stale/refresh karar katmani: local read projection'in
// tazelik durumu (rozet) ve revizyonlu refresh karari burada verilir.
// Kalicilik implementasyonu `tup_database`'dedir; bu sinir yalniz
// karar sozlesmesini tasir.

/// Projection satirinin gorunur tazelik durumu — kapali kume.
/// `taze` disindaki her durum istemcide `stale` rozeti ister (§6).
enum TazelikDurumu {
  /// TTL icinde, hic bekleyen yerel etki yok — rozetsiz.
  taze(rozetGerekli: false),

  /// Son refresh TTL'sini asti veya kaynak TTL'siz — stale rozeti.
  stale(rozetGerekli: true),

  /// Hic refresh yapilmamis — stale rozeti.
  hicYenilenmedi(rozetGerekli: true),

  /// Kabul edilmemis yerel yazim var; refresh authoritative gibi
  /// sunulamaz — stale rozeti.
  yerelYazimBekliyor(rozetGerekli: true);

  const TazelikDurumu({required this.rozetGerekli});

  /// §6: TTL'siz veya bekleyen etkili veri authoritative gibi
  /// sunulamaz; rozet zorunludur.
  final bool rozetGerekli;
}

/// Kaynak basina TTL kumesi — degerler caller'in politikasidir, bu
/// paket varsayilan uretezmez. Kumesi'de olmayan kaynak TTL'siz
/// sayilir ve her zaman stale doner (§6).
class TazelikPolitikasi {
  const TazelikPolitikasi(this.ttlKumesi);

  /// Kapali kaynak kumesi -> azami tazelik suresi.
  final Map<String, Duration> ttlKumesi;

  TazelikDurumu degerlendir({
    required String kaynak,
    required DateTime? sonGuncelleme,
    required bool bekleyenYerelEtki,
    required DateTime simdi,
  }) {
    if (bekleyenYerelEtki) return TazelikDurumu.yerelYazimBekliyor;
    if (sonGuncelleme == null) return TazelikDurumu.hicYenilenmedi;
    final ttl = ttlKumesi[kaynak];
    if (ttl == null) return TazelikDurumu.stale;
    if (simdi.difference(sonGuncelleme) > ttl) {
      return TazelikDurumu.stale;
    }
    return TazelikDurumu.taze;
  }
}

/// `yerel_projeksiyonlar` satirinin okuma modeli — immutable.
class YerelProjeksiyon {
  const YerelProjeksiyon({
    required this.anahtar,
    required this.kaynak,
    required this.veriJson,
    required this.kaynakRevizyon,
    required this.bekleyenYerelEtki,
    this.sonGuncelleme,
  });

  /// Stable projection kimligi, or. `musteri:{id}`.
  final String anahtar;

  /// Kapali kume projection turu: `katalog`, `musteri`, `gorev`.
  final String kaynak;

  /// Son gorunur govde (JSON).
  final String veriJson;

  /// Server tarafli revizyon — refresh karsilastirmasi icin (§6).
  final BigInt kaynakRevizyon;

  /// Kabul edilmemis yerel yazim etkisi var mi.
  final bool bekleyenYerelEtki;

  /// Son basarili server refresh zamani; null = hic yenilenmedi.
  final DateTime? sonGuncelleme;
}

/// Revizyonlu refresh karari — kapali kume; skip bir hata degil
/// deterministik karardir (§6).
enum YenilemeKarari {
  /// Gelen revizyon satira uygulandi.
  uygulandi,

  /// Gelen revizyon mevcuttan esit veya eski — satir korunur.
  eskiRevizyonAtlandi,

  /// Bekleyen yerel etki var; refresh satiri ezemez (§6).
  yerelEtkiBekliyorAtlandi,
}

/// §6 revizyonlu refresh kurali — saf karar fonksiyonu.
abstract final class RevizyonluYenileme {
  static YenilemeKarari degerlendir({
    required YerelProjeksiyon? mevcut,
    required BigInt gelenRevizyon,
  }) {
    if (mevcut == null) return YenilemeKarari.uygulandi;
    if (mevcut.bekleyenYerelEtki) {
      return YenilemeKarari.yerelEtkiBekliyorAtlandi;
    }
    if (gelenRevizyon <= mevcut.kaynakRevizyon) {
      return YenilemeKarari.eskiRevizyonAtlandi;
    }
    return YenilemeKarari.uygulandi;
  }
}

/// Projection hata tabani — siniflar kararli `kod` tasir.
sealed class ProjeksiyonHatasi implements Exception {
  const ProjeksiyonHatasi(this.kod, this.mesaj);
  final String kod;
  final String mesaj;

  @override
  String toString() => '$kod: $mesaj';
}

final class ProjeksiyonBulunamadiHatasi extends ProjeksiyonHatasi {
  const ProjeksiyonBulunamadiHatasi(String anahtar)
    : super('PROJEKSIYON_BULUNAMADI', 'yerel projeksiyon yok: $anahtar');
}

/// Local read projection portu (sozlesme §6). Kalicilik
/// implementasyonu `tup_database`'dedir; karar kurallari bu
/// dosyadaki [TazelikPolitikasi] ve [RevizyonluYenileme]'dedir.
abstract interface class ProjeksiyonDeposu {
  Future<YerelProjeksiyon?> oku(String anahtar);

  /// Server revizyonlu yenilemesi — [RevizyonluYenileme.degerlendir]
  /// kararina gore yazar veya atlar. Uygulanirsa `veriJson`,
  /// `kaynakRevizyon` ve `sonGuncelleme = simdi` yazilir.
  Future<YenilemeKarari> yenilemeUygula({
    required String anahtar,
    required String kaynak,
    required String veriJson,
    required BigInt kaynakRevizyon,
    required DateTime simdi,
  });

  /// Optimistic yerel yazim: govdeyi gunceller ve `bekleyenYerelEtki`
  /// isaretler; `kaynakRevizyon`/`sonGuncelleme` authoritative kalir,
  /// degismez. Komut kabulune kadar refresh satiri ezemez (§6).
  Future<void> yerelYazimUygula({
    required String anahtar,
    required String kaynak,
    required String veriJson,
  });

  /// Komut sonuclandi (kabul veya terminal ret): yerel etki isaretini
  /// kaldir; sonraki refresh tekrar yazabilir. Satir yoksa
  /// [ProjeksiyonBulunamadiHatasi].
  Future<void> yerelEtkiKaldir(String anahtar);
}
