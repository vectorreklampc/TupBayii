import 'package:drift/drift.dart';
import 'package:tup_sync/tup_sync.dart';

import 'tup_yerel_veritabani.dart';

/// `ProjeksiyonDeposu`'nun Drift/SQLite implementasyonu (sozlesme §6).
/// Karar kurallari `tup_sync`'tedir; bu sinif yalniz kalicilik sinirini
/// tasir — refresh karari `RevizyonluYenileme.degerlendir` ile verilir.
class DriftProjeksiyonDeposu implements ProjeksiyonDeposu {
  DriftProjeksiyonDeposu(this._db);

  final TupYerelVeritabani _db;

  $YerelProjeksiyonlarTable get _tablo => _db.yerelProjeksiyonlar;

  @override
  Future<YerelProjeksiyon?> oku(String anahtar) async {
    final satir =
        await (_tablo.select()..where((t) => t.anahtar.equals(anahtar)))
            .getSingleOrNull();
    if (satir == null) return null;
    return _modele(satir);
  }

  @override
  Future<YenilemeKarari> yenilemeUygula({
    required String anahtar,
    required String kaynak,
    required String veriJson,
    required BigInt kaynakRevizyon,
    required DateTime simdi,
  }) {
    // Karar + yazim tek tx'te: eszamanli refresh/yerel yazim yarisi
    // revizyon tekilini ve bekleyen-etki kilidini bozamaz (check-then-act
    // yasagi — tx serilestirmesiyle korunur).
    return _db.transaction(() async {
      final mevcut = await oku(anahtar);
      final karar = RevizyonluYenileme.degerlendir(
        mevcut: mevcut,
        gelenRevizyon: kaynakRevizyon,
      );
      if (karar != YenilemeKarari.uygulandi) return karar;
      await _db
          .into(_tablo)
          .insertOnConflictUpdate(
            YerelProjeksiyonlarCompanion(
              anahtar: Value(anahtar),
              kaynak: Value(kaynak),
              veriJson: Value(veriJson),
              sonGuncelleme: Value(simdi),
              kaynakRevizyon: Value(kaynakRevizyon),
              bekleyenYerelEtki: const Value(false),
            ),
          );
      return karar;
    });
  }

  @override
  Future<void> yerelYazimUygula({
    required String anahtar,
    required String kaynak,
    required String veriJson,
  }) {
    return _db.transaction(() async {
      final mevcut = await oku(anahtar);
      if (mevcut == null) {
        // Ilk yazim yerel etkidir: authoritative revizyon/zaman null
        // baslar — satir hicYenilenmedi sayilir, rozet zorunludur.
        await _db
            .into(_tablo)
            .insert(
              YerelProjeksiyonlarCompanion(
                anahtar: Value(anahtar),
                kaynak: Value(kaynak),
                veriJson: Value(veriJson),
                sonGuncelleme: const Value(null),
                kaynakRevizyon: Value(BigInt.zero),
                bekleyenYerelEtki: const Value(true),
              ),
            );
        return;
      }
      // kaynakRevizyon ve sonGuncelleme dokunulmaz — yerel yazim
      // authoritative olamaz; flag refresh'i kilitler (sozlesme §6).
      await (_tablo.update()..where((t) => t.anahtar.equals(anahtar))).write(
        YerelProjeksiyonlarCompanion(
          veriJson: Value(veriJson),
          bekleyenYerelEtki: const Value(true),
        ),
      );
    });
  }

  @override
  Future<void> yerelEtkiKaldir(String anahtar) async {
    final etkilenen =
        await (_tablo.update()..where((t) => t.anahtar.equals(anahtar))).write(
          const YerelProjeksiyonlarCompanion(bekleyenYerelEtki: Value(false)),
        );
    if (etkilenen == 0) throw ProjeksiyonBulunamadiHatasi(anahtar);
  }

  YerelProjeksiyon _modele(YerelProjeksiyonlarData satir) => YerelProjeksiyon(
    anahtar: satir.anahtar,
    kaynak: satir.kaynak,
    veriJson: satir.veriJson,
    kaynakRevizyon: satir.kaynakRevizyon,
    bekleyenYerelEtki: satir.bekleyenYerelEtki,
    sonGuncelleme: satir.sonGuncelleme,
  );
}
