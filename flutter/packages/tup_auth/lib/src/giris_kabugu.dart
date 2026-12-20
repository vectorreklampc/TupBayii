import 'package:material_ui/material_ui.dart';
import 'package:tup_api/tup_api.dart';
import 'package:tup_design_system/tup_design_system.dart';

import 'oturum_yoneticisi.dart';

/// Duz http yalniz bu gelistirici loopback adreslerinde kabul edilir.
const _loopbackSunuculari = {'localhost', '127.0.0.1', '::1'};

/// Derleme zamani `TUP_API_BASE_URL` degerini dogrular. Parola ve token acik
/// metin gitmesin diye yalniz https; duz http yalniz [_loopbackSunuculari]
/// icin. Kimlik bilgisi, sorgu, parca ve kok disi yol reddedilir (generated
/// istemci yollari kokten baslar). Gecersizse `null` doner ve istemci
/// varsayilan bir sunucuya baglanmaz.
Uri? apiTabanAdresiniCozumle(String deger) {
  final adres = Uri.tryParse(deger.trim());
  if (adres == null ||
      adres.host.isEmpty ||
      adres.userInfo.isNotEmpty ||
      adres.hasQuery ||
      adres.hasFragment ||
      !(adres.path.isEmpty || adres.path == '/')) {
    return null;
  }
  final guvenli =
      adres.isScheme('https') ||
      (adres.isScheme('http') && _loopbackSunuculari.contains(adres.host));
  return guvenli ? adres.replace(path: '') : null;
}

/// Gecerli taban adresiyle generated `tup_api` istemcisini kullanan
/// [OturumYoneticisi]; adres gecersizse `null`. Yonlendirme izlenmez: 3xx
/// yaniti parola veya Bearer tokeni baska bir sunucuya ya da duz http'ye
/// tasiyamaz, hata olarak doner.
OturumYoneticisi? oturumYoneticisiOlustur(String apiTabanAdresi) {
  final adres = apiTabanAdresiniCozumle(apiTabanAdresi);
  if (adres == null) return null;
  final api = TupApi(basePathOverride: adres.toString());
  api.dio.options
    ..followRedirects = false
    ..maxRedirects = 0;
  return OturumYoneticisi(api.getDefaultApi());
}

/// Metinler Figma Windows `Kimlik / Giriş` ve Android `Mobil / Giriş`
/// cercevelerinden alinmistir.
enum GirisDuzeni {
  masaustu('İşletme hesabınızla giriş yapın.', 'E-posta / Kullanıcı'),
  mobil('Mobil operasyon hesabınıza giriş yapın.', 'Kullanıcı');

  const GirisDuzeni(this.altBaslik, this.kullaniciEtiketi);

  final String altBaslik;
  final String kullaniciEtiketi;
}

/// [kayitliOturum]: cihazdaki kayit sunucuda dogrulanamadi (ag/5xx); gecerli
/// sayilmaz, yalniz yeniden deneme ve cikis sunulur.
enum _Durum {
  yukleniyor,
  kayitHatasi,
  form,
  gonderiliyor,
  kayitliOturum,
  oturumAcik,
}

const _devamEkraniYok =
    'Şube, kasa ve depo yetkilendirmesi henüz etkin olmadığından devam ekranı '
    'bulunmuyor.';

typedef _Uyari = ({String? baslik, String mesaj, TupUyariTuru tur});

const _dogrulamaUyarisi = (
  baslik: null,
  mesaj: 'Giriş yapmak için kullanıcı ve şifre alanlarını doldurun.',
  tur: TupUyariTuru.hata,
);
const _cikisDogrulanamadi = (
  baslik: 'Çıkış doğrulanamadı',
  mesaj:
      'Oturumun sunucuda kapatıldığı doğrulanamadı; '
      'süresi dolana kadar açık kalabilir.',
  tur: TupUyariTuru.hata,
);

/// Windows ve Android ortak giris/cikis kabugu (Figma TBP-248 login
/// durumlari). Basarili giristen sonra sube/depo yetkisi henuz olmadigi icin
/// yonlendirme yapmaz; parola ve token hicbir metinde gosterilmez.
/// Oturum acildiktan sonra gosterilen devam ekrani uretici. Ikinci
/// parametre cikis islevidir: cagrilinca oturum kapanir ve kabuk giris
/// formuna doner (TBP-126 post-login shell).
typedef DevamEkraniUretici =
    Widget Function(AktifOturum oturum, Future<void> Function() cikisYap);

class GirisKabugu extends StatefulWidget {
  const GirisKabugu({
    super.key,
    required this.yonetici,
    required this.duzen,
    this.devamEkrani,
  });

  /// `null` ise sunucu adresi yapilandirilmamistir; form gosterilmez.
  final OturumYoneticisi? yonetici;
  final GirisDuzeni duzen;

  /// `null` ise `oturumAcik` durumunda yer tutucu metin gosterilir
  /// (sube/depo yetkisi henuz yok davranisi korunur).
  final DevamEkraniUretici? devamEkrani;

  @override
  State<GirisKabugu> createState() => _GirisKabuguState();
}

class _GirisKabuguState extends State<GirisKabugu> {
  final _kullaniciAdi = TextEditingController();
  final _parola = TextEditingController();
  var _durum = _Durum.yukleniyor;
  var _cikisYapiliyor = false;
  _Uyari? _uyari;

  /// `devamEkrani` verildiginde oturumAcik durumunda ekrana verilir;
  /// cikis sonrasi form durumunda temizlenir.
  AktifOturum? _aktifOturum;

  @override
  void initState() {
    super.initState();
    _oturumuGeriYukle();
  }

  @override
  void dispose() {
    _kullaniciAdi.dispose();
    _parola.dispose();
    super.dispose();
  }

  void _guncelle(_Durum durum, [_Uyari? uyari]) {
    if (!mounted) return;
    setState(() {
      _durum = durum;
      _uyari = uyari;
    });
  }

  /// Kayitli oturum yalniz sunucu dogrularsa acik gosterilir. Guvenli depo
  /// okunamaz veya kayit bozuksa oturum yok sayilmaz (fail closed): form
  /// yerine yalniz cikis/yeniden deneme sunulur.
  Future<void> _oturumuGeriYukle() async {
    final yonetici = widget.yonetici;
    if (yonetici == null) return;
    try {
      final sonuc = await yonetici.kayitliOturumuDogrula();
      _aktifOturum = switch (sonuc) {
        (sunucudaDogrulandi: true, oturum: final oturum) => oturum,
        _ => null,
      };
      _guncelle(switch (sonuc) {
        null => _Durum.form,
        (sunucudaDogrulandi: true, oturum: _) => _Durum.oturumAcik,
        _ => _Durum.kayitliOturum,
      });
    } on OturumHatasi {
      _guncelle(_Durum.kayitHatasi, (
        baslik: 'Kayıtlı oturum okunamadı',
        mesaj:
            'Güvenlik nedeniyle giriş kapalı. Yeniden deneyin veya kayıtlı '
            'oturumu temizlemek için çıkış yapın.',
        tur: TupUyariTuru.hata,
      ));
    }
  }

  Future<void> _girisYap() async {
    if (_durum != _Durum.form) return;
    final kullaniciAdi = _kullaniciAdi.text.trim();
    final parola = _parola.text;
    if (kullaniciAdi.isEmpty || parola.isEmpty) {
      _guncelle(_Durum.form, _dogrulamaUyarisi);
      return;
    }
    _guncelle(_Durum.gonderiliyor);
    try {
      _aktifOturum = await widget.yonetici!.oturumAc(
        kullaniciAdi: kullaniciAdi,
        parola: parola,
      );
      _parola.clear();
      _guncelle(_Durum.oturumAcik);
    } on OturumHatasi catch (hata) {
      _parola.clear();
      _guncelle(_Durum.form, _girisHatasi(hata));
    }
  }

  Future<void> _cikisYap() async {
    if (_cikisYapiliyor) return;
    setState(() => _cikisYapiliyor = true);
    try {
      final kapandi = await widget.yonetici!.oturumKapat();
      _aktifOturum = null;
      _guncelle(
        _Durum.form,
        kapandi
            ? (
                baslik: null,
                mesaj: 'Oturum kapatıldı',
                tur: TupUyariTuru.basari,
              )
            : _cikisDogrulanamadi,
      );
    } on OturumHatasi catch (hata) {
      // Yerel kayit silinemedi: oturum hala cihazda; mevcut ekranda kalinir.
      _guncelle(_durum, (
        baslik: 'Çıkış tamamlanamadı',
        mesaj: hata.kod == 'OTURUM_SILINEMEDI'
            ? 'Oturum sunucuda kapatıldı ancak bu cihazdaki kaydı silinemedi.'
            : 'Oturum kaydı bu cihazdan silinemedi ve sunucuda kapatıldığı '
                  'doğrulanamadı.',
        tur: TupUyariTuru.hata,
      ));
    } finally {
      if (mounted) setState(() => _cikisYapiliyor = false);
    }
  }

  /// Sunucu mesaji gosterilmez; yalniz hata kodu sabit metne eslenir.
  static _Uyari _girisHatasi(OturumHatasi hata) {
    const hataTuru = TupUyariTuru.hata;
    switch (hata.kod) {
      case 'BAGLANTI_HATASI':
        return (
          baslik: 'Sunucuya bağlanılamadı',
          mesaj: 'Oturum açılmadı. Bağlantınızı kontrol edip yeniden deneyin.',
          tur: hataTuru,
        );
      case 'ONCEKI_OTURUM_KAPATILAMADI':
        return (
          baslik: 'Giriş tamamlanamadı',
          mesaj: 'Önceki oturum kapatılamadığı için yeni oturum açılmadı.',
          tur: hataTuru,
        );
      case 'OTURUM_SAKLANAMADI':
        return (
          baslik: 'Giriş tamamlanamadı',
          mesaj:
              'Oturum bu cihazda saklanamadı; açılan oturum sunucuda '
              'kapatıldı.',
          tur: hataTuru,
        );
      case 'OTURUM_SAKLANAMADI_SUNUCU_OTURUMU_ACIK_KALABILIR':
        return (
          baslik: 'Giriş tamamlanamadı',
          mesaj:
              'Oturum bu cihazda saklanamadı ve sunucuda kapatıldığı '
              'doğrulanamadı; süresi dolana kadar açık kalabilir.',
          tur: hataTuru,
        );
    }
    final durum = hata.httpDurumu;
    if (durum != null && durum >= 400 && durum < 500) {
      return (
        baslik: 'Giriş tamamlanamadı',
        mesaj:
            'Kullanıcı adı veya şifre doğrulanamadı ya da bu hesabın giriş '
            'yetkisi yok.',
        tur: hataTuru,
      );
    }
    return (
      baslik: 'Giriş tamamlanamadı',
      mesaj: 'Oturum açılmadı. Daha sonra yeniden deneyin.',
      tur: hataTuru,
    );
  }

  @override
  Widget build(BuildContext context) {
    final icerik = Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      mainAxisSize: MainAxisSize.min,
      spacing: 16,
      children: [
        Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          spacing: 4,
          children: [
            const Text(
              'TüpBayi',
              style: TextStyle(
                fontSize: 32,
                fontWeight: FontWeight.w700,
                color: TupRenkler.birincil,
              ),
            ),
            Text(
              widget.duzen.altBaslik,
              style: const TextStyle(
                fontSize: 14,
                color: TupRenkler.ikincilMetin,
              ),
            ),
          ],
        ),
        ..._govde(),
      ],
    );

    final devamEkrani = widget.devamEkrani;
    final aktifOturum = _aktifOturum;
    if (_durum == _Durum.oturumAcik &&
        devamEkrani != null &&
        aktifOturum != null) {
      return devamEkrani(aktifOturum, _cikisYap);
    }
    return Scaffold(
      backgroundColor: TupRenkler.tuval,
      body: SafeArea(
        child: switch (widget.duzen) {
          GirisDuzeni.masaustu => Center(
            child: SingleChildScrollView(
              padding: const EdgeInsets.all(24),
              child: Container(
                width: 460,
                padding: const EdgeInsets.all(28),
                decoration: BoxDecoration(
                  color: TupRenkler.yuzey,
                  border: Border.all(color: TupRenkler.kenarlik),
                  borderRadius: BorderRadius.circular(16),
                ),
                child: icerik,
              ),
            ),
          ),
          GirisDuzeni.mobil => SingleChildScrollView(
            padding: const EdgeInsets.fromLTRB(20, 90, 20, 20),
            child: icerik,
          ),
        },
      ),
    );
  }

  List<Widget> _govde() {
    if (widget.yonetici == null) {
      return const [
        TupUyariBant(
          baslik: 'Sunucu adresi yapılandırılmadı',
          mesaj: 'Uygulama TUP_API_BASE_URL ile derlenmeden giriş yapılamaz.',
        ),
      ];
    }
    final uyari = _uyari;
    final bant = uyari == null
        ? null
        : TupUyariBant(
            baslik: uyari.baslik,
            mesaj: uyari.mesaj,
            tur: uyari.tur,
          );

    switch (_durum) {
      case _Durum.yukleniyor:
        return const [
          Center(child: CircularProgressIndicator(color: TupRenkler.birincil)),
        ];
      case _Durum.kayitHatasi:
        return [?bant, _yenidenDeneButonu(), _cikisButonu()];
      case _Durum.kayitliOturum:
        return [
          const TupUyariBant(
            baslik: 'Kaydedilmiş oturum',
            mesaj:
                'Bu cihazda kayıtlı bir oturum var; sunucuda hâlâ geçerli '
                'olduğu doğrulanamadı. $_devamEkraniYok',
          ),
          ?bant,
          _yenidenDeneButonu(),
          _cikisButonu(),
        ];
      case _Durum.oturumAcik:
        return [
          const TupUyariBant(
            baslik: 'Oturum açık',
            mesaj: _devamEkraniYok,
            tur: TupUyariTuru.basari,
          ),
          ?bant,
          _cikisButonu(),
        ];
      case _Durum.form:
      case _Durum.gonderiliyor:
        final etkin = _durum == _Durum.form;
        return [
          ?bant,
          AutofillGroup(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              spacing: 16,
              children: [
                TupFormAlanGrubu(
                  etiket: widget.duzen.kullaniciEtiketi,
                  denetleyici: _kullaniciAdi,
                  etkin: etkin,
                  otomatikDoldurma: const [AutofillHints.username],
                  klavyeEylemi: TextInputAction.next,
                ),
                TupFormAlanGrubu(
                  etiket: 'Şifre',
                  denetleyici: _parola,
                  etkin: etkin,
                  gizli: true,
                  otomatikDoldurma: const [AutofillHints.password],
                  klavyeEylemi: TextInputAction.done,
                  gonderildiginde: (_) => _girisYap(),
                ),
              ],
            ),
          ),
          TupButon(
            etiket: etkin ? 'Giriş yap' : 'Giriş yapılıyor',
            basildiginda: _girisYap,
            yukleniyor: !etkin,
          ),
        ];
    }
  }

  Widget _yenidenDeneButonu() => TupButon(
    etiket: 'Yeniden dene',
    basildiginda: () {
      _guncelle(_Durum.yukleniyor);
      _oturumuGeriYukle();
    },
  );

  Widget _cikisButonu() => TupButon(
    etiket: 'Çıkış yap',
    basildiginda: _cikisYap,
    yukleniyor: _cikisYapiliyor,
  );
}
