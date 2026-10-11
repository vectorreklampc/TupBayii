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
  /// `OTURUM_SILINEMEDI`, `OTURUM_SILINEMEDI_SUNUCU_OTURUMU_ACIK_KALABILIR`).
  final String kod;
  final int? httpDurumu;
  final String? traceId;

  @override
  String toString() =>
      'OturumHatasi($kod, httpDurumu: $httpDurumu, traceId: $traceId)';
}

/// `contracts/openapi.json` login/logout/revokeSession operasyonlarini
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

  /// Son siradaki islemin bitisi; hata yutulur ki sonraki islemler calissin.
  Future<void> _sira = Future.value();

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

  /// Gecerli oturumu doner; suresi dolmus veya bozuk kayit silinir.
  ///
  /// Depo okunamaz veya silinemezse [OturumHatasi] (`OTURUM_OKUNAMADI`,
  /// `OTURUM_SILINEMEDI`) firlatir; oturum yok sayilmaz.
  Future<AktifOturum?> mevcutOturum() => _sirala(_mevcutOturum);

  /// Mevcut oturumu kapatir. Okunan yerel kayit sunucu cevabindan once ve
  /// sunucu sonucundan bagimsiz silinir.
  ///
  /// Sunucuda gecerli oturum kalmadigi dogrulanirsa `true` doner (200, zaten
  /// kapanmis oturum icin 401 veya suresi dolmus oturum). `false` ise sunucu
  /// oturumu sona erme zamanina kadar acik kalabilir. Depo okunamazsa token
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
      try {
        await _depo.delete(key: _depoAnahtari);
      } on Object {
        // Kayit yazilamadiysa silinecek bir sey de olmayabilir.
      }
      throw OturumHatasi(
        await _sunucuOturumunuKapat(oturum)
            ? 'OTURUM_SAKLANAMADI'
            : 'OTURUM_SAKLANAMADI_SUNUCU_OTURUMU_ACIK_KALABILIR',
      );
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

    AktifOturum? oturum;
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
      oturum = null;
    }

    if (oturum == null || oturum.suresiDoldu) {
      await _kaydiSil();
      return null;
    }
    return oturum;
  }

  Future<bool> _oturumKapat() async {
    final AktifOturum? oturum;
    try {
      oturum = await _mevcutOturum();
    } on OturumHatasi catch (hata) {
      if (hata.kod != 'OTURUM_OKUNAMADI') rethrow;
      // Token okunamadi: sunucu kapanisi kanitlanamaz. Kayit silinmez ki
      // depo duzelince sonraki logout/login eski tokenle kapanisi yapsin.
      return false;
    }
    if (oturum == null) return true;

    try {
      await _kaydiSil();
    } on OturumHatasi {
      throw OturumHatasi(
        await _sunucuOturumunuKapat(oturum)
            ? 'OTURUM_SILINEMEDI'
            : 'OTURUM_SILINEMEDI_SUNUCU_OTURUMU_ACIK_KALABILIR',
      );
    }
    return _sunucuOturumunuKapat(oturum);
  }

  /// Login'in eski oturumu degistirmesi. Logout'un aksine yerel kayit yalniz
  /// sunucu kapanisi dogrulandiktan sonra silinir; dogrulanamazsa kayit
  /// kalir ve sonraki login ayni tokenle once yine DELETE dener.
  Future<bool> _oncekiOturumuKapat() async {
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
