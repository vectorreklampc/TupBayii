import 'package:material_ui/material_ui.dart';

import 'kurye_modeli.dart';
import 'kurye_tema.dart';
import 'teslimat_basarisiz_ekrani.dart';

/// Figma `32:92` Teslimat/Detay: musteri karti + FULL/EMPTY arac sayaclari
/// + kalemler + Alinan EMPTY stepper + teslimat notu + aksiyon bari.
/// Duruma gore aksiyon: bekliyor -> `Yola Çık`; yolda -> `Başarısız` +
/// `Teslim Et` (sözlesme §2.2-2.3 gecis sirasi).
class TeslimatDetayEkrani extends StatefulWidget {
  const TeslimatDetayEkrani({
    super.key,
    required this.akis,
    required this.gorev,
  });

  final KuryeAkisModeli akis;
  final KuryeGorev gorev;

  @override
  State<TeslimatDetayEkrani> createState() => _TeslimatDetayEkraniState();
}

class _TeslimatDetayEkraniState extends State<TeslimatDetayEkrani> {
  final _not = TextEditingController();

  @override
  void dispose() {
    _not.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final gorev = widget.gorev;
    return Scaffold(
      backgroundColor: KuryeRenkler.tuval,
      body: Column(
        children: [
          const _DetayHero(),
          Expanded(
            child: ListView(
              padding: const EdgeInsets.all(16),
              children: [
                _MusteriKarti(gorev: gorev),
                const SizedBox(height: 12),
                _AracSayaclari(gorev: gorev),
                const SizedBox(height: 12),
                for (final kalem in gorev.kalemler) ...[
                  _KalemKarti(kalem: kalem),
                  const SizedBox(height: 12),
                ],
                _AlinanBosStepper(akis: widget.akis, gorev: gorev),
                const SizedBox(height: 12),
                _NotAlani(controller: _not),
              ],
            ),
          ),
          _AksiyonBar(
            gorev: gorev,
            yolaCik: () => _aksiyonCalistir(
              () => widget.akis.yolaCik(gorev),
              () => setState(() {}),
            ),
            basarisiz: () => _basarisizaGit(),
            teslimEt: () =>
                _aksiyonCalistir(() => widget.akis.teslimEt(gorev), () {
                  if (mounted) Navigator.of(context).pop();
                }),
          ),
        ],
      ),
    );
  }

  /// Enqueue/aksiyon sonucunu bekler: basarida [basarida], hatada
  /// SnackBar ile geri bildirim — basarisiz outbox yazimi sessiz
  /// birakilmaz (TBP-162 codex bulgusu).
  Future<void> _aksiyonCalistir(
    Future<void> Function() aksiyon,
    VoidCallback basarida,
  ) async {
    try {
      await aksiyon();
    } on Object {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(
          content: Text('İşlem senkron kuyruğuna yazılamadı; tekrar deneyin.'),
        ),
      );
      return;
    }
    if (mounted) basarida();
  }

  Future<void> _basarisizaGit() async {
    await Navigator.of(context).push(
      MaterialPageRoute<void>(
        builder: (_) =>
            TeslimatBasarisizEkrani(akis: widget.akis, gorev: widget.gorev),
      ),
    );
    setState(() {});
  }
}

class _DetayHero extends StatelessWidget {
  const _DetayHero();

  @override
  Widget build(BuildContext context) {
    return KuryeUstBar(
      height: 120,
      child: Padding(
        padding: const EdgeInsets.fromLTRB(16, 10, 16, 16),
        child: Row(
          children: [
            IconButton(
              onPressed: () => Navigator.of(context).pop(),
              icon: const Icon(
                Icons.chevron_left,
                color: KuryeRenkler.yuzey,
                size: 24,
              ),
            ),
            const Expanded(
              child: Text(
                'Teslimat Detayı',
                textAlign: TextAlign.center,
                style: TextStyle(
                  color: KuryeRenkler.yuzey,
                  fontSize: 18,
                  fontWeight: FontWeight.w700,
                ),
              ),
            ),
            const SenkronRozeti(),
          ],
        ),
      ),
    );
  }
}

class _MusteriKarti extends StatelessWidget {
  const _MusteriKarti({required this.gorev});

  final KuryeGorev gorev;

  @override
  Widget build(BuildContext context) {
    return KuryeKart(
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      gorev.musteriAdi,
                      style: const TextStyle(
                        color: KuryeRenkler.metin,
                        fontSize: 16,
                        fontWeight: FontWeight.w700,
                      ),
                    ),
                    const SizedBox(height: 3),
                    Text(
                      gorev.belgeNo,
                      style: const TextStyle(
                        color: KuryeRenkler.metinSoluk,
                        fontSize: 10,
                        fontWeight: FontWeight.w500,
                      ),
                    ),
                  ],
                ),
              ),
              const KuryeRozet(etiket: 'YOLDA', renk: KuryeRenkler.indigo),
            ],
          ),
          const SizedBox(height: 8),
          Row(
            children: [
              const Icon(
                Icons.phone_outlined,
                size: 13,
                color: KuryeRenkler.metinIkincil,
              ),
              const SizedBox(width: 7),
              Text(
                gorev.telefon,
                style: const TextStyle(
                  color: KuryeRenkler.metinIkincil,
                  fontSize: 12,
                  fontWeight: FontWeight.w500,
                ),
              ),
              const SizedBox(width: 18),
              const Icon(
                Icons.location_on_outlined,
                size: 13,
                color: KuryeRenkler.metinIkincil,
              ),
              const SizedBox(width: 7),
              Expanded(
                child: Text(
                  gorev.adres,
                  style: const TextStyle(
                    color: KuryeRenkler.metinIkincil,
                    fontSize: 12,
                    fontWeight: FontWeight.w500,
                  ),
                  overflow: TextOverflow.ellipsis,
                ),
              ),
            ],
          ),
        ],
      ),
    );
  }
}

class _AracSayaclari extends StatelessWidget {
  const _AracSayaclari({required this.gorev});

  final KuryeGorev gorev;

  @override
  Widget build(BuildContext context) {
    return KuryeKart(
      padding: const EdgeInsets.symmetric(horizontal: 18, vertical: 18),
      child: Row(
        children: [
          _Sayac(
            ikon: Icons.inventory_2_outlined,
            etiket: 'FULL',
            renk: KuryeRenkler.mavi,
            deger: gorev.aracDolu,
            alt: 'araçta',
          ),
          const Spacer(),
          _Sayac(
            ikon: Icons.inventory_2_outlined,
            etiket: 'EMPTY',
            renk: KuryeRenkler.indigo,
            deger: gorev.aracBos,
            alt: 'bekleniyor',
          ),
        ],
      ),
    );
  }
}

class _Sayac extends StatelessWidget {
  const _Sayac({
    required this.ikon,
    required this.etiket,
    required this.renk,
    required this.deger,
    required this.alt,
  });

  final IconData ikon;
  final String etiket;
  final Color renk;
  final int deger;
  final String alt;

  @override
  Widget build(BuildContext context) {
    return Row(
      children: [
        Icon(ikon, size: 20, color: KuryeRenkler.metinSoluk),
        const SizedBox(width: 12),
        Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(
              etiket,
              style: TextStyle(
                color: renk,
                fontSize: 11,
                fontWeight: FontWeight.w600,
              ),
            ),
            Row(
              crossAxisAlignment: CrossAxisAlignment.end,
              children: [
                Text(
                  '$deger',
                  style: const TextStyle(
                    color: KuryeRenkler.metin,
                    fontSize: 22,
                    fontWeight: FontWeight.w700,
                  ),
                ),
                const SizedBox(width: 4),
                Padding(
                  padding: const EdgeInsets.only(bottom: 3),
                  child: Text(
                    alt,
                    style: const TextStyle(
                      color: KuryeRenkler.metinSoluk,
                      fontSize: 11,
                      fontWeight: FontWeight.w500,
                    ),
                  ),
                ),
              ],
            ),
          ],
        ),
      ],
    );
  }
}

class _KalemKarti extends StatelessWidget {
  const _KalemKarti({required this.kalem});

  final GorevKalemi kalem;

  @override
  Widget build(BuildContext context) {
    return KuryeKart(
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(
            kalem.tupAdi,
            style: const TextStyle(
              color: KuryeRenkler.metin,
              fontSize: 14,
              fontWeight: FontWeight.w700,
            ),
          ),
          const SizedBox(height: 8),
          Text(
            'Teslim: ${kalem.teslimDolu} FULL',
            style: const TextStyle(
              color: KuryeRenkler.mavi,
              fontSize: 12,
              fontWeight: FontWeight.w600,
            ),
          ),
          const SizedBox(height: 4),
          Text(
            'Beklenen: ${kalem.beklenenBos} EMPTY',
            style: const TextStyle(
              color: KuryeRenkler.indigo,
              fontSize: 12,
              fontWeight: FontWeight.w600,
            ),
          ),
        ],
      ),
    );
  }
}

class _AlinanBosStepper extends StatelessWidget {
  const _AlinanBosStepper({required this.akis, required this.gorev});

  final KuryeAkisModeli akis;
  final KuryeGorev gorev;

  @override
  Widget build(BuildContext context) {
    return KuryeKart(
      child: Row(
        children: [
          const Expanded(
            child: Text(
              'Alınan EMPTY',
              style: TextStyle(
                color: KuryeRenkler.metin,
                fontSize: 13,
                fontWeight: FontWeight.w600,
              ),
            ),
          ),
          _StepperButon(
            ikon: Icons.remove,
            renk: KuryeRenkler.alanZemini,
            ikonRengi: KuryeRenkler.metinIkincil,
            basildi: () => akis.alinanBosAyarla(gorev, gorev.alinanBos - 1),
          ),
          Padding(
            padding: const EdgeInsets.symmetric(horizontal: 16),
            child: Text(
              '${gorev.alinanBos}',
              style: const TextStyle(
                color: KuryeRenkler.metin,
                fontSize: 17,
                fontWeight: FontWeight.w700,
              ),
            ),
          ),
          _StepperButon(
            ikon: Icons.add,
            renk: KuryeRenkler.birincil,
            ikonRengi: KuryeRenkler.yuzey,
            basildi: () => akis.alinanBosAyarla(gorev, gorev.alinanBos + 1),
          ),
        ],
      ),
    );
  }
}

class _StepperButon extends StatelessWidget {
  const _StepperButon({
    required this.ikon,
    required this.renk,
    required this.ikonRengi,
    required this.basildi,
  });

  final IconData ikon;
  final Color renk;
  final Color ikonRengi;
  final VoidCallback basildi;

  @override
  Widget build(BuildContext context) {
    return InkWell(
      onTap: basildi,
      borderRadius: BorderRadius.circular(12),
      child: Container(
        width: 36,
        height: 36,
        decoration: BoxDecoration(
          color: renk,
          borderRadius: BorderRadius.circular(12),
        ),
        child: Icon(ikon, size: 16, color: ikonRengi),
      ),
    );
  }
}

class _NotAlani extends StatelessWidget {
  const _NotAlani({required this.controller});

  final TextEditingController controller;

  @override
  Widget build(BuildContext context) {
    return Container(
      height: 84,
      padding: const EdgeInsets.symmetric(horizontal: 14, vertical: 14),
      decoration: BoxDecoration(
        color: KuryeRenkler.alanZemini,
        borderRadius: BorderRadius.circular(18),
      ),
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          const Icon(
            Icons.edit_outlined,
            size: 15,
            color: KuryeRenkler.metinSoluk,
          ),
          const SizedBox(width: 9),
          Expanded(
            child: TextField(
              controller: controller,
              maxLines: null,
              decoration: const InputDecoration(
                border: InputBorder.none,
                isDense: true,
                hintText: 'Teslimat notu...',
                hintStyle: TextStyle(
                  color: KuryeRenkler.metinSoluk,
                  fontSize: 13,
                ),
              ),
              style: const TextStyle(color: KuryeRenkler.metin, fontSize: 13),
            ),
          ),
        ],
      ),
    );
  }
}

class _AksiyonBar extends StatelessWidget {
  const _AksiyonBar({
    required this.gorev,
    required this.yolaCik,
    required this.basarisiz,
    required this.teslimEt,
  });

  final KuryeGorev gorev;
  final VoidCallback yolaCik;
  final VoidCallback basarisiz;
  final VoidCallback teslimEt;

  @override
  Widget build(BuildContext context) {
    return Container(
      height: 88,
      padding: const EdgeInsets.fromLTRB(16, 17, 16, 19),
      decoration: const BoxDecoration(
        color: KuryeRenkler.yuzey,
        border: Border(top: BorderSide(color: KuryeRenkler.sinir)),
      ),
      child: switch (gorev.durum) {
        GorevAkisDurumu.bekliyor => _BirincilButon(
          etiket: 'Yola Çık',
          basildi: yolaCik,
        ),
        GorevAkisDurumu.yolda => Row(
          children: [
            Expanded(
              child: SizedBox(
                height: 52,
                child: OutlinedButton(
                  onPressed: basarisiz,
                  style: OutlinedButton.styleFrom(
                    side: const BorderSide(
                      color: KuryeRenkler.sinir,
                      width: 1.5,
                    ),
                    foregroundColor: KuryeRenkler.metin,
                    shape: RoundedRectangleBorder(
                      borderRadius: BorderRadius.circular(16),
                    ),
                  ),
                  child: const Text(
                    'Başarısız',
                    style: TextStyle(fontSize: 15, fontWeight: FontWeight.w600),
                  ),
                ),
              ),
            ),
            const SizedBox(width: 10),
            Expanded(
              child: _BirincilButon(etiket: 'Teslim Et', basildi: teslimEt),
            ),
          ],
        ),
        _ => const Center(
          child: Text(
            'Görev kapatıldı',
            style: TextStyle(
              color: KuryeRenkler.metinIkincil,
              fontSize: 14,
              fontWeight: FontWeight.w600,
            ),
          ),
        ),
      },
    );
  }
}

class _BirincilButon extends StatelessWidget {
  const _BirincilButon({required this.etiket, required this.basildi});

  final String etiket;
  final VoidCallback basildi;

  @override
  Widget build(BuildContext context) {
    return SizedBox(
      height: 52,
      width: double.infinity,
      child: FilledButton(
        onPressed: basildi,
        style: FilledButton.styleFrom(
          backgroundColor: KuryeRenkler.birincil,
          elevation: 0,
          shape: RoundedRectangleBorder(
            borderRadius: BorderRadius.circular(16),
          ),
        ),
        child: Text(
          etiket,
          style: const TextStyle(fontSize: 15, fontWeight: FontWeight.w600),
        ),
      ),
    );
  }
}
