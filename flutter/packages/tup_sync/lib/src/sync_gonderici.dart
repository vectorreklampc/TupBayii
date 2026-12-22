import 'outbox_zarf.dart';

/// Tek zarfin gonderim sonucu — kapali kume.
sealed class SyncSonuc {
  const SyncSonuc();
}

/// Server komutu isledi (replay dahil) — zarf `KabulEdildi`.
///
/// §5 bosluk-recovery kanali: server her kabul cevabinda
/// `(tenant, cihaz)` icin `sonIslenenSira` ve beklenen araliktaki
/// `eksikSiralar`'i doner. Koordinator eksik sirayi outbox'ta
/// cozumler: Pending/Gonderiliyor zarf kuyruk sirasiyla yeniden
/// gider; terminal/discard/yok zarf kalici bosluktur — raporda
/// `kayipSiralar` olarak gorunur (KAYIP_KOMUT sessiz kalmaz).
final class SyncKabul extends SyncSonuc {
  const SyncKabul({this.sonIslenenSira, this.eksikSiralar = const []});

  /// Server'in bu (tenant, cihaz) icin son isledigi cihaz sirasi.
  final BigInt? sonIslenenSira;

  /// Kabul aninda server'in bekleyip bulamadigi siralar.
  final List<BigInt> eksikSiralar;
}

/// Kararli ret — `kod` terminal hata kodu (or. YETKI, TENANT_UYUMSUZ,
/// KOMUT_TIPI_BILINMIYOR, IDEMPOTENCY_CONFLICT, BAGIMLI_REDDEDILDI).
final class SyncRet extends SyncSonuc {
  const SyncRet(this.kod, {this.mesaj});
  final String kod;
  final String? mesaj;
}

/// Cozulemeyen cakisma — Conflict Review'a gider (or. FIYAT_UYUMSUZ).
final class SyncConflict extends SyncSonuc {
  const SyncConflict(this.kod, {this.mesaj});
  final String kod;
  final String? mesaj;
}

/// Gecici lisans beklemesi (TBP-174, sozlesme §4): server `LIC_SUSPENDED`
/// veya `LIC_YOK` dondurdugunde zarf terminale gitmez — `Pending`'e doner
/// ve deneme bütcesi harcanmaz; lisans Aktif'e donunce normal akis surer.
/// `LIC_EXPIRED`/`DEV_REVOKED` terminaldir ve [SyncRet] olarak tasinir.
final class SyncLisansBeklet extends SyncSonuc {
  const SyncLisansBeklet(this.kod);
  final String kod;
}

/// Gecici hata (timeout, 5xx, ag): zarf `Pending`'e doner, backoff uygulanir.
final class SyncGeciciHata extends SyncSonuc {
  const SyncGeciciHata([this.mesaj]);
  final String? mesaj;
}

/// Zarfi server'a tasiyan transport sinifi — koordinator'un disa actigi
/// tek agh ucu; HTTP/serialization implementasyonu bu sinir disindadir.
/// Firlatilan istisna `SyncGeciciHata` sayilir.
abstract interface class SyncGonderici {
  Future<SyncSonuc> gonder(OutboxZarf zarf);
}

/// Baglanti durumu kontrolu — offline'da gonderim denenmez.
abstract interface class BaglantiKontrolu {
  Future<bool> cevrimiciMi();
}

/// Senkron HTTP yuzeyi henuz sozlesmede yok; endpoint acilana kadar
/// gonderimi durust `SyncGeciciHata` ile sonuclandiran gecici
/// implementasyon — zarf `Pending` kalir, basarili gosterilmez.
final class EndpointYokSyncGonderici implements SyncGonderici {
  const EndpointYokSyncGonderici();

  @override
  Future<SyncSonuc> gonder(OutboxZarf zarf) async =>
      const SyncGeciciHata('senkron endpointi henuz tanimli degil');
}

/// Deterministic backoff politikasi — `denemeSayisi` bazinda bekleme
/// suresi. Jitter gerekiyorsa implementasyon enjekte edilir.
abstract interface class BackoffPolitikasi {
  Duration bekleme(int denemeSayisi);
}

/// Varsayilan ustel backoff: min(baz * 2^(deneme-1), ust).
final class UstelBackoff implements BackoffPolitikasi {
  const UstelBackoff({
    this.baz = const Duration(seconds: 2),
    this.ust = const Duration(minutes: 5),
  });

  final Duration baz;
  final Duration ust;

  @override
  Duration bekleme(int denemeSayisi) {
    if (denemeSayisi <= 0) return Duration.zero;
    final kat = denemeSayisi > 30
        ? ust.inMilliseconds
        : baz.inMilliseconds << (denemeSayisi - 1);
    return Duration(
      milliseconds: kat > ust.inMilliseconds ? ust.inMilliseconds : kat,
    );
  }
}
