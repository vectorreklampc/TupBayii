import 'dart:async';
import 'dart:convert';

import 'package:dio/dio.dart';
import 'package:material_ui/material_ui.dart';
import 'package:tup_api/tup_api.dart';
import 'package:tup_auth/tup_auth.dart';
import 'package:tup_database/tup_database.dart';
import 'package:tup_design_system/tup_design_system.dart';
import 'package:tup_sync/tup_sync.dart';

import 'pos_model.dart';

// TBP-126 / Figma 7:609 "POS / Odeme ve Satis Tamamlama". Gercek
// contract'a baglidir: tup turu katalogu (listTupTurleri), lokasyon
// cozumlemesi (listStokLokasyonlar), kasa+sube baglami (listKasalar),
// musteri telefon arama
// (searchCustomersByPhone), cari ozet (getCustomerCariOzet) ve satis
// yazimi (completeSale). Gorunum degerleri tasarimdaki sabitlerle
// birebir; veri sunucudan gelir.

const _marka = Color(0xFF4F46E5);
const _yesil = Color(0xFF0E9F6E);
const _yesilZemin = Color(0xFFE9FBF2);
const _bilgiZemin = Color(0xFFEFF6FF);
const _notMetin = Color(0xFFD97706);
const _cipZemin = Color(0xFFF8FAFC);
const _cipMetin = Color(0xFF475569);

const _gerekceEngeli = 'İndirim için gerekçe girin.';
const _bekleyenEngeli =
    'Önce sonucu bilinmeyen kaydı yeniden gönderin veya kapatın.';

enum _Yontem { nakit, kart, banka, cari, parcali }

class PosEkrani extends StatefulWidget {
  const PosEkrani({
    super.key,
    required this.api,
    required this.oturum,
    required this.onCikis,
    required this.bekleyenler,
    this.senkron,
  });

  final DefaultApi api;
  final AktifOturum oturum;
  final Future<void> Function() onCikis;

  /// Istek gonderilmeden once cihaza yazilir; sonucu bilinmeyen satis
  /// uygulama kapansa da ayni anahtar ve govdeyle yeniden gonderilir (§9).
  final BekleyenGonderimDeposu bekleyenler;

  /// Kontrollu offline baglami (TBP-162): verilirse ag hatasinda satis
  /// dogrulanmis outbox zarfina donusur; verilmezse onceki davranis.
  final SenkronBaglami? senkron;

  @override
  State<PosEkrani> createState() => _PosEkraniState();
}

class _PosEkraniState extends State<PosEkrani> {
  var _yukleniyor = true;
  String? _yuklemeHatasi;

  List<TupTuru> _turler = const [];
  List<StokLokasyon> _aracLokasyonlar = const [];
  List<StokLokasyon> _musteriLokasyonlar = const [];
  StokLokasyon? _aracLokasyon;
  List<Kasa> _kasalar = const [];
  Kasa? _kasa;

  final _kalemler = <PosKalem>[];
  final _fiyatDenetleyicileri = <String, TextEditingController>{};
  final _depozitoDenetleyicileri = <String, TextEditingController>{};

  final _musteriArama = TextEditingController();
  var _musteriAriyor = false;
  List<Musteri> _musteriAdaylari = const [];
  Musteri? _musteri;
  CariOzet? _cariOzet;

  _Yontem _yontem = _Yontem.nakit;
  final _parcaliDenetleyicileri = {
    for (final tur in [
      SatisOdemeTuru.NAKIT,
      SatisOdemeTuru.KART,
      SatisOdemeTuru.CARI,
    ])
      tur: TextEditingController(),
  };
  final _indirim = TextEditingController();
  final _indirimGerekcesi = TextEditingController();
  final _tutarOzetiAnahtari = GlobalKey();

  var _gonderiliyor = false;
  var _cikisYapiliyor = false;
  var _satisAnahtari = idempotencyAnahtariUret();
  String? _sonBelgeNo;
  late String _kullaniciId;

  /// Sonucu bilinmeyen istek; kartta durur ve kapanana kadar yeni satis
  /// gonderilmez.
  BekleyenGonderim? _bekleyen;
  var _baskasininKaydiVar = false;
  ({String? baslik, String mesaj, TupUyariTuru tur})? _uyari;

  /// Satis gonderimi ile cikis ayni anda surmez: gonderim surerken ekran
  /// kapanirsa satisin sonucu kullaniciya gosterilemez.
  bool get _mesgul => _gonderiliyor || _cikisYapiliyor;

  Map<String, String> get _yetki => widget.oturum.yetkiBasligi;

  @override
  void initState() {
    super.initState();
    _yukle();
  }

  @override
  void dispose() {
    _musteriArama.dispose();
    _indirim.dispose();
    _indirimGerekcesi.dispose();
    for (final d in _parcaliDenetleyicileri.values) {
      d.dispose();
    }
    for (final d in _fiyatDenetleyicileri.values) {
      d.dispose();
    }
    for (final d in _depozitoDenetleyicileri.values) {
      d.dispose();
    }
    super.dispose();
  }

  Future<void> _yukle() async {
    try {
      final turlerYanit = await widget.api.listTupTurleri(
        pageSize: 100,
        headers: _yetki,
      );
      final lokasyonlar = await _tumLokasyonlar();
      final kasaYanit = await widget.api.listKasalar(
        pageSize: 100,
        headers: _yetki,
      );
      // Oturum modeli kullanici kimligini tasimaz. Kayit kullaniciya bagli
      // oldugundan sahibi bilinmeden satis ekrani acilmaz.
      final kullaniciId = (await widget.api.getCurrentSession(
        headers: _yetki,
      )).data?.kullaniciId;
      if (kullaniciId == null) {
        _yuklenemedi('Oturum sahibi doğrulanamadı; yeniden deneyin.');
        return;
      }
      final BekleyenGonderim? bekleyen;
      final bool baskasininKaydiVar;
      try {
        bekleyen = await widget.bekleyenler.acikKayit(kullaniciId);
        baskasininKaydiVar = await widget.bekleyenler.baskasininAcikKaydiVar(
          kullaniciId,
        );
      } on Object {
        _yuklenemedi(
          'Bu cihazdaki satış kayıtları okunamadı; yeniden deneyin.',
        );
        return;
      }
      final turler = turlerYanit.data?.data ?? const <TupTuru>[];
      final kasalar = kasaYanit.data?.data ?? const <Kasa>[];
      final araclar = lokasyonlar
          .where((l) => l.turu == StokLokasyonTuru.ARAC)
          .toList();
      if (!mounted) return;
      setState(() {
        _turler = turler;
        _aracLokasyonlar = araclar;
        _musteriLokasyonlar = lokasyonlar
            .where((l) => l.turu == StokLokasyonTuru.MUSTERI)
            .toList();
        _aracLokasyon = araclar.length == 1 ? araclar.single : null;
        _kasalar = kasalar;
        _kasa = kasalar.length == 1 ? kasalar.single : null;
        _kullaniciId = kullaniciId;
        _bekleyen = bekleyen;
        _baskasininKaydiVar = baskasininKaydiVar;
        _yukleniyor = false;
      });
    } on DioException catch (hata) {
      _yuklenemedi(_hataMesaji(hata));
    }
  }

  /// Musteri lokasyonu her satista zorunludur ve listede sona siralanir;
  /// ilk sayfayla yetinmek kayitli musteriyi lokasyonsuz gosterirdi.
  Future<List<StokLokasyon>> _tumLokasyonlar() async {
    final lokasyonlar = <StokLokasyon>[];
    for (var sayfa = 1; ; sayfa++) {
      final yanit = (await widget.api.listStokLokasyonlar(
        page: sayfa,
        pageSize: 100,
        headers: _yetki,
      )).data;
      lokasyonlar.addAll(yanit?.data ?? const []);
      if (sayfa >= (yanit?.pagination.totalPages ?? 0)) return lokasyonlar;
    }
  }

  void _yuklenemedi(String mesaj) {
    if (!mounted) return;
    setState(() {
      _yukleniyor = false;
      _yuklemeHatasi = mesaj;
    });
  }

  // ---------- hesap ----------

  PosOzet get _ozet => posOzetHesapla(
    _kalemler,
    paraCoz(_indirim.text) ?? 0,
    _yontem == _Yontem.parcali
        ? _parcaliDenetleyicileri.values
              .map((d) => paraCoz(d.text) ?? 0)
              .toList()
        : const [],
  );

  double get _odenen => _yontem == _Yontem.parcali
      ? _parcaliDenetleyicileri.values
            .map((d) => paraCoz(d.text) ?? 0)
            .fold(0.0, (t, d) => t + d)
      : _ozet.genelToplam;

  /// Tutar alaninin altinda gosterilecek hata; gecerliyse null. Bos alan
  /// yalniz [zorunlu] ise hatadir, digerlerinde 0 demektir.
  String? _tutarHatasi(String metin, {bool zorunlu = false}) {
    if (metin.trim().isEmpty) return zorunlu ? 'Tutar girin' : null;
    return paraCoz(metin) == null ? 'Geçersiz tutar' : null;
  }

  /// Ekranda gorunen tutar alanlarindan biri okunamiyor mu. Okunamayan
  /// tutar hesaba 0 girdigi icin taslak dahil hicbir kayit gonderilmez.
  bool get _hataliTutarVar =>
      _tutarHatasi(_indirim.text) != null ||
      _kalemler.any(
        (kalem) =>
            _tutarHatasi(
                  _fiyatDenetleyicileri[kalem.tupTuruId]!.text,
                  zorunlu: true,
                ) !=
                null ||
            _tutarHatasi(_depozitoDenetleyicileri[kalem.tupTuruId]!.text) !=
                null,
      ) ||
      _yontem == _Yontem.parcali &&
          _parcaliDenetleyicileri.values.any(
            (d) => _tutarHatasi(d.text) != null,
          );

  StokLokasyon? get _musteriLokasyon {
    if (_musteri == null) return null;
    for (final lokasyon in _musteriLokasyonlar) {
      if (lokasyon.musteriId == _musteri!.musteriId) return lokasyon;
    }
    return null;
  }

  // ---------- etkilesim ----------

  /// Indirim alanlari kayan kartta gizli kalabilir; satisi engelleyen alan
  /// uyariyla birlikte gorunur yapilir.
  void _tutarOzetiniGoster() {
    WidgetsBinding.instance.addPostFrameCallback((_) {
      final ozet = _tutarOzetiAnahtari.currentContext;
      if (ozet == null) return;
      Scrollable.ensureVisible(
        ozet,
        alignmentPolicy: ScrollPositionAlignmentPolicy.keepVisibleAtEnd,
      );
    });
  }

  void _kalemEkle(TupTuru tur) {
    setState(() {
      final mevcut = _kalemler.indexWhere((k) => k.tupTuruId == tur.tupTuruId);
      if (mevcut >= 0) {
        _kalemler[mevcut].miktar++;
        return;
      }
      _kalemler.add(
        PosKalem(tupTuruId: tur.tupTuruId, ad: tur.ad, birimFiyat: 0),
      );
      _fiyatDenetleyicileri[tur.tupTuruId] = TextEditingController(text: '0');
      _depozitoDenetleyicileri[tur.tupTuruId] = TextEditingController(
        text: '0',
      );
    });
  }

  void _kalemKaldir(PosKalem kalem) {
    setState(() {
      _kalemler.remove(kalem);
      _fiyatDenetleyicileri.remove(kalem.tupTuruId)?.dispose();
      _depozitoDenetleyicileri.remove(kalem.tupTuruId)?.dispose();
    });
  }

  Future<void> _musteriAra() async {
    final telefon = _musteriArama.text.trim();
    if (telefon.isEmpty) return;
    setState(() {
      _musteriAriyor = true;
      _musteriAdaylari = const [];
    });
    try {
      final yanit = await widget.api.searchCustomersByPhone(
        telefon: telefon,
        headers: _yetki,
      );
      if (!mounted) return;
      setState(() => _musteriAdaylari = yanit.data?.data ?? const []);
    } on DioException catch (hata) {
      if (!mounted) return;
      setState(
        () => _uyari = (
          baslik: 'Müşteri aranamadı',
          mesaj: _hataMesaji(hata),
          tur: TupUyariTuru.hata,
        ),
      );
    } finally {
      if (mounted) setState(() => _musteriAriyor = false);
    }
  }

  Future<void> _musteriSec(Musteri musteri) async {
    setState(() {
      _musteri = musteri;
      _musteriAdaylari = const [];
      _cariOzet = null;
    });
    // TBP-96 duzeltme: ekran acikken baska istemciden eklenen musterinin
    // lokasyonu ilk yukleme listesinde yoktur; secimde bir kez tazelenir.
    if (!_musteriLokasyonlar.any((l) => l.musteriId == musteri.musteriId)) {
      try {
        final lokasyonlar = await _tumLokasyonlar();
        if (!mounted || _musteri?.musteriId != musteri.musteriId) return;
        setState(() {
          _musteriLokasyonlar = lokasyonlar
              .where((l) => l.turu == StokLokasyonTuru.MUSTERI)
              .toList();
        });
      } on DioException {
        // Liste tazelenemedi; satis dogrulamasi mevcut mesaji gosterir.
      }
    }
    try {
      final yanit = await widget.api.getCustomerCariOzet(
        musteriId: musteri.musteriId,
        headers: _yetki,
      );
      if (!mounted || _musteri?.musteriId != musteri.musteriId) return;
      setState(() => _cariOzet = yanit.data);
    } on DioException {
      // Cari ozeti okunamadiysa satis yine denenebilir; kredi durumu
      // gostergesi 'dogrulanamadi' olarak gorunur.
    }
  }

  List<SatisOdemeIstegi> _odemeleriDerle() {
    final genel = _ozet.genelToplam;
    if (_yontem == _Yontem.parcali) {
      return [
        for (final giris in _parcaliDenetleyicileri.entries)
          if ((paraCoz(giris.value.text) ?? 0) > 0)
            SatisOdemeIstegi(
              odemeTuru: giris.key,
              tutar: ParaTutari(
                tutar: paraMetni(paraCoz(giris.value.text)!),
                paraBirimi: 'TRY',
              ),
            ),
      ];
    }
    final tur = switch (_yontem) {
      _Yontem.nakit => SatisOdemeTuru.NAKIT,
      _Yontem.kart => SatisOdemeTuru.KART,
      _Yontem.banka => SatisOdemeTuru.BANKA,
      _Yontem.cari => SatisOdemeTuru.CARI,
      _ => throw StateError('parcali bu dala girmez'),
    };
    return [
      SatisOdemeIstegi(
        odemeTuru: tur,
        tutar: ParaTutari(tutar: paraMetni(genel), paraBirimi: 'TRY'),
      ),
    ];
  }

  /// Cari disi her odeme satiri bir kasaya yazilir (sozlesme 2.5).
  bool _kasaGerekli(List<SatisOdemeIstegi> odemeler) =>
      odemeler.any((odeme) => odeme.odemeTuru != SatisOdemeTuru.CARI);

  SatisTamamlamaIstegi _istekDerle({required bool taslak}) {
    final indirim = paraCoz(_indirim.text) ?? 0;
    final odemeler = taslak ? null : _odemeleriDerle();
    final kasa = odemeler != null && _kasaGerekli(odemeler) ? _kasa : null;
    return SatisTamamlamaIstegi(
      taslak: taslak,
      musteriId: _musteri?.musteriId,
      aracLokasyonId: taslak ? null : _aracLokasyon?.stokLokasyonId,
      musteriLokasyonId: taslak ? null : _musteriLokasyon?.stokLokasyonId,
      kasaId: kasa?.kasaId,
      subeId: kasa?.subeId,
      kalemler: [
        for (final kalem in _kalemler)
          SatisKalemiIstegi(
            tupTuruId: kalem.tupTuruId,
            miktar: kalem.miktar,
            bosIadeMiktari: kalem.bosIade,
            birimFiyat: ParaTutari(
              tutar: paraMetni(kalem.birimFiyat),
              paraBirimi: 'TRY',
            ),
            depozitoBirimTutari: ParaTutari(
              tutar: paraMetni(kalem.depozitoBirim),
              paraBirimi: 'TRY',
            ),
          ),
      ],
      odemeler: odemeler,
      indirimTutari: indirim > 0
          ? ParaTutari(tutar: paraMetni(indirim), paraBirimi: 'TRY')
          : null,
      indirimGerekcesi: indirim > 0 ? _indirimGerekcesi.text.trim() : null,
    );
  }

  /// Tamamlama oncesi istemci-tarafi kapilar (sunucu kodlariyla ayni
  /// semantik): taslagin aksine tamamlama musteri, lokasyonlar, odeme
  /// dengesi ve Cari disi odemede kasa ister.
  String? _tamamlamaEngeli() {
    if (_aracLokasyon == null) {
      return 'Satış noktası (araç lokasyonu) seçili değil.';
    }
    final ozet = _ozet;
    if (ozet.genelToplam <= 0) return 'Satış tutarı sıfır olamaz.';
    if ((_odenen - ozet.genelToplam).abs() > 0.005) {
      return 'Ödeme toplamı kalan tutarla uyuşmuyor.';
    }
    if (_musteri == null) {
      return 'Satışı tamamlamak için müşteri seçimi zorunlu.';
    }
    if (_musteriLokasyon == null) {
      return 'Müşteri için stok lokasyonu tanımlı değil.';
    }
    if (_kasa == null && _kasaGerekli(_odemeleriDerle())) {
      return 'Nakit, kart veya banka ödemesi için kasa seçimi zorunlu.';
    }
    return _indirimEngeli();
  }

  /// Sunucu gerekcesiz indirimi taslakta da reddeder; bu kapi tamamlamaya
  /// ozel degildir.
  String? _indirimEngeli() =>
      _ozet.indirim > 0 && _indirimGerekcesi.text.trim().isEmpty
      ? _gerekceEngeli
      : null;

  /// Cikis tamamlanamazsa POS acik kalir; dugmeler yeniden acilir.
  Future<void> _cikisYap() async {
    if (_mesgul) return;
    setState(() => _cikisYapiliyor = true);
    try {
      await widget.onCikis();
    } finally {
      if (mounted) setState(() => _cikisYapiliyor = false);
    }
  }

  Future<void> _gonder({required bool taslak}) async {
    if (_mesgul) return;
    if (_bekleyen != null) {
      setState(
        () => _uyari = (
          baslik: null,
          mesaj: _bekleyenEngeli,
          tur: TupUyariTuru.hata,
        ),
      );
      return;
    }
    if (_kalemler.isEmpty) {
      setState(
        () => _uyari = (
          baslik: null,
          mesaj: 'Satışa önce ürün ekleyin.',
          tur: TupUyariTuru.hata,
        ),
      );
      return;
    }
    if (_hataliTutarVar) {
      setState(
        () => _uyari = (
          baslik: null,
          mesaj: 'Hatalı tutar alanı var; işaretli alanı düzeltin.',
          tur: TupUyariTuru.hata,
        ),
      );
      if (_tutarHatasi(_indirim.text) != null) _tutarOzetiniGoster();
      return;
    }
    final engel = taslak ? _indirimEngeli() : _tamamlamaEngeli();
    if (engel != null) {
      setState(
        () => _uyari = (baslik: null, mesaj: engel, tur: TupUyariTuru.hata),
      );
      if (engel == _gerekceEngeli) _tutarOzetiniGoster();
      return;
    }
    // Istek bir kez derlenir: cihaza, sunucuya ve kuyruga ayni idempotency
    // anahtariyla ayni govde gider (§9).
    final istek = _istekDerle(taslak: taslak);
    setState(() {
      _gonderiliyor = true;
      _uyari = null;
    });
    try {
      final BekleyenGonderim kayit;
      try {
        kayit = await widget.bekleyenler.ac(
          kullaniciId: _kullaniciId,
          idempotencyKey: _satisAnahtari,
          istekJson: jsonEncode(istek.toJson()),
        );
      } on Object {
        // Kaydi olmayan istek gonderilmez: uygulama kapanirsa kaybolurdu.
        if (!mounted) rethrow;
        // Ayni kullanici baska pencerede kayit acmis olabilir; nedeni
        // gorunmezse bu pencere satis gonderemez kalir.
        BekleyenGonderim? acik;
        try {
          acik = await widget.bekleyenler.acikKayit(_kullaniciId);
        } on Object {
          acik = null;
        }
        if (!mounted) return;
        setState(() {
          _bekleyen = acik;
          _uyari = (
            baslik: taslak ? 'Taslak gönderilmedi' : 'Satış gönderilmedi',
            mesaj: acik == null
                ? 'Bu cihaza kaydedilemediği için sunucuya gönderilmedi. '
                      'Yeniden deneyin.'
                : _bekleyenEngeli,
            tur: TupUyariTuru.hata,
          );
        });
        return;
      }
      await _ilet(kayit, istek, ilkGonderim: true);
    } finally {
      if (mounted) setState(() => _gonderiliyor = false);
    }
  }

  Future<void> _yenidenGonder(BekleyenGonderim kayit) async {
    if (_mesgul) return;
    final istek = _istekCoz(kayit);
    if (istek == null) return;
    setState(() {
      _gonderiliyor = true;
      _uyari = null;
    });
    try {
      // Kayit baska pencerede sonuclanmis veya kapatilmis olabilir; kapatan
      // kasiyer satisi bastan girdiyse eski kart ikinci satisi olusturur.
      final BekleyenGonderim? acik;
      try {
        acik = await widget.bekleyenler.acikKayit(_kullaniciId);
      } on Object {
        if (!mounted) rethrow;
        setState(
          () => _uyari = (
            baslik: 'Kayıt gönderilmedi',
            mesaj: 'Bu cihazdaki kayıt okunamadı; yeniden deneyin.',
            tur: TupUyariTuru.hata,
          ),
        );
        return;
      }
      if (!mounted) return;
      if (acik?.idempotencyKey != kayit.idempotencyKey) {
        setState(() {
          _bekleyen = acik;
          _uyari = (
            baslik: 'Kayıt gönderilmedi',
            mesaj:
                'Kayıt başka bir pencerede sonuçlandırılmış; satış '
                'kayıtlarını kontrol edin.',
            tur: TupUyariTuru.bilgi,
          );
        });
        return;
      }
      await _ilet(kayit, istek, ilkGonderim: false);
    } finally {
      if (mounted) setState(() => _gonderiliyor = false);
    }
  }

  /// Cihaza yazilmis istegi gonderir. Kaydi yalniz kesin sonuc siler:
  /// basari veya [ilkGonderim]de ret. Yeniden gonderimde ret, onceki
  /// gonderimin islenmedigini gostermez.
  Future<void> _ilet(
    BekleyenGonderim kayit,
    SatisTamamlamaIstegi istek, {
    required bool ilkGonderim,
  }) async {
    final taslak = istek.taslak ?? false;
    try {
      final yanit = await widget.api.completeSale(
        idempotencyKey: kayit.idempotencyKey,
        satisTamamlamaIstegi: istek,
        headers: _yetki,
      );
      await _kaydiSil(kayit, ilkGonderim: ilkGonderim);
      if (!mounted) return;
      final satis = yanit.data;
      setState(() {
        _sonBelgeNo = satis?.belgeNo;
        // Ayni anahtarda sunucu kaydin bugunku halini doner; satis bu
        // arada iptal edilmis olabilir.
        _uyari = switch (satis?.durum) {
          SatisDurumu.IPTAL || SatisDurumu.TERS => (
            baslik: taslak ? 'Taslak iptal edilmiş' : 'Satış iptal edilmiş',
            mesaj:
                'Önceki gönderimde oluşan kayıt sonradan iptal edilmiş; yeni '
                'kayıt oluşmadı.',
            tur: TupUyariTuru.bilgi,
          ),
          _ => (
            baslik: taslak ? 'Taslak kaydedildi' : 'Satış tamamlandı',
            mesaj: taslak
                ? 'Taslak satış kaydı oluşturuldu.'
                : 'Satış belgesi ${satis?.belgeNo ?? ''} oluşturuldu.',
            tur: TupUyariTuru.basari,
          ),
        };
        if (ilkGonderim) _yeniSatis();
      });
    } on DioException catch (hata) {
      // Yanitsiz istek (ag hatasi / timeout): commit sonucu bilinmiyor —
      // kor tekrar yerine ayni idempotency anahtariyla durable zarf
      // kuyruga alinir; server dedupe ilk karari replay eder (§9).
      // Kuyruk ekrana bagli degildir: ekran kapansa da zarf yazilir.
      // Kapali ekranda gosterilemeyen hata yutulmaz, yayilir; kayit durur ve
      // sonraki acilista gorunur.
      if (hata.response == null && widget.senkron != null) {
        await _offlineKuyrugaAl(
          kayit,
          taslak: taslak,
          ilkGonderim: ilkGonderim,
        );
        return;
      }
      if (!mounted) rethrow;
      // Red (3xx/4xx) bu istegin islenmedigini, anahtar cakismasi onceki
      // gonderimin kayitli oldugunu gosterir. Kalaninda sonuc bilinmez;
      // cozumlenemeyen 2xx yanitinda satis islenmistir.
      final durumKodu = hata.response?.statusCode ?? 0;
      final ret = durumKodu >= 300 && durumKodu < 500;
      final String baslik;
      var mesaj = _hataMesaji(hata, kayittan: !ilkGonderim);
      if (_hataKodu(hata) == 'SATIS_IDEMPOTENCY_CONFLICT') {
        baslik = 'Önceki gönderim sunucuda kayıtlı';
      } else if (ret) {
        baslik = !ilkGonderim
            ? 'Yeniden gönderim reddedildi'
            : taslak
            ? 'Taslak kaydedilemedi'
            : 'Satış tamamlanamadı';
      } else {
        baslik = taslak
            ? 'Taslağın sonucu bilinmiyor'
            : 'Satışın sonucu bilinmiyor';
        mesaj = 'Sunucuya bağlanılamadı veya geçerli yanıt gelmedi.';
      }
      if (ilkGonderim && ret) {
        await _kaydiSil(kayit, ilkGonderim: true);
      } else {
        _kartaAl(kayit, ilkGonderim: ilkGonderim);
      }
      if (!mounted) return;
      setState(
        () => _uyari = (baslik: baslik, mesaj: mesaj, tur: TupUyariTuru.hata),
      );
    }
  }

  /// Istek ya formda ya kartta durur; ikisinde birden kalirsa iki ayri
  /// anahtarla iki kez gonderilebilir.
  void _kartaAl(BekleyenGonderim kayit, {required bool ilkGonderim}) {
    setState(() {
      _bekleyen = kayit;
      if (ilkGonderim) _yeniSatis();
    });
  }

  /// Silinemeyen kayit yeni satisi engeller; nedeni gorunsun ve
  /// kapatilabilsin diye karta gecer.
  Future<void> _kaydiSil(
    BekleyenGonderim kayit, {
    required bool ilkGonderim,
  }) async {
    try {
      await widget.bekleyenler.sil(kayit.idempotencyKey);
    } on Object {
      if (mounted) _kartaAl(kayit, ilkGonderim: ilkGonderim);
      return;
    }
    if (mounted) setState(() => _bekleyen = null);
  }

  Future<void> _kaydiKapat(BekleyenGonderim kayit) async {
    if (_mesgul) return;
    final onay = await showDialog<bool>(
      context: context,
      builder: (context) => AlertDialog(
        title: const Text('Kayıt kapatılsın mı?'),
        content: const Text(
          'Bu kayıt sunucuya işlenmiş olabilir. Kapatırsanız buradan yeniden '
          'gönderilemez; aynı satışı baştan girmek ikinci kayıt '
          'oluşturabilir. Önce satış kayıtlarını kontrol edin.',
        ),
        actions: [
          TextButton(
            onPressed: () => Navigator.pop(context, false),
            child: const Text('Vazgeç'),
          ),
          FilledButton(
            onPressed: () => Navigator.pop(context, true),
            child: const Text('Kapat'),
          ),
        ],
      ),
    );
    if (onay != true || !mounted) return;
    setState(() => _gonderiliyor = true);
    var kapandi = true;
    try {
      await widget.bekleyenler.kapat(kayit.idempotencyKey);
    } on Object {
      kapandi = false;
    }
    if (!mounted) return;
    setState(() {
      _gonderiliyor = false;
      if (kapandi) _bekleyen = null;
      _uyari = kapandi
          ? null
          : (
              baslik: 'Kayıt kapatılamadı',
              mesaj: 'Bu cihaza yazılamadı; yeniden deneyin.',
              tur: TupUyariTuru.hata,
            );
    });
  }

  /// Yeni satis intent'i: form sifirlanir ve yeni idempotency anahtari
  /// uretilir (onceki istegin anahtari yeni satista kullanilmaz).
  void _yeniSatis() {
    _satisAnahtari = idempotencyAnahtariUret();
    _kalemler.clear();
    _musteri = null;
    _cariOzet = null;
    _musteriAdaylari = const [];
    _musteriArama.clear();
    _indirim.clear();
    _indirimGerekcesi.clear();
    for (final d in _parcaliDenetleyicileri.values) {
      d.clear();
    }
  }

  /// Ag hatasinda satis intent'ini outbox zarfi olarak kalici kuyruga
  /// yazar (§3 `satis-tamamla`/`satis-taslak-olustur` Acik). Pending
  /// etkili: belge olusmus gosterilmez; sonuc Senkron/Conflict Review
  /// akisinda izlenir.
  Future<void> _offlineKuyrugaAl(
    BekleyenGonderim kayit, {
    required bool taslak,
    required bool ilkGonderim,
  }) async {
    final baglam = widget.senkron!;
    final KomutUretimSonuc sonuc;
    try {
      sonuc = await baglam.uretici.urete(
        komutTipi: taslak ? 'satis-taslak-olustur' : 'satis-tamamla',
        actorKullaniciId: kayit.kullaniciId,
        idempotencyKey: kayit.idempotencyKey,
        payloadJson: kayit.istekJson,
      );
    } on Object {
      if (!mounted) rethrow;
      _kartaAl(kayit, ilkGonderim: ilkGonderim);
      setState(
        () => _uyari = (
          baslik: taslak
              ? 'Taslak kuyruğa alınamadı'
              : 'Satış kuyruğa alınamadı',
          mesaj: 'Sunucudan yanıt gelmedi ve senkron kuyruğuna yazılamadı.',
          tur: TupUyariTuru.hata,
        ),
      );
      return;
    }
    // Istegi artik zarf tasir; kayit kalirsa ayni satis iki yerden izlenir.
    if (sonuc is KomutKuyrugaAlindi) {
      await _kaydiSil(kayit, ilkGonderim: ilkGonderim);
    }
    if (!mounted) return;
    switch (sonuc) {
      case KomutKuyrugaAlindi():
        unawaited(
          baglam.koordinator
              ?.senkronize(tenantId: baglam.tenantId, cihazId: baglam.cihazId)
              .then((rapor) {
                // §5: kalici sira boslugu sessiz kalmaz — KAYIP_KOMUT.
                if (!mounted ||
                    rapor.kayipSiralar.isEmpty ||
                    rapor.durum == SyncDurumu.zatenCalisiyor) {
                  return;
                }
                setState(
                  () => _uyari = (
                    baslik: 'KAYIP_KOMUT',
                    mesaj:
                        '${rapor.kayipSiralar.length} komut sunucuda '
                        'karşılık bulamadı; Senkron/Conflict Review '
                        'ekranından kontrol edin.',
                    tur: TupUyariTuru.hata,
                  ),
                );
              }),
        );
        setState(() {
          _uyari = (
            baslik: 'Çevrimdışı kuyruğa alındı',
            mesaj: taslak
                ? 'Taslak senkron kuyruğuna yazıldı; sunucu kararı bekleniyor.'
                : 'Satış senkron kuyruğuna yazıldı; belge henüz '
                      'oluşmadı — durum Senkron ekranından izlenir.',
            tur: TupUyariTuru.bilgi,
          );
          if (ilkGonderim) _yeniSatis();
        });
      case KomutKapali():
        _kartaAl(kayit, ilkGonderim: ilkGonderim);
        setState(
          () => _uyari = (
            baslik: null,
            mesaj: 'Bu komut çevrimdışı üretilemez; bağlanınca deneyin.',
            tur: TupUyariTuru.hata,
          ),
        );
    }
  }

  // ---------- gorunum ----------

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      backgroundColor: TupRenkler.tuval,
      body: Column(
        children: [
          _ustCubuk(),
          Expanded(
            child: Row(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                _yanMenu(),
                Expanded(child: _calismaAlani()),
              ],
            ),
          ),
        ],
      ),
    );
  }

  Widget _ustCubuk() {
    return Container(
      height: 72,
      padding: const EdgeInsets.symmetric(horizontal: 24),
      color: TupRenkler.yuzey,
      child: Row(
        children: [
          Container(
            width: 40,
            height: 40,
            decoration: BoxDecoration(
              color: _marka,
              borderRadius: BorderRadius.circular(12),
            ),
            alignment: Alignment.center,
            child: const Text(
              'TB',
              style: TextStyle(
                color: Colors.white,
                fontSize: 14,
                fontWeight: FontWeight.w500,
              ),
            ),
          ),
          const SizedBox(width: 12),
          Expanded(
            child: Column(
              mainAxisAlignment: MainAxisAlignment.center,
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                const Text(
                  'TüpBayi',
                  style: TextStyle(
                    fontSize: 18,
                    fontWeight: FontWeight.w600,
                    color: TupRenkler.metin,
                  ),
                ),
                Text(
                  switch (_kasa) {
                    final kasa? => _kasaEtiketi(kasa),
                    null when _yukleniyor || _yuklemeHatasi != null => '',
                    null when _kasalar.isEmpty => 'Kasa tanımlı değil',
                    null => 'Kasa seçilmedi',
                  },
                  maxLines: 1,
                  overflow: TextOverflow.ellipsis,
                  style: const TextStyle(
                    fontSize: 12,
                    color: TupRenkler.ikincilMetin,
                  ),
                ),
              ],
            ),
          ),
          _cip('SİSTEM AKTİF', zemin: _yesilZemin, metin: _yesil),
          const SizedBox(width: 10),
          TextButton.icon(
            onPressed: _mesgul ? null : _cikisYap,
            icon: const Icon(Icons.logout, size: 18),
            label: const Text('Çıkış'),
          ),
        ],
      ),
    );
  }

  Widget _yanMenu() {
    const ogeler = [
      ('POS', Icons.credit_card, true),
      ('Müşteri', Icons.person_outline, false),
      ('Stok', Icons.inventory_2_outlined, false),
      ('Sipariş', Icons.phone_outlined, false),
      ('Filo', Icons.local_shipping_outlined, false),
      ('Kasa', Icons.payments_outlined, false),
      ('Rapor', Icons.bar_chart_outlined, false),
      ('Ayarlar', Icons.settings_outlined, false),
    ];
    return Container(
      width: 104,
      padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 16),
      decoration: const BoxDecoration(
        gradient: LinearGradient(
          colors: [Color(0xFF1B1840), Color(0xFF312A6E)],
        ),
      ),
      child: Column(
        spacing: 6,
        children: [
          for (final (ad, ikon, aktif) in ogeler)
            Container(
              width: 84,
              height: 58,
              decoration: BoxDecoration(
                color: aktif ? _marka : null,
                borderRadius: BorderRadius.circular(10),
              ),
              child: Column(
                mainAxisAlignment: MainAxisAlignment.center,
                spacing: 4,
                children: [
                  Icon(ikon, size: 20, color: Colors.white),
                  Text(
                    ad,
                    style: const TextStyle(fontSize: 12, color: Colors.white),
                  ),
                ],
              ),
            ),
        ],
      ),
    );
  }

  Widget _calismaAlani() {
    if (_yukleniyor) {
      return const Center(child: CircularProgressIndicator(color: _marka));
    }
    if (_yuklemeHatasi != null) {
      return Center(
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            SizedBox(
              width: 360,
              child: TupUyariBant(
                baslik: 'POS verileri yüklenemedi',
                mesaj: _yuklemeHatasi!,
              ),
            ),
            const SizedBox(height: 12),
            FilledButton(
              onPressed: () {
                setState(() {
                  _yukleniyor = true;
                  _yuklemeHatasi = null;
                });
                _yukle();
              },
              child: const Text('Yeniden dene'),
            ),
          ],
        ),
      );
    }

    return Padding(
      padding: const EdgeInsets.all(20),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        spacing: 16,
        children: [
          Row(
            children: [
              const Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      'Ödeme ve Satış Tamamlama',
                      style: TextStyle(
                        fontSize: 24,
                        fontWeight: FontWeight.w600,
                        color: TupRenkler.metin,
                      ),
                    ),
                    Text(
                      'Satışı tamamlayın, depozito işlemini doğrulayın ve '
                      'ödeme yöntemini seçin.',
                      style: TextStyle(
                        fontSize: 14,
                        color: TupRenkler.ikincilMetin,
                      ),
                    ),
                  ],
                ),
              ),
              if (_sonBelgeNo != null)
                _cip(_sonBelgeNo!, zemin: _cipZemin, metin: _cipMetin),
            ],
          ),
          // Alcak pencereye ikisi birden sigmaz; once kullanicinin kendi
          // kaydi gorunur.
          if (_bekleyen case final kayit?)
            _bekleyenKarti(kayit)
          else if (_baskasininKaydiVar)
            const TupUyariBant(
              mesaj:
                  'Bu cihazda başka bir kullanıcının sonucu bilinmeyen kaydı '
                  'var; kendi hesabıyla giriş yapınca sonuçlandırabilir.',
              tur: TupUyariTuru.bilgi,
            ),
          Expanded(
            // Gonderim surerken satis kilitlidir: ekrandaki tutar gonderilen
            // govdeden farklilasamaz. Tiklama ve klavye birlikte kapanir.
            child: ExcludeFocus(
              excluding: _gonderiliyor,
              child: AbsorbPointer(
                absorbing: _gonderiliyor,
                child: LayoutBuilder(
                  builder: (context, kisit) {
                    // Figma 7:609 olcusu 470; sigmadiginda uc kart
                    // genisligi esit paylasir.
                    final genislik = ((kisit.maxWidth - 2 * 16) / 3).clamp(
                      0.0,
                      470.0,
                    );
                    return Row(
                      crossAxisAlignment: CrossAxisAlignment.stretch,
                      spacing: 16,
                      children: [
                        SizedBox(width: genislik, child: _urunlerKarti()),
                        SizedBox(width: genislik, child: _odemeKarti()),
                        Expanded(child: _musteriKarti()),
                      ],
                    );
                  },
                ),
              ),
            ),
          ),
        ],
      ),
    );
  }

  // ----- kartlar -----

  /// Icerigi okunamayan kayit null doner: gonderilemez ama kapatilabilir.
  static SatisTamamlamaIstegi? _istekCoz(BekleyenGonderim kayit) {
    try {
      return SatisTamamlamaIstegi.fromJson(
        jsonDecode(kayit.istekJson) as Map<String, dynamic>,
      );
    } on Object {
      return null;
    }
  }

  static String _kayitOzeti(
    BekleyenGonderim kayit,
    SatisTamamlamaIstegi istek,
  ) {
    double tutar(ParaTutari? para) =>
        para == null ? 0 : sunucuTutariCoz(para.tutar) ?? 0;
    String iki(int sayi) => sayi.toString().padLeft(2, '0');
    final ozet = posOzetHesapla(
      [
        for (final kalem in istek.kalemler)
          PosKalem(
            tupTuruId: kalem.tupTuruId,
            ad: '',
            birimFiyat: tutar(kalem.birimFiyat),
            miktar: kalem.miktar,
            bosIade: kalem.bosIadeMiktari ?? 0,
            depozitoBirim: tutar(kalem.depozitoBirimTutari),
          ),
      ],
      tutar(istek.indirimTutari),
      const [],
    );
    final an = kayit.olusturmaZamani;
    return '${iki(an.day)}.${iki(an.month)} ${iki(an.hour)}:${iki(an.minute)}'
        ' • ${istek.kalemler.length} kalem • ${paraGoster(ozet.genelToplam)}';
  }

  Widget _bekleyenKarti(BekleyenGonderim kayit) {
    final istek = _istekCoz(kayit);
    return Container(
      padding: const EdgeInsets.all(12),
      decoration: BoxDecoration(
        color: TupRenkler.bilgiZemini,
        border: Border.all(color: TupRenkler.bilgiMetni),
        borderRadius: BorderRadius.circular(12),
      ),
      child: Row(
        spacing: 12,
        children: [
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              spacing: 2,
              children: [
                Text(
                  istek?.taslak ?? false
                      ? 'Sonucu bilinmeyen taslak'
                      : 'Sonucu bilinmeyen satış',
                  style: const TextStyle(
                    fontSize: 14,
                    fontWeight: FontWeight.w600,
                    color: TupRenkler.bilgiMetni,
                  ),
                ),
                if (istek != null)
                  Text(
                    _kayitOzeti(kayit, istek),
                    style: const TextStyle(
                      fontSize: 14,
                      color: TupRenkler.metin,
                    ),
                  ),
                Text(
                  istek == null
                      ? 'Kaydın içeriği okunamadı; sunucuya işlenmiş olabilir. '
                            'Satış kayıtlarını kontrol edip kapatın.'
                      : 'Kayıt sunucuya işlenmiş olabilir; baştan girmeyin. '
                            'Yeniden göndermek ikinci kayıt oluşturmaz.',
                  style: const TextStyle(
                    fontSize: 13,
                    color: TupRenkler.bilgiMetni,
                  ),
                ),
              ],
            ),
          ),
          OutlinedButton(
            onPressed: _mesgul ? null : () => _kaydiKapat(kayit),
            child: const Text('Kaydı kapat'),
          ),
          FilledButton(
            onPressed: _mesgul || istek == null
                ? null
                : () => _yenidenGonder(kayit),
            style: FilledButton.styleFrom(backgroundColor: _marka),
            child: const Text('Yeniden gönder'),
          ),
        ],
      ),
    );
  }

  Widget _kart({required String baslik, required List<Widget> icerik}) {
    return Container(
      padding: const EdgeInsets.all(18),
      decoration: BoxDecoration(
        color: TupRenkler.yuzey,
        border: Border.all(color: TupRenkler.kenarlik),
        borderRadius: BorderRadius.circular(16),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        spacing: 14,
        children: [
          Text(
            baslik,
            style: const TextStyle(
              fontSize: 18,
              fontWeight: FontWeight.w600,
              color: TupRenkler.metin,
            ),
          ),
          ...icerik,
        ],
      ),
    );
  }

  /// Kartin kalan yuksekligini doldurur; icerik sigmazsa kayar.
  Widget _kayanAlan(List<Widget> icerik) {
    return Expanded(
      child: SingleChildScrollView(
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          spacing: 14,
          children: icerik,
        ),
      ),
    );
  }

  Widget _urunlerKarti() {
    final ozet = _ozet;
    return _kart(
      baslik: 'Satış Ürünleri',
      icerik: [
        if (_aracLokasyonlar.length > 1)
          DropdownMenu<StokLokasyon>(
            initialSelection: _aracLokasyon,
            label: const Text('Satış aracı'),
            expandedInsets: EdgeInsets.zero,
            dropdownMenuEntries: [
              for (final lokasyon in _aracLokasyonlar)
                DropdownMenuEntry(
                  value: lokasyon,
                  label: lokasyon.aracId ?? lokasyon.stokLokasyonId,
                ),
            ],
            onSelected: (lokasyon) => setState(() => _aracLokasyon = lokasyon),
          )
        else if (_aracLokasyonlar.isEmpty)
          const Text(
            'Araç lokasyonu tanımlı değil; satış tamamlanamaz.',
            style: TextStyle(fontSize: 13, color: TupRenkler.hataMetni),
          ),
        if (_kasalar.length > 1)
          DropdownMenu<Kasa>(
            initialSelection: _kasa,
            label: const Text('Kasa'),
            // Windows'ta yazilabilir; yazilan ad secimi degistirmez.
            requestFocusOnTap: false,
            expandedInsets: EdgeInsets.zero,
            dropdownMenuEntries: [
              for (final kasa in _kasalar)
                DropdownMenuEntry(value: kasa, label: _kasaEtiketi(kasa)),
            ],
            onSelected: (kasa) => setState(() => _kasa = kasa),
          ),
        if (_turler.isNotEmpty)
          ConstrainedBox(
            // Masaustunde dort satir ve besincinin yarisi: kalan turlerin
            // kaydirinca gorunecegi belli olur.
            constraints: const BoxConstraints(maxHeight: 184),
            child: SingleChildScrollView(
              child: Wrap(
                spacing: 8,
                runSpacing: 8,
                children: [
                  for (final tur in _turler)
                    ActionChip(
                      label: Text('+ ${tur.ad}'),
                      onPressed: () => _kalemEkle(tur),
                    ),
                ],
              ),
            ),
          ),
        Expanded(
          child: _kalemler.isEmpty
              ? const Center(
                  child: Text(
                    'Satışa ürün eklemek için üstteki listeden seçin.',
                    style: TextStyle(
                      fontSize: 14,
                      color: TupRenkler.ikincilMetin,
                    ),
                  ),
                )
              : ListView(
                  children: [
                    for (final kalem in _kalemler) _kalemKarti(kalem),
                    const SizedBox(height: 8),
                    if (ozet.bos > 0)
                      _kalemSatiri(
                        'Boş Tüp İadesi',
                        '${ozet.bos} EMPTY',
                        'Parasal etki yok',
                      ),
                    if (ozet.depozito > 0)
                      _kalemSatiri(
                        'Depozito',
                        '${_kalemler.fold(0, (t, k) => t + k.yeniGovde)} yeni gövde',
                        paraGoster(ozet.depozito),
                      ),
                  ],
                ),
        ),
        const Text(
          'Not: EMPTY iadesi otomatik parasal indirim değildir.',
          style: TextStyle(fontSize: 12, color: _notMetin),
        ),
      ],
    );
  }

  Widget _kalemSatiri(String baslik, String alt, String deger) {
    return Container(
      margin: const EdgeInsets.only(bottom: 8),
      padding: const EdgeInsets.all(12),
      decoration: BoxDecoration(
        color: const Color(0xFFF8FAFC),
        borderRadius: BorderRadius.circular(12),
      ),
      child: Row(
        children: [
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  baslik,
                  style: const TextStyle(
                    fontSize: 14,
                    fontWeight: FontWeight.w500,
                    color: TupRenkler.metin,
                  ),
                ),
                Text(
                  alt,
                  style: const TextStyle(
                    fontSize: 12,
                    color: TupRenkler.ikincilMetin,
                  ),
                ),
              ],
            ),
          ),
          Text(
            deger,
            style: const TextStyle(
              fontSize: 14,
              fontWeight: FontWeight.w500,
              color: TupRenkler.metin,
            ),
          ),
        ],
      ),
    );
  }

  Widget _kalemKarti(PosKalem kalem) {
    final fiyat = _fiyatDenetleyicileri[kalem.tupTuruId]!;
    final depozito = _depozitoDenetleyicileri[kalem.tupTuruId]!;
    return Container(
      margin: const EdgeInsets.only(bottom: 8),
      padding: const EdgeInsets.all(12),
      decoration: BoxDecoration(
        color: const Color(0xFFF8FAFC),
        borderRadius: BorderRadius.circular(12),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        spacing: 8,
        children: [
          Row(
            children: [
              Expanded(
                child: Text(
                  kalem.ad,
                  style: const TextStyle(
                    fontSize: 14,
                    fontWeight: FontWeight.w500,
                    color: TupRenkler.metin,
                  ),
                ),
              ),
              Text(
                paraGoster(kalem.tutar),
                style: const TextStyle(
                  fontSize: 14,
                  fontWeight: FontWeight.w500,
                  color: TupRenkler.metin,
                ),
              ),
              IconButton(
                onPressed: () => _kalemKaldir(kalem),
                icon: const Icon(Icons.close, size: 18),
                tooltip: 'Kaldır',
              ),
            ],
          ),
          Wrap(
            spacing: 16,
            children: [
              _adimlayici(
                etiket: 'FULL',
                deger: kalem.miktar,
                azalttiginda: kalem.miktar > 1
                    ? () => setState(() {
                        kalem.miktar--;
                        if (kalem.bosIade > kalem.miktar) {
                          kalem.bosIade = kalem.miktar;
                        }
                      })
                    : null,
                arttirdiginda: () => setState(() => kalem.miktar++),
              ),
              _adimlayici(
                etiket: 'EMPTY',
                deger: kalem.bosIade,
                azalttiginda: kalem.bosIade > 0
                    ? () => setState(() => kalem.bosIade--)
                    : null,
                arttirdiginda: kalem.bosIade < kalem.miktar
                    ? () => setState(() => kalem.bosIade++)
                    : null,
              ),
            ],
          ),
          Row(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Expanded(
                child: _miniAlan(
                  etiket: 'Birim fiyat ₺',
                  denetleyici: fiyat,
                  hata: _tutarHatasi(fiyat.text, zorunlu: true),
                  degistiginde: (deger) =>
                      kalem.birimFiyat = paraCoz(deger) ?? 0,
                ),
              ),
              const SizedBox(width: 8),
              Expanded(
                child: _miniAlan(
                  etiket: 'Depozito/brm ₺',
                  denetleyici: depozito,
                  hata: _tutarHatasi(depozito.text),
                  degistiginde: (deger) =>
                      kalem.depozitoBirim = paraCoz(deger) ?? 0,
                ),
              ),
            ],
          ),
        ],
      ),
    );
  }

  Widget _adimlayici({
    required String etiket,
    required int deger,
    VoidCallback? azalttiginda,
    VoidCallback? arttirdiginda,
  }) {
    return Row(
      mainAxisSize: MainAxisSize.min,
      children: [
        Text(etiket, style: const TextStyle(fontSize: 12)),
        const SizedBox(width: 8),
        IconButton(
          onPressed: azalttiginda,
          icon: const Icon(Icons.remove_circle_outline, size: 20),
          visualDensity: VisualDensity.compact,
        ),
        SizedBox(
          width: 28,
          child: Text(
            '$deger',
            textAlign: TextAlign.center,
            style: const TextStyle(
              fontSize: 14,
              fontWeight: FontWeight.w600,
              color: TupRenkler.metin,
            ),
          ),
        ),
        IconButton(
          onPressed: arttirdiginda,
          icon: const Icon(Icons.add_circle_outline, size: 20),
          visualDensity: VisualDensity.compact,
        ),
      ],
    );
  }

  Widget _miniAlan({
    required String etiket,
    required TextEditingController denetleyici,
    String? hata,
    ValueChanged<String>? degistiginde,
  }) {
    return SizedBox(
      height: hata == null ? 36 : null,
      child: TextField(
        controller: denetleyici,
        keyboardType: const TextInputType.numberWithOptions(decimal: true),
        onChanged: (deger) {
          degistiginde?.call(deger);
          setState(() {});
        },
        decoration: InputDecoration(
          labelText: etiket,
          labelStyle: const TextStyle(fontSize: 11),
          errorText: hata,
          errorStyle: const TextStyle(fontSize: 11),
          isDense: true,
          contentPadding: const EdgeInsets.symmetric(
            horizontal: 10,
            vertical: 8,
          ),
          border: OutlineInputBorder(borderRadius: BorderRadius.circular(8)),
        ),
        style: const TextStyle(fontSize: 13),
      ),
    );
  }

  Widget _odemeKarti() {
    final ozet = _ozet;
    final odenen = _odenen;
    return _kart(
      baslik: 'Ödeme Yöntemi',
      icerik: [
        _kayanAlan([
          Wrap(
            spacing: 8,
            runSpacing: 8,
            children: [
              for (final (yontem, etiket) in [
                (_Yontem.nakit, 'Nakit'),
                (_Yontem.kart, 'Kart'),
                (_Yontem.banka, 'Banka'),
                (_Yontem.cari, 'Cari'),
                (_Yontem.parcali, 'Parçalı'),
              ])
                ChoiceChip(
                  label: Text(etiket),
                  selected: _yontem == yontem,
                  selectedColor: _marka,
                  backgroundColor: _cipZemin,
                  labelStyle: TextStyle(
                    fontSize: 12,
                    fontWeight: FontWeight.w600,
                    color: _yontem == yontem ? Colors.white : _cipMetin,
                  ),
                  onSelected: (_) => setState(() => _yontem = yontem),
                ),
            ],
          ),
          if (_yontem == _Yontem.parcali)
            Column(
              spacing: 8,
              children: [
                for (final giris in _parcaliDenetleyicileri.entries)
                  Row(
                    children: [
                      Expanded(child: Text(_odemeTuruEtiketi(giris.key))),
                      SizedBox(
                        width: 120,
                        child: _miniAlan(
                          etiket: 'Tutar ₺',
                          denetleyici: giris.value,
                          hata: _tutarHatasi(giris.value.text),
                        ),
                      ),
                    ],
                  ),
              ],
            )
          else
            _kalemSatiri(_yontemEtiketi(), '', paraGoster(ozet.genelToplam)),
          Row(
            spacing: 10,
            children: [
              _kpi(
                'Toplam Ödenen',
                paraGoster(odenen),
                alt: odenen >= ozet.genelToplam && ozet.genelToplam > 0
                    ? 'Tamamlandı'
                    : 'Eksik',
                renk: _yesil,
              ),
              _kpi(
                'Kalan',
                paraGoster(ozet.genelToplam - odenen),
                alt: 'Kalan tutar',
                renk: _marka,
              ),
            ],
          ),
        ]),
      ],
    );
  }

  String _yontemEtiketi() => switch (_yontem) {
    _Yontem.nakit => 'Nakit',
    _Yontem.kart => 'Kart',
    _Yontem.banka => 'Banka',
    _Yontem.cari => 'Cari',
    _Yontem.parcali => 'Parçalı',
  };

  String _odemeTuruEtiketi(SatisOdemeTuru tur) => switch (tur) {
    SatisOdemeTuru.NAKIT => 'Nakit',
    SatisOdemeTuru.KART => 'Kart',
    SatisOdemeTuru.BANKA => 'Banka',
    SatisOdemeTuru.CARI => 'Cari',
    _ => tur.name,
  };

  Widget _kpi(
    String baslik,
    String deger, {
    required String alt,
    required Color renk,
  }) {
    return Expanded(
      child: Container(
        padding: const EdgeInsets.all(16),
        decoration: BoxDecoration(
          color: TupRenkler.yuzey,
          border: Border.all(color: TupRenkler.kenarlik),
          borderRadius: BorderRadius.circular(16),
        ),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(
              baslik,
              style: const TextStyle(
                fontSize: 12,
                fontWeight: FontWeight.w600,
                color: TupRenkler.ikincilMetin,
              ),
            ),
            // Dar kartta tutar satir ortasindan bolunmez, kuculur.
            FittedBox(
              fit: BoxFit.scaleDown,
              child: Text(
                deger,
                style: TextStyle(
                  fontSize: 24,
                  fontWeight: FontWeight.w600,
                  color: renk,
                ),
              ),
            ),
            Text(
              alt,
              style: const TextStyle(
                fontSize: 12,
                color: TupRenkler.ikincilMetin,
              ),
            ),
          ],
        ),
      ),
    );
  }

  Widget _musteriKarti() {
    final ozet = _ozet;
    return _kart(
      baslik: _musteri == null ? 'Müşteri' : _musteri!.ad,
      icerik: [
        // Uyari ve dugmeler kaymaz: alcak pencerede de satis tamamlanabilir
        // ve engelin nedeni gorunur.
        _kayanAlan([
          Row(
            children: [
              Expanded(
                child: SizedBox(
                  height: 40,
                  child: TextField(
                    controller: _musteriArama,
                    keyboardType: TextInputType.phone,
                    onSubmitted: (_) => _musteriAra(),
                    decoration: InputDecoration(
                      hintText: 'Telefon ile müşteri ara',
                      isDense: true,
                      contentPadding: const EdgeInsets.symmetric(
                        horizontal: 12,
                        vertical: 10,
                      ),
                      border: OutlineInputBorder(
                        borderRadius: BorderRadius.circular(10),
                      ),
                    ),
                  ),
                ),
              ),
              const SizedBox(width: 8),
              FilledButton(
                onPressed: _musteriAriyor ? null : _musteriAra,
                style: FilledButton.styleFrom(backgroundColor: _marka),
                child: const Text('Ara'),
              ),
            ],
          ),
          if (_musteriAriyor)
            const LinearProgressIndicator(color: _marka)
          else if (_musteriAdaylari.isNotEmpty)
            ConstrainedBox(
              constraints: const BoxConstraints(maxHeight: 160),
              // ListTile murekkebi kartin renkli zemini altinda kalmasin.
              child: Material(
                type: MaterialType.transparency,
                child: ListView(
                  shrinkWrap: true,
                  children: [
                    for (final aday in _musteriAdaylari)
                      ListTile(
                        dense: true,
                        title: Text(aday.ad),
                        subtitle: Text(aday.telefon),
                        onTap: () => _musteriSec(aday),
                      ),
                  ],
                ),
              ),
            ),
          if (_musteri != null) ...[
            Text(
              _cariOzet == null
                  ? 'Cari durum doğrulanamadı'
                  : 'Cari: ${_paraMetin(_cariOzet!.acikBakiye)}'
                        '${_cariOzet!.krediLimiti == null ? '' : ' • Limit: ${_paraMetin(_cariOzet!.krediLimiti!)}'}'
                        '${_kullanilabilir == null ? '' : ' • Kullanılabilir: ${paraGoster(_kullanilabilir!)}'}',
              style: const TextStyle(
                fontSize: 14,
                color: TupRenkler.ikincilMetin,
              ),
            ),
            Align(
              alignment: Alignment.centerLeft,
              child: TextButton(
                onPressed: () => setState(() {
                  _musteri = null;
                  _cariOzet = null;
                }),
                child: const Text('Müşteri seçimini kaldır'),
              ),
            ),
          ],
          if (ozet.dolu > 0 || ozet.bos > 0) _degisimKutusu(ozet),
          _tutarOzeti(ozet),
          ..._durumBantlari(ozet),
        ]),
        if (_uyari != null)
          TupUyariBant(
            baslik: _uyari!.baslik,
            mesaj: _uyari!.mesaj,
            tur: _uyari!.tur,
          ),
        Row(
          children: [
            Expanded(
              child: OutlinedButton(
                onPressed: _mesgul ? null : () => _gonder(taslak: true),
                style: OutlinedButton.styleFrom(
                  minimumSize: const Size(0, 44),
                  padding: const EdgeInsets.symmetric(horizontal: 8),
                  shape: RoundedRectangleBorder(
                    borderRadius: BorderRadius.circular(12),
                  ),
                ),
                child: const FittedBox(
                  fit: BoxFit.scaleDown,
                  child: Text('Taslağa Kaydet'),
                ),
              ),
            ),
            const SizedBox(width: 10),
            Expanded(
              flex: 2,
              child: FilledButton(
                onPressed: _mesgul ? null : () => _gonder(taslak: false),
                style: FilledButton.styleFrom(
                  backgroundColor: _marka,
                  minimumSize: const Size(0, 44),
                  shape: RoundedRectangleBorder(
                    borderRadius: BorderRadius.circular(12),
                  ),
                ),
                child: _gonderiliyor
                    ? const SizedBox.square(
                        dimension: 18,
                        child: CircularProgressIndicator(
                          strokeWidth: 2,
                          color: Colors.white,
                        ),
                      )
                    : const Text('Satışı Tamamla'),
              ),
            ),
          ],
        ),
      ],
    );
  }

  double? get _kullanilabilir {
    final ozet = _cariOzet;
    if (ozet?.krediLimiti == null) return null;
    final limit = sunucuTutariCoz(ozet!.krediLimiti!.tutar);
    final bakiye = sunucuTutariCoz(ozet.acikBakiye.tutar);
    return limit == null || bakiye == null ? null : limit - bakiye;
  }

  String _paraMetin(ParaTutari para) {
    final deger = sunucuTutariCoz(para.tutar);
    return deger == null ? 'okunamadı' : paraGoster(deger);
  }

  Widget _degisimKutusu(PosOzet ozet) {
    return Container(
      padding: const EdgeInsets.all(14),
      decoration: BoxDecoration(
        border: Border.all(color: TupRenkler.kenarlik),
        borderRadius: BorderRadius.circular(16),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          const Text(
            'Tüp Değişimi',
            style: TextStyle(
              fontSize: 18,
              fontWeight: FontWeight.w600,
              color: TupRenkler.metin,
            ),
          ),
          Text(
            '${ozet.bos} EMPTY → ${ozet.dolu} FULL   •   '
            '${_kalemler.fold(0, (t, k) => t + k.yeniGovde)} yeni gövde   •   '
            '${ozet.depozito > 0 ? 'Depozito uygulanır' : 'Depozito yok'}',
            style: const TextStyle(
              fontSize: 14,
              color: TupRenkler.ikincilMetin,
            ),
          ),
        ],
      ),
    );
  }

  Widget _tutarOzeti(PosOzet ozet) {
    return Container(
      key: _tutarOzetiAnahtari,
      padding: const EdgeInsets.all(14),
      decoration: BoxDecoration(
        border: Border.all(color: TupRenkler.kenarlik),
        borderRadius: BorderRadius.circular(16),
      ),
      child: Column(
        spacing: 6,
        children: [
          _ozetSatiri('Ürün Ara Toplamı', paraGoster(ozet.araToplam)),
          Row(
            children: [
              const Expanded(
                child: Text(
                  'İndirim',
                  style: TextStyle(fontSize: 14, color: TupRenkler.metin),
                ),
              ),
              SizedBox(
                width: 110,
                child: _miniAlan(
                  etiket: '₺',
                  denetleyici: _indirim,
                  hata: _tutarHatasi(_indirim.text),
                ),
              ),
            ],
          ),
          if (ozet.indirim > 0)
            _miniAlan(
              etiket: 'İndirim gerekçesi',
              denetleyici: _indirimGerekcesi,
            ),
          _ozetSatiri('Depozito', paraGoster(ozet.depozito)),
          const Divider(height: 16),
          Row(
            children: [
              const Expanded(
                child: Text(
                  'Genel Toplam',
                  style: TextStyle(
                    fontSize: 18,
                    fontWeight: FontWeight.w600,
                    color: TupRenkler.metin,
                  ),
                ),
              ),
              Text(
                paraGoster(ozet.genelToplam),
                style: const TextStyle(
                  fontSize: 24,
                  fontWeight: FontWeight.w600,
                  color: _marka,
                ),
              ),
            ],
          ),
        ],
      ),
    );
  }

  Widget _ozetSatiri(String etiket, String deger) {
    return Row(
      children: [
        Expanded(
          child: Text(
            etiket,
            style: const TextStyle(fontSize: 14, color: TupRenkler.metin),
          ),
        ),
        Text(
          deger,
          style: const TextStyle(
            fontSize: 14,
            fontWeight: FontWeight.w500,
            color: TupRenkler.metin,
          ),
        ),
      ],
    );
  }

  List<Widget> _durumBantlari(PosOzet ozet) {
    return [
      if (_cariOzet != null)
        _bant('Kredi limiti kontrol edildi', _yesilZemin, _yesil),
      if (ozet.depozito > 0)
        _bant('Bu satışta depozito alınacak', _bilgiZemin, _marka),
    ];
  }

  Widget _bant(String mesaj, Color zemin, Color metin) {
    return Container(
      width: double.infinity,
      padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 10),
      decoration: BoxDecoration(
        color: zemin,
        borderRadius: BorderRadius.circular(12),
      ),
      child: Text(
        mesaj,
        style: TextStyle(
          fontSize: 14,
          fontWeight: FontWeight.w500,
          color: metin,
        ),
      ),
    );
  }

  Widget _cip(String icerik, {required Color zemin, required Color metin}) {
    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 7),
      decoration: BoxDecoration(
        color: zemin,
        borderRadius: BorderRadius.circular(999),
      ),
      child: Text(
        icerik,
        style: TextStyle(
          fontSize: 12,
          fontWeight: FontWeight.w600,
          color: metin,
        ),
      ),
    );
  }

  /// Sunucu disi yanitlarda `code` metin olmayabilir; uyariyi dusurmez.
  static String? _hataKodu(DioException hata) {
    final govde = hata.response?.data;
    final kod = govde is Map<String, dynamic> ? govde['code'] : null;
    return kod is String ? kod : null;
  }

  static String _kasaEtiketi(Kasa kasa) => '${kasa.subeAdi} • ${kasa.ad}';

  /// Sunucu Hata.code degerleri sabit mesajlara eslenir; sunucu mesaji
  /// gosterilmez (oturum kabugu kalibi). [kayittan] gonderilen istek
  /// ekrandaki secimlerle degismez.
  static String _hataMesaji(DioException hata, {bool kayittan = false}) {
    final kod = _hataKodu(hata);
    return switch (kod) {
      'STOK_YETERSIZ' => 'Araçta yeterli dolu tüp yok.',
      'SATIS_ODEME' => 'Ödeme toplamı satış tutarıyla uyuşmuyor.',
      'KREDI_LIMIT_ASIMI' =>
        'Cari kredi limiti aşıldı; yönetici onayı gerekir.',
      'SATIS_DEGISIM' => 'İade tüpü değişim politikasına uygun değil.',
      'SATIS_DEPOZITO' => 'Depozitolu satış için müşteri seçimi zorunlu.',
      'SATIS_FIYAT_YETKI' =>
        'İndirim veya fiyat değişikliği yönetici onayı gerektirir.',
      'SATIS_INDIRIM' => 'İndirim geçersiz: gerekçe veya tutar sınırı hatalı.',
      'SATIS_IDEMPOTENCY_CONFLICT' =>
        'Bu ekrandan gönderilen önceki kayıt sunucuda duruyor; son '
            'değişiklik kaydedilmedi. Satışı baştan girmeden önce kayıtları '
            'kontrol edin.',
      'KASA_YOK' || 'KASA_UYGUNSUZ' when kayittan =>
        'Kayıttaki kasa kullanılamıyor; ekranda başka kasa seçmek bu kaydı '
            'değiştirmez. Satış kayıtlarını kontrol edin; satış yoksa '
            'kaydı kapatıp baştan girin.',
      'KASA_YOK' || 'KASA_UYGUNSUZ' =>
        'Seçili kasa kullanılamıyor; başka bir kasa seçin veya ekranı '
            'yeniden açın.',
      'SATIS_DURUM' => 'Satış durumu bu işleme izin vermiyor.',
      'SATIS_YOK' => 'Satış kaydı bulunamadı.',
      'VALIDATION_FAILED' => 'İstek eksik veya hatalı.',
      'FORBIDDEN' => 'Bu işlem için yetkiniz yok.',
      null => 'Sunucuya bağlanılamadı; yeniden deneyin.',
      _ => 'İşlem tamamlanamadı (hata kodu: $kod).',
    };
  }
}
