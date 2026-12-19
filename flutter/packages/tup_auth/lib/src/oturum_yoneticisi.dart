import 'dart:convert';

import 'package:dio/dio.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:tup_api/tup_api.dart';

/// Cihazin guvenli deposunda tutulan aktif oturum.
///
/// Erisim tokeni metin gosterimine yazilmaz; loglara sizmamasi icin
/// [toString] yalniz oturum kimligi ve sona erme zamanini icerir.
final class AktifOturum {
  const AktifOturum({
    required this.oturumId,
    required this.erisimTokeni,
    required this.sonaErmeZamaniUtc,
  });

  final String oturumId;
  final String erisimTokeni;
  final DateTime sonaErmeZamaniUtc;

  /// Bearer korumali generated client cagrilarina verilen baslik.
  Map<String, String> get yetkiBasligi => {
    'Authorization': 'Bearer $erisimTokeni',
  };

  bool get suresiDoldu => !sonaErmeZamaniUtc.isAfter(DateTime.now().toUtc());

  @override
  String toString() =>
      'AktifOturum(oturumId: $oturumId, '
      'sonaErmeZamaniUtc: ${sonaErmeZamaniUtc.toIso8601String()})';
}

/// Oturum islemi hatasi.
///
/// Kaynak [DioException] istek govdesini (parola dahil) tasidigi icin
/// zincirlenmez; yalniz sunucu hata kodu, HTTP durumu ve traceId aktarilir.
final class OturumHatasi implements Exception {
  const OturumHatasi(this.kod, {this.httpDurumu, this.traceId});

  /// Sunucu `Hata.code` degeri ya da istemci tarafi kod
  /// (`BAGLANTI_HATASI`, `GECERSIZ_OTURUM_YANITI`, `OTURUM_YOK`,
  /// `ONCEKI_OTURUM_KAPATILAMADI`, `OTURUM_SAKLANAMADI`,
  /// `OTURUM_SAKLANAMADI_SUNUCU_OTURUMU_ACIK_KALABILIR`, `OTURUM_OKUNAMADI`,
  /// `OTURUM_BOZUK`, `OTURUM_SILINEMEDI`,
  /// `OTURUM_SILINEMEDI_SUNUCU_OTURUMU_ACIK_KALABILIR`).
  final String kod;
  final int? httpDurumu;
  final String? traceId;

  @override
  String toString() =>
      'OturumHatasi($kod, httpDurumu: $httpDurumu, traceId: $traceId)';
}

/// `contracts/openapi.json` login/getCurrentSession/logout/revokeSession
/// operasyonlarini
/// Windows ve Android'de native guvenli depo ile birlestiren ortak oturum
/// siniri (Android Keystore, Windows DPAPI).
///
/// Ayni depo anahtarini okuyup yazan genel islemler ornek basina sirayla
/// calisir; ornegin login yaniti beklenirken baslayan logout, yeni tokeni
/// gorup kapatir ve token geri dirilmez. Genel islemler birbirini cagirmaz;
/// ic adimlar `_` cekirdek metotlarindadir, boylece sira kendini beklemez.
final class OturumYoneticisi {
  OturumYoneticisi(
    this._api, {
    FlutterSecureStorage depo = const FlutterSecureStorage(),
  }) : _depo = depo;

  static const _depoAnahtari = 'tup_auth.aktif_oturum';

  final DefaultApi _api;
  final FlutterSecureStorage _depo;

  /// Oturum-bagli ekranlarin (POS vb.) ayni istemciyi ve taban adresini
  /// paylasmasi icin generated API erisimi; yetki basligi her cagrida
  /// [AktifOturum.yetkiBasligi] ile verilir.
  DefaultApi get api => _api;

  /// Son siradaki islemin bitisi; hata yutulur ki sonraki islemler calissin.
  Future<void> _sira = Future.value();

  /// Sunucu kapanisi dogrulanamayan oturum (depoya yazilamayan yeni oturum
  /// veya yerel kaydi silinmis logout). Token kaybolmasin diye bellekte
  /// tutulur; sonraki login/logout once bunu kapatir. Depodaki kayit varsa
  /// yalniz bu oturumun (yarim) yazimidir.
  AktifOturum? _kapatilamayanOturum;

  Future<T> _sirala<T>(Future<T> Function() islem) {
    final sonuc = _sira.then((_) => islem());
    _sira = sonuc.then<void>((_) {}, onError: (Object _) {});
    return sonuc;
  }

  /// Oturum acar; yalniz gecerli bir Bearer oturumu depoya yazilir.
  ///
  /// Onceki oturum varsa sunucuda sahipsiz kalmamasi icin once kapatilir;
  /// kapatildigi dogrulanamaz veya yerel kaydi silinemezse yeni login
  /// istegi gonderilmez ve kayit sonraki deneme icin korunur.
  Future<AktifOturum> oturumAc({
    required String kullaniciAdi,
    required String parola,
  }) => _sirala(() => _oturumAc(kullaniciAdi: kullaniciAdi, parola: parola));

  /// Gecerli oturumu doner; suresi dolmus kayit silinir.
  ///
  /// Depo okunamaz, kayit bozuksa veya silinemezse [OturumHatasi]
  /// (`OTURUM_OKUNAMADI`, `OTURUM_BOZUK`, `OTURUM_SILINEMEDI`) firlatir;
  /// oturum yok sayilmaz. Bozuk kayit yalniz [oturumKapat] ile temizlenir.
  Future<AktifOturum?> mevcutOturum() => _sirala(_mevcutOturum);

  /// Kayitli oturumu sunucuda `getCurrentSession` ile dogrular.
  ///
  /// Kayit yok, suresi dolmus veya sunucu tokeni reddederse (401; kayit
  /// silinir) `null` doner. Ag hatasi, 5xx veya diger yanitlarda kayit
  /// silinmez ve oturum `sunucudaDogrulandi: false` ile doner; cagiran onu
  /// gecerli saymamalidir. [mevcutOturum] ile ayni depo hatalarini firlatir.
  Future<({AktifOturum oturum, bool sunucudaDogrulandi})?>
  kayitliOturumuDogrula() => _sirala(_kayitliOturumuDogrula);

  /// Mevcut oturumu kapatir. Okunan yerel kayit sunucu cevabindan once ve
  /// sunucu sonucundan bagimsiz silinir.
  ///
  /// Sunucuda gecerli oturum kalmadigi dogrulanirsa `true` doner (200, zaten
  /// kapanmis oturum icin 401 veya suresi dolmus oturum). `false` ise sunucu
  /// oturumu acik kalabilir; token bu ornekte bellekte tutulur ve sonraki
  /// logout/login once onu kapatir, kapatamazsa login POST etmez (uygulama
  /// yeniden baslarsa sunucu oturumu sona erme zamanina kadar acik kalabilir).
  /// Depo okunamazsa token
  /// gonderilemez: `false` doner ve kayit silinmez; depo duzeldiginde
  /// sonraki logout veya login eski oturumu tokenle kapatir.
  ///
  /// Yerel kayit silinemezse token bilindigi olcude sunucu oturumu yine
  /// kapatilmaya calisilir ve [OturumHatasi] (`OTURUM_SILINEMEDI` veya
  /// `OTURUM_SILINEMEDI_SUNUCU_OTURUMU_ACIK_KALABILIR`) firlatilir.
  Future<bool> oturumKapat() => _sirala(_oturumKapat);

  /// Verilen oturumu sunucuda iptal eder. Kendi oturumu iptal edilirse veya
  /// sunucu mevcut tokeni reddederse (401) yerel kayit silinir.
  Future<void> oturumIptalEt(String oturumId) =>
      _sirala(() => _oturumIptalEt(oturumId));

  /// Aktif oturumun parolasini sunucuda degistirir (`changePassword`).
  ///
  /// Basarili degisiklik sunucuda diger acik oturumlari iptal eder; cagiranin
  /// oturumu ve yerel kaydi yasar. 401 yaniti ayirt edilemez (yanlis mevcut
  /// parola ya da sunucuda kapanmis oturum); tokeni koruyabilmek icin yerel
  /// kayit silinmez — gercekten olu oturum sonraki [kayitliOturumuDogrula]
  /// veya [oturumKapat] cagrisinda temizlenir.
  ///
  /// Kayitli oturum yoksa `OTURUM_YOK`; diger hatalar `_oturumHatasi`
  /// kodlariyla [OturumHatasi] firlatir.
  Future<DateTime> parolaDegistir({
    required String mevcutParola,
    required String yeniParola,
  }) => _sirala(
    () => _parolaDegistir(mevcutParola: mevcutParola, yeniParola: yeniParola),
  );

  /// Aktif oturumun acik oturumlarini sayfali doner (`listSessions`).
  ///
  /// Sunucu tokeni reddederse (401) yerel kayit silinir ve [OturumHatasi]
  /// firlatir. Kayitli oturum yoksa `OTURUM_YOK`.
  Future<ListSessions200Response> oturumlariListele({
    int? sayfa,
    int? sayfaBoyutu,
  }) =>
      _sirala(() => _oturumlariListele(sayfa: sayfa, sayfaBoyutu: sayfaBoyutu));

  Future<AktifOturum> _oturumAc({
    required String kullaniciAdi,
    required String parola,
  }) async {
    final oncekiKapandi = await _oncekiOturumuKapat().catchError(
      (Object _) => false,
      test: (hata) => hata is OturumHatasi,
    );
    if (!oncekiKapandi) {
      throw const OturumHatasi('ONCEKI_OTURUM_KAPATILAMADI');
    }

    final OturumYaniti? yanit;
    try {
      yanit = (await _api.login(
        oturumAcmaIstegi: OturumAcmaIstegi(
          kullaniciAdi: kullaniciAdi,
          parola: parola,
        ),
      )).data;
    } on DioException catch (hata) {
      throw _oturumHatasi(hata);
    }

    if (yanit == null ||
        yanit.tokenType != OturumYanitiTokenTypeEnum.bearer ||
        yanit.accessToken.isEmpty) {
      throw const OturumHatasi('GECERSIZ_OTURUM_YANITI');
    }
    final oturum = AktifOturum(
      oturumId: yanit.oturumId,
      erisimTokeni: yanit.accessToken,
      sonaErmeZamaniUtc: yanit.sonaErmeZamaniUtc.toUtc(),
    );
    if (oturum.suresiDoldu) {
      throw const OturumHatasi('GECERSIZ_OTURUM_YANITI');
    }

    try {
      await _depo.write(
        key: _depoAnahtari,
        value: jsonEncode({
          'oturumId': oturum.oturumId,
          'erisimTokeni': oturum.erisimTokeni,
          'sonaErmeZamaniUtc': oturum.sonaErmeZamaniUtc.toIso8601String(),
        }),
      );
    } on Object {
      // Depo hatasi yazilan degeri (token) tasiyabilir; zincirlenmez. Yerel
      // kopyasi olmayan sunucu oturumu sahipsiz kalmasin diye kapatilir.
      if (!await _sunucuOturumunuKapat(oturum)) {
        // Kapanis dogrulanamadi: token bellekte tutulur, (yarim) kayit
        // silinmez; bozuk kayit sonraki login'i fail-closed tutar.
        _kapatilamayanOturum = oturum;
        throw const OturumHatasi(
          'OTURUM_SAKLANAMADI_SUNUCU_OTURUMU_ACIK_KALABILIR',
        );
      }
      try {
        await _depo.delete(key: _depoAnahtari);
      } on Object {
        // Kayit yazilamadiysa silinecek bir sey de olmayabilir.
      }
      throw const OturumHatasi('OTURUM_SAKLANAMADI');
    }
    return oturum;
  }

  /// Depo hatalari okunan/silinen degeri (token) tasiyabilir; zincirlenmez.
  Future<String?> _kaydiOku() async {
    try {
      return await _depo.read(key: _depoAnahtari);
    } on Object {
      throw const OturumHatasi('OTURUM_OKUNAMADI');
    }
  }

  Future<void> _kaydiSil() async {
    try {
      await _depo.delete(key: _depoAnahtari);
    } on Object {
      throw const OturumHatasi('OTURUM_SILINEMEDI');
    }
  }

  Future<AktifOturum?> _mevcutOturum() async {
    final kayit = await _kaydiOku();
    if (kayit == null) return null;

    final AktifOturum oturum;
    try {
      final alanlar = jsonDecode(kayit) as Map<String, dynamic>;
      oturum = AktifOturum(
        oturumId: alanlar['oturumId'] as String,
        erisimTokeni: alanlar['erisimTokeni'] as String,
        sonaErmeZamaniUtc: DateTime.parse(
          alanlar['sonaErmeZamaniUtc'] as String,
        ).toUtc(),
      );
    } on Object {
      // Ayristirma hatasi kayit icerigini (token) tasiyabilir; zincirlenmez.
      // Sunucu oturumu kapatilamayacagi icin oturum yok sayilmaz.
      throw const OturumHatasi('OTURUM_BOZUK');
    }

    if (oturum.suresiDoldu) {
      await _kaydiSil();
      return null;
    }
    return oturum;
  }

  Future<({AktifOturum oturum, bool sunucudaDogrulandi})?>
  _kayitliOturumuDogrula() async {
    final oturum = await _mevcutOturum();
    if (oturum == null) return null;

    final MevcutOturum? yanit;
    try {
      yanit = (await _api.getCurrentSession(headers: oturum.yetkiBasligi)).data;
    } on DioException catch (hata) {
      if (hata.response?.statusCode == 401) {
        // Sunucu oturumu gecersiz sayiyor; kapatilacak sunucu oturumu yok.
        await _kaydiSil();
        return null;
      }
      return (oturum: oturum, sunucudaDogrulandi: false);
    }
    return (
      oturum: oturum,
      sunucudaDogrulandi: yanit?.oturumId == oturum.oturumId,
    );
  }

  Future<bool> _oturumKapat() async {
    var oturum = _kapatilamayanOturum;
    if (oturum == null) {
      try {
        oturum = await _mevcutOturum();
      } on OturumHatasi catch (hata) {
        switch (hata.kod) {
          case 'OTURUM_OKUNAMADI':
            // Token okunamadi: sunucu kapanisi kanitlanamaz. Kayit silinmez
            // ki depo duzelince sonraki logout/login eski tokenle kapatsin.
            return false;
          case 'OTURUM_BOZUK':
            // Token cikarilamaz; acik cikis kaydi temizler, kapanis
            // dogrulanamaz.
            try {
              await _kaydiSil();
            } on OturumHatasi {
              throw const OturumHatasi(
                'OTURUM_SILINEMEDI_SUNUCU_OTURUMU_ACIK_KALABILIR',
              );
            }
            return false;
        }
        rethrow;
      }
    }
    if (oturum == null) return true;

    var silindi = true;
    try {
      await _kaydiSil();
    } on OturumHatasi {
      silindi = false;
    }
    // Kapanisi dogrulanamayan token yerel kayit silinse de bellekte kalir;
    // sonraki login once onunla DELETE dener, basarisizsa POST etmez.
    final kapandi = await _sunucuOturumunuKapat(oturum);
    _kapatilamayanOturum = kapandi ? null : oturum;
    if (!silindi) {
      throw OturumHatasi(
        kapandi
            ? 'OTURUM_SILINEMEDI'
            : 'OTURUM_SILINEMEDI_SUNUCU_OTURUMU_ACIK_KALABILIR',
      );
    }
    return kapandi;
  }

  /// Login'in eski oturumu degistirmesi. Logout'un aksine yerel kayit yalniz
  /// sunucu kapanisi dogrulandiktan sonra silinir; dogrulanamazsa kayit
  /// kalir ve sonraki login ayni tokenle once yine DELETE dener.
  Future<bool> _oncekiOturumuKapat() async {
    final bekleyen = _kapatilamayanOturum;
    if (bekleyen != null) {
      if (!await _sunucuOturumunuKapat(bekleyen)) return false;
      _kapatilamayanOturum = null;
      // Depodaki kayit varsa bu oturumun (yarim) yazimidir.
      await _kaydiSil();
      return true;
    }

    final oturum = await _mevcutOturum();
    if (oturum == null) return true;
    if (!await _sunucuOturumunuKapat(oturum)) return false;
    await _kaydiSil();
    return true;
  }

  /// Sunucuda oturumun kalmadigi dogrulanirsa (200 veya 401) `true` doner.
  Future<bool> _sunucuOturumunuKapat(AktifOturum oturum) async {
    try {
      await _api.logout(headers: oturum.yetkiBasligi);
      return true;
    } on DioException catch (hata) {
      return hata.response?.statusCode == 401;
    }
  }

  Future<void> _oturumIptalEt(String oturumId) async {
    final oturum = await _mevcutOturum();
    if (oturum == null) throw const OturumHatasi('OTURUM_YOK');

    try {
      await _api.revokeSession(
        oturumId: oturumId,
        headers: oturum.yetkiBasligi,
      );
    } on DioException catch (hata) {
      if (hata.response?.statusCode == 401) await _kaydiSil();
      throw _oturumHatasi(hata);
    }

    if (oturumId == oturum.oturumId) await _kaydiSil();
  }

  Future<DateTime> _parolaDegistir({
    required String mevcutParola,
    required String yeniParola,
  }) async {
    final oturum = await _mevcutOturum();
    if (oturum == null) throw const OturumHatasi('OTURUM_YOK');

    final ParolaDegistirmeYaniti? yanit;
    try {
      yanit = (await _api.changePassword(
        parolaDegistirmeIstegi: ParolaDegistirmeIstegi(
          mevcutParola: mevcutParola,
          yeniParola: yeniParola,
        ),
        headers: oturum.yetkiBasligi,
      )).data;
    } on DioException catch (hata) {
      // 401 belirsiz: yanlis mevcut parola ile olmus oturum ayri sey;
      // token korunur, silme yalniz kesin dogrulamada yapilir.
      throw _oturumHatasi(hata);
    }
    if (yanit == null) throw const OturumHatasi('GECERSIZ_OTURUM_YANITI');
    return yanit.degistirmeZamaniUtc.toUtc();
  }

  Future<ListSessions200Response> _oturumlariListele({
    int? sayfa,
    int? sayfaBoyutu,
  }) async {
    final oturum = await _mevcutOturum();
    if (oturum == null) throw const OturumHatasi('OTURUM_YOK');

    final ListSessions200Response? yanit;
    try {
      yanit = (await _api.listSessions(
        page: sayfa,
        pageSize: sayfaBoyutu,
        headers: oturum.yetkiBasligi,
      )).data;
    } on DioException catch (hata) {
      if (hata.response?.statusCode == 401) await _kaydiSil();
      throw _oturumHatasi(hata);
    }
    if (yanit == null) throw const OturumHatasi('GECERSIZ_OTURUM_YANITI');
    return yanit;
  }

  OturumHatasi _oturumHatasi(DioException hata) {
    final yanit = hata.response;
    if (yanit == null) return const OturumHatasi('BAGLANTI_HATASI');

    final govde = yanit.data;
    if (govde is Map<String, dynamic>) {
      try {
        final sunucuHatasi = Hata.fromJson(govde);
        return OturumHatasi(
          sunucuHatasi.code,
          httpDurumu: yanit.statusCode,
          traceId: sunucuHatasi.traceId,
        );
      } on Object {
        // Contract disi govde asagida kodsuz hataya duser.
      }
    }
    return OturumHatasi('GECERSIZ_OTURUM_YANITI', httpDurumu: yanit.statusCode);
  }
}
