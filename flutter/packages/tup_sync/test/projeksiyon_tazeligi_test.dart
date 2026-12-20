import 'package:test/test.dart';
import 'package:tup_sync/tup_sync.dart';

final _simdi = DateTime.utc(2026, 12, 20, 12);
const _politika = TazelikPolitikasi({
  'katalog': Duration(hours: 24),
  'musteri': Duration(hours: 1),
  'gorev': Duration(minutes: 5),
});

YerelProjeksiyon _satir({
  String kaynak = 'musteri',
  BigInt? revizyon,
  DateTime? sonGuncelleme,
  bool bekleyen = false,
}) => YerelProjeksiyon(
  anahtar: 'k:1',
  kaynak: kaynak,
  veriJson: '{}',
  kaynakRevizyon: revizyon ?? BigInt.from(5),
  bekleyenYerelEtki: bekleyen,
  sonGuncelleme: sonGuncelleme,
);

void main() {
  group('TazelikPolitikasi.degerlendir (sozlesme §6)', () {
    test('TTL icinde ve bekleyen etki yoksa taze — rozetsiz', () {
      final durum = _politika.degerlendir(
        kaynak: 'musteri',
        sonGuncelleme: _simdi.subtract(const Duration(minutes: 30)),
        bekleyenYerelEtki: false,
        simdi: _simdi,
      );
      expect(durum, TazelikDurumu.taze);
      expect(durum.rozetGerekli, isFalse);
    });

    test('TTL asimi stale — rozet zorunlu', () {
      final durum = _politika.degerlendir(
        kaynak: 'musteri',
        sonGuncelleme: _simdi.subtract(const Duration(hours: 2)),
        bekleyenYerelEtki: false,
        simdi: _simdi,
      );
      expect(durum, TazelikDurumu.stale);
      expect(durum.rozetGerekli, isTrue);
    });

    test('hic yenilenmemis satir stale sayilir', () {
      expect(
        _politika.degerlendir(
          kaynak: 'katalog',
          sonGuncelleme: null,
          bekleyenYerelEtki: false,
          simdi: _simdi,
        ),
        TazelikDurumu.hicYenilenmedi,
      );
    });

    test('kaynak TTL kumesinde yoksa TTLsiz — her zaman stale', () {
      // §6: TTLsiz veri authoritative gibi sunulamaz.
      expect(
        _politika.degerlendir(
          kaynak: 'bilinmeyen',
          sonGuncelleme: _simdi,
          bekleyenYerelEtki: false,
          simdi: _simdi,
        ),
        TazelikDurumu.stale,
      );
    });

    test('bekleyen yerel etki TTL disinda rozet ister', () {
      final durum = _politika.degerlendir(
        kaynak: 'musteri',
        sonGuncelleme: _simdi,
        bekleyenYerelEtki: true,
        simdi: _simdi,
      );
      expect(durum, TazelikDurumu.yerelYazimBekliyor);
      expect(durum.rozetGerekli, isTrue);
    });
  });

  group('RevizyonluYenileme.degerlendir', () {
    test('satir yoksa uygulanir', () {
      expect(
        RevizyonluYenileme.degerlendir(mevcut: null, gelenRevizyon: BigInt.one),
        YenilemeKarari.uygulandi,
      );
    });

    test('daha yeni revizyon uygulanir', () {
      expect(
        RevizyonluYenileme.degerlendir(
          mevcut: _satir(),
          gelenRevizyon: BigInt.from(6),
        ),
        YenilemeKarari.uygulandi,
      );
    });

    test('esit revizyon atlanir', () {
      expect(
        RevizyonluYenileme.degerlendir(
          mevcut: _satir(),
          gelenRevizyon: BigInt.from(5),
        ),
        YenilemeKarari.eskiRevizyonAtlandi,
      );
    });

    test('eski revizyon atlanir', () {
      expect(
        RevizyonluYenileme.degerlendir(
          mevcut: _satir(),
          gelenRevizyon: BigInt.from(4),
        ),
        YenilemeKarari.eskiRevizyonAtlandi,
      );
    });

    test('bekleyen yerel etki yeni revizyonu bile engeller (§6)', () {
      expect(
        RevizyonluYenileme.degerlendir(
          mevcut: _satir(bekleyen: true),
          gelenRevizyon: BigInt.from(99),
        ),
        YenilemeKarari.yerelEtkiBekliyorAtlandi,
      );
    });
  });
}
