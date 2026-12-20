import 'dart:async';

import 'package:material_ui/material_ui.dart';
import 'package:tup_sync/tup_sync.dart';

import '../senkron/conflict_review_ekrani.dart';
import 'kurye_modeli.dart';
import 'kurye_tema.dart';
import 'teslimat_detay_ekrani.dart';

enum _GorevFiltre { tumu, bekleyen, yolda }

/// Figma `32:37` Kurye/Görevler: hero + hizli tiles + gunun ozeti +
/// filtre chip'leri + gorev kartlari + alt bar.
class KuryeGorevlerEkrani extends StatefulWidget {
  const KuryeGorevlerEkrani({super.key, required this.akis, this.onCikis});

  final KuryeAkisModeli akis;
  final VoidCallback? onCikis;

  /// Tek kaynak: senkron baglami modelde yasar — ekran bandi/tile'ini
  /// `akis.senkron`'a gore kurar; iki kaynak tutmak baglamin bir
  /// yerde verilip digerinde unutulmasi yarisi dogurur (TBP-163).
  SenkronBaglami? get senkron => akis.senkron;

  @override
  State<KuryeGorevlerEkrani> createState() => _KuryeGorevlerEkraniState();
}

class _KuryeGorevlerEkraniState extends State<KuryeGorevlerEkrani> {
  _GorevFiltre _filtre = _GorevFiltre.tumu;

  @override
  void initState() {
    super.initState();
    unawaited(widget.akis.senkronDurumunuYenile());
  }

  List<KuryeGorev> get _gorunenGorevler => switch (_filtre) {
    _GorevFiltre.tumu => widget.akis.gorevler,
    _GorevFiltre.bekleyen =>
      widget.akis.gorevler
          .where((g) => g.durum == GorevAkisDurumu.bekliyor)
          .toList(),
    _GorevFiltre.yolda =>
      widget.akis.gorevler
          .where((g) => g.durum == GorevAkisDurumu.yolda)
          .toList(),
  };

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      backgroundColor: KuryeRenkler.tuval,
      body: Column(
        children: [
          _Hero(akis: widget.akis),
          if (widget.akis.kayipKomutVar)
            _KayipKomutBandi(
              adet: widget.akis.kayipSiralar.length,
              onTap: widget.senkron == null ? null : _conflictReviewAc,
            ),
          Expanded(
            child: ListView(
              padding: const EdgeInsets.all(16),
              children: [
                _HizliTiles(
                  onSenkron: widget.senkron == null ? null : _conflictReviewAc,
                ),
                const SizedBox(height: 14),
                const Text(
                  'Bugünün Özeti',
                  style: TextStyle(
                    color: KuryeRenkler.metin,
                    fontSize: 15,
                    fontWeight: FontWeight.w700,
                  ),
                ),
                const SizedBox(height: 10),
                _OzetGrid(akis: widget.akis),
                const SizedBox(height: 14),
                _FiltreChips(
                  secili: _filtre,
                  secildi: (f) => setState(() => _filtre = f),
                ),
                const SizedBox(height: 10),
                for (final gorev in _gorunenGorevler) ...[
                  _GorevKarti(gorev: gorev, ac: () => _teslimatiAc(gorev)),
                  const SizedBox(height: 10),
                ],
                if (_gorunenGorevler.isEmpty)
                  const Padding(
                    padding: EdgeInsets.symmetric(vertical: 40),
                    child: Center(
                      child: Text(
                        'Bu filtrede görev yok',
                        style: TextStyle(
                          color: KuryeRenkler.metinSoluk,
                          fontSize: 13,
                        ),
                      ),
                    ),
                  ),
              ],
            ),
          ),
          _AltBar(onCikis: widget.onCikis),
        ],
      ),
    );
  }

  Future<void> _teslimatiAc(KuryeGorev gorev) async {
    await Navigator.of(context).push(
      MaterialPageRoute<void>(
        builder: (_) => TeslimatDetayEkrani(akis: widget.akis, gorev: gorev),
      ),
    );
    unawaited(widget.akis.senkronDurumunuYenile());
    setState(() {});
  }

  Future<void> _conflictReviewAc() async {
    final senkron = widget.senkron!;
    // KAYIP_KOMUT bildirimi review'a tasindi — kullanici gordu, band kapanir.
    widget.akis.kayipBildirimiTuketildi();
    await Navigator.of(context).push(
      MaterialPageRoute<void>(
        builder: (_) => ConflictReviewEkrani(
          depo: senkron.depo,
          tenantId: senkron.tenantId,
          cihazId: senkron.cihazId,
        ),
      ),
    );
    unawaited(widget.akis.senkronDurumunuYenile());
    setState(() {});
  }
}

class _Hero extends StatelessWidget {
  const _Hero({required this.akis});

  final KuryeAkisModeli akis;

  @override
  Widget build(BuildContext context) {
    final ad = akis.kuryeAdi ?? 'Kurye';
    final basHarfler = ad
        .split(' ')
        .where((p) => p.isNotEmpty)
        .map((p) => p[0])
        .take(2)
        .join()
        .toUpperCase();
    return KuryeUstBar(
      height: 226,
      child: Padding(
        padding: const EdgeInsets.fromLTRB(20, 14, 20, 20),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              children: [
                Container(
                  width: 42,
                  height: 42,
                  decoration: BoxDecoration(
                    color: KuryeRenkler.yuzey.withValues(alpha: 0.16),
                    border: Border.all(
                      color: KuryeRenkler.yuzey.withValues(alpha: 0.5),
                      width: 1.5,
                    ),
                    borderRadius: BorderRadius.circular(21),
                  ),
                  alignment: Alignment.center,
                  child: Text(
                    basHarfler,
                    style: const TextStyle(
                      color: KuryeRenkler.yuzey,
                      fontSize: 15,
                      fontWeight: FontWeight.w700,
                    ),
                  ),
                ),
                const SizedBox(width: 10),
                Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    const Text(
                      'İyi günler',
                      style: TextStyle(color: Color(0xCCFFFFFF), fontSize: 12),
                    ),
                    Text(
                      ad,
                      style: const TextStyle(
                        color: KuryeRenkler.yuzey,
                        fontSize: 17,
                        fontWeight: FontWeight.w700,
                      ),
                    ),
                  ],
                ),
                const Spacer(),
                const SenkronRozeti(),
              ],
            ),
            const SizedBox(height: 14),
            const Text(
              'Bugünkü görevlerin hazır.',
              style: TextStyle(
                color: KuryeRenkler.yuzey,
                fontSize: 21,
                fontWeight: FontWeight.w700,
              ),
            ),
            const SizedBox(height: 14),
            Container(
              height: 44,
              decoration: BoxDecoration(
                color: KuryeRenkler.yuzey.withValues(alpha: 0.16),
                border: Border.all(
                  color: KuryeRenkler.yuzey.withValues(alpha: 0.35),
                ),
                borderRadius: BorderRadius.circular(22),
              ),
              padding: const EdgeInsets.symmetric(horizontal: 13),
              child: const Row(
                children: [
                  Icon(Icons.search, color: Color(0xBFFFFFFF), size: 18),
                  SizedBox(width: 8),
                  Text(
                    'Cari, ürün, teslimat ara...',
                    style: TextStyle(color: Color(0xBFFFFFFF), fontSize: 13),
                  ),
                ],
              ),
            ),
          ],
        ),
      ),
    );
  }
}

class _HizliTiles extends StatelessWidget {
  const _HizliTiles({this.onSenkron});

  final VoidCallback? onSenkron;

  static const _tiles = [
    (Icons.local_shipping_outlined, 'Teslimat', KuryeRenkler.mavi),
    (Icons.account_balance_wallet_outlined, 'Tahsilat', KuryeRenkler.yesil),
    (Icons.inventory_2_outlined, 'Stok', KuryeRenkler.turuncu),
    (Icons.sync, 'Senkron', KuryeRenkler.indigo),
  ];

  @override
  Widget build(BuildContext context) {
    return Row(
      children: [
        for (final (ikon, etiket, renk) in _tiles)
          Expanded(
            child: GestureDetector(
              onTap: etiket == 'Senkron' ? onSenkron : null,
              child: Column(
                children: [
                  Container(
                    width: 56,
                    height: 56,
                    decoration: BoxDecoration(
                      color: renk,
                      borderRadius: BorderRadius.circular(17),
                      boxShadow: [
                        BoxShadow(
                          color: renk.withValues(alpha: 0.35),
                          blurRadius: 12,
                          offset: const Offset(0, 6),
                        ),
                      ],
                    ),
                    child: Icon(ikon, color: KuryeRenkler.yuzey, size: 24),
                  ),
                  const SizedBox(height: 8),
                  Text(
                    etiket,
                    style: const TextStyle(
                      color: KuryeRenkler.metin,
                      fontSize: 11,
                      fontWeight: FontWeight.w500,
                    ),
                  ),
                ],
              ),
            ),
          ),
      ],
    );
  }
}

class _OzetGrid extends StatelessWidget {
  const _OzetGrid({required this.akis});

  final KuryeAkisModeli akis;

  @override
  Widget build(BuildContext context) {
    final hucreler = [
      ('Teslimat', '${akis.gorevler.length}', KuryeRenkler.mavi),
      ('Bekleyen', '${akis.bekleyenSayisi}', KuryeRenkler.turuncu),
      ('Yolda', '${akis.yoldakiSayisi}', KuryeRenkler.indigo),
      ('Tamamlanan', '${akis.tamamlananSayisi}', KuryeRenkler.yesil),
    ];
    return GridView.count(
      crossAxisCount: 2,
      shrinkWrap: true,
      physics: const NeverScrollableScrollPhysics(),
      mainAxisSpacing: 10,
      crossAxisSpacing: 10,
      childAspectRatio: 174 / 86,
      children: [
        for (final (etiket, deger, renk) in hucreler)
          KuryeKart(
            padding: const EdgeInsets.symmetric(horizontal: 14, vertical: 10),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              mainAxisAlignment: MainAxisAlignment.center,
              children: [
                Text(
                  etiket,
                  style: const TextStyle(
                    color: KuryeRenkler.metinIkincil,
                    fontSize: 11,
                    fontWeight: FontWeight.w500,
                  ),
                ),
                const SizedBox(height: 3),
                Text(
                  deger,
                  style: TextStyle(
                    color: renk,
                    fontSize: 22,
                    fontWeight: FontWeight.w700,
                  ),
                ),
              ],
            ),
          ),
      ],
    );
  }
}

class _FiltreChips extends StatelessWidget {
  const _FiltreChips({required this.secili, required this.secildi});

  final _GorevFiltre secili;
  final ValueChanged<_GorevFiltre> secildi;

  static const _etiketler = {
    _GorevFiltre.tumu: 'Tümü',
    _GorevFiltre.bekleyen: 'Bekleyen',
    _GorevFiltre.yolda: 'Yolda',
  };

  @override
  Widget build(BuildContext context) {
    return Row(
      children: [
        for (final filtre in _GorevFiltre.values) ...[
          _Chip(
            etiket: _etiketler[filtre]!,
            secili: filtre == secili,
            basildi: () => secildi(filtre),
          ),
          const SizedBox(width: 8),
        ],
      ],
    );
  }
}

class _Chip extends StatelessWidget {
  const _Chip({
    required this.etiket,
    required this.secili,
    required this.basildi,
  });

  final String etiket;
  final bool secili;
  final VoidCallback basildi;

  @override
  Widget build(BuildContext context) {
    return InkWell(
      onTap: basildi,
      borderRadius: BorderRadius.circular(18),
      child: Container(
        padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 8),
        decoration: BoxDecoration(
          color: secili ? KuryeRenkler.birincil : KuryeRenkler.yuzey,
          borderRadius: BorderRadius.circular(18),
          border: Border.all(
            color: secili ? KuryeRenkler.birincil : KuryeRenkler.sinir,
          ),
        ),
        child: Text(
          etiket,
          style: TextStyle(
            color: secili ? KuryeRenkler.yuzey : KuryeRenkler.metinIkincil,
            fontSize: 12,
            fontWeight: FontWeight.w600,
          ),
        ),
      ),
    );
  }
}

class _GorevKarti extends StatelessWidget {
  const _GorevKarti({required this.gorev, required this.ac});

  final KuryeGorev gorev;
  final VoidCallback ac;

  @override
  Widget build(BuildContext context) {
    final (rozet, renk) = switch (gorev.durum) {
      GorevAkisDurumu.yolda => ('YOLDA', KuryeRenkler.indigo),
      GorevAkisDurumu.teslimEdildi => ('TAMAMLANDI', KuryeRenkler.yesil),
      GorevAkisDurumu.basarisiz => ('BAŞARISIZ', KuryeRenkler.tehlike),
      _ =>
        gorev.gecikti
            ? ('GECİKEN', KuryeRenkler.turuncu)
            : ('BEKLİYOR', KuryeRenkler.metinSoluk),
    };
    return KuryeKart(
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              Expanded(
                child: Text(
                  gorev.musteriAdi,
                  style: const TextStyle(
                    color: KuryeRenkler.metin,
                    fontSize: 15,
                    fontWeight: FontWeight.w700,
                  ),
                ),
              ),
              KuryeRozet(etiket: rozet, renk: renk),
              if (gorev.senkronRozeti != SenkronRozetDurumu.yok) ...[
                const SizedBox(width: 6),
                KuryeRozet(
                  etiket: gorev.senkronRozeti == SenkronRozetDurumu.bekliyor
                      ? 'SENKRON'
                      : 'İNCELE',
                  renk: gorev.senkronRozeti == SenkronRozetDurumu.bekliyor
                      ? KuryeRenkler.indigo
                      : KuryeRenkler.tehlike,
                ),
              ],
            ],
          ),
          const SizedBox(height: 4),
          Text(
            gorev.belgeNo,
            style: const TextStyle(
              color: KuryeRenkler.metinSoluk,
              fontSize: 10,
              fontWeight: FontWeight.w500,
            ),
          ),
          const SizedBox(height: 8),
          Row(
            children: [
              const Icon(
                Icons.location_on_outlined,
                size: 14,
                color: KuryeRenkler.metinIkincil,
              ),
              const SizedBox(width: 4),
              Expanded(
                child: Text(
                  gorev.adres,
                  style: const TextStyle(
                    color: KuryeRenkler.metinIkincil,
                    fontSize: 12,
                  ),
                  overflow: TextOverflow.ellipsis,
                ),
              ),
            ],
          ),
          const SizedBox(height: 4),
          Text(
            '${gorev.teslimDoluToplam} FULL'
            ' • ${gorev.beklenenBosToplam} EMPTY bekleniyor',
            style: const TextStyle(
              color: KuryeRenkler.metinIkincil,
              fontSize: 12,
            ),
          ),
          const SizedBox(height: 10),
          SizedBox(
            width: double.infinity,
            height: 42,
            child: FilledButton(
              onPressed: ac,
              style: FilledButton.styleFrom(
                backgroundColor: KuryeRenkler.birincil,
                shape: RoundedRectangleBorder(
                  borderRadius: BorderRadius.circular(14),
                ),
              ),
              child: const Text(
                'Teslimatı Aç',
                style: TextStyle(fontSize: 14, fontWeight: FontWeight.w600),
              ),
            ),
          ),
        ],
      ),
    );
  }
}

class _AltBar extends StatelessWidget {
  const _AltBar({this.onCikis});

  final VoidCallback? onCikis;

  @override
  Widget build(BuildContext context) {
    return Container(
      decoration: const BoxDecoration(
        color: KuryeRenkler.yuzey,
        border: Border(top: BorderSide(color: KuryeRenkler.sinir)),
      ),
      padding: const EdgeInsets.symmetric(vertical: 10),
      child: Row(
        mainAxisAlignment: MainAxisAlignment.spaceEvenly,
        children: [
          _AltOge(Icons.list_alt, 'Görevler', true, null),
          _AltOge(Icons.person_outline, 'Müşteri', false, null),
          const _Fab(),
          _AltOge(Icons.inventory_2_outlined, 'Stok', false, null),
          _AltOge(Icons.settings_outlined, 'Ayarlar', false, onCikis),
        ],
      ),
    );
  }
}

class _AltOge extends StatelessWidget {
  const _AltOge(this.ikon, this.etiket, this.aktif, this.basildi);

  final IconData ikon;
  final String etiket;
  final bool aktif;
  final VoidCallback? basildi;

  @override
  Widget build(BuildContext context) {
    final renk = aktif ? KuryeRenkler.birincil : KuryeRenkler.metinSoluk;
    return InkWell(
      onTap: basildi,
      child: Column(
        mainAxisSize: MainAxisSize.min,
        children: [
          Icon(ikon, color: renk, size: 22),
          const SizedBox(height: 3),
          Text(
            etiket,
            style: TextStyle(
              color: renk,
              fontSize: 11,
              fontWeight: FontWeight.w500,
            ),
          ),
        ],
      ),
    );
  }
}

class _Fab extends StatelessWidget {
  const _Fab();

  @override
  Widget build(BuildContext context) {
    return Transform.translate(
      offset: const Offset(0, -18),
      child: Container(
        width: 54,
        height: 54,
        decoration: const BoxDecoration(
          color: KuryeRenkler.birincil,
          shape: BoxShape.circle,
          boxShadow: [
            BoxShadow(
              color: Color(0x664F46E5),
              blurRadius: 14,
              offset: Offset(0, 6),
            ),
          ],
        ),
        child: const Icon(Icons.add, color: KuryeRenkler.yuzey, size: 26),
      ),
    );
  }
}

/// §5 KAYIP_KOMUT uyarisi: sync raporu kalici sira boslugu bildirdiginde
/// hero altinda gosterilen band — komut kaybi sessiz kalmaz; dokunma
/// Conflict Review'a acar.
class _KayipKomutBandi extends StatelessWidget {
  const _KayipKomutBandi({required this.adet, this.onTap});

  final int adet;
  final VoidCallback? onTap;

  @override
  Widget build(BuildContext context) {
    return GestureDetector(
      onTap: onTap,
      child: Container(
        width: double.infinity,
        padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 10),
        color: KuryeRenkler.tehlike,
        child: Row(
          children: [
            const Icon(
              Icons.warning_amber_rounded,
              color: KuryeRenkler.yuzey,
              size: 18,
            ),
            const SizedBox(width: 8),
            Expanded(
              child: Text(
                'KAYIP_KOMUT — $adet komut sunucuda karşılık bulamadı',
                style: const TextStyle(
                  color: KuryeRenkler.yuzey,
                  fontSize: 12,
                  fontWeight: FontWeight.w600,
                ),
              ),
            ),
            if (onTap != null)
              const Icon(
                Icons.chevron_right,
                color: KuryeRenkler.yuzey,
                size: 18,
              ),
          ],
        ),
      ),
    );
  }
}
