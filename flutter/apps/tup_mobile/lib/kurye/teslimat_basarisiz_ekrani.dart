import 'package:material_ui/material_ui.dart';

import 'kurye_modeli.dart';
import 'kurye_tema.dart';

/// Figma `70:526` Teslimat/Başarısız: ozet karti + neden dropdown (kapali
/// kume, audit icin zorunlu) + not + "Arac stoku degismez" uyarisi +
/// "Yeniden teslimat kuyruguna al" + `Başarısız Kaydet`.
/// Sözlesme §2.3: BasarisizBildir yalniz denemeyi kapatir; araç stok
/// hareketi uretilmez.
class TeslimatBasarisizEkrani extends StatefulWidget {
  const TeslimatBasarisizEkrani({
    super.key,
    required this.akis,
    required this.gorev,
  });

  final KuryeAkisModeli akis;
  final KuryeGorev gorev;

  @override
  State<TeslimatBasarisizEkrani> createState() =>
      _TeslimatBasarisizEkraniState();
}

class _TeslimatBasarisizEkraniState extends State<TeslimatBasarisizEkrani> {
  BasarisizNedeni? _neden;
  bool _kuyrugaAl = true;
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
          const _BasarisizHero(),
          Expanded(
            child: ListView(
              padding: const EdgeInsets.all(16),
              children: [
                _OzetKarti(gorev: gorev),
                const SizedBox(height: 16),
                const Text(
                  'Başarısızlık Nedeni',
                  style: TextStyle(
                    color: KuryeRenkler.metinIkincil,
                    fontSize: 12,
                    fontWeight: FontWeight.w600,
                  ),
                ),
                const SizedBox(height: 8),
                _NedenSecimi(
                  secili: _neden,
                  secildi: (n) => setState(() => _neden = n),
                ),
                const SizedBox(height: 8),
                const Text(
                  'Durum geçişi ve audit için zorunlu',
                  style: TextStyle(
                    color: KuryeRenkler.metinSoluk,
                    fontSize: 10,
                  ),
                ),
                const SizedBox(height: 8),
                _NotAlani(controller: _not),
                const SizedBox(height: 12),
                const _StokUyarisi(),
                const SizedBox(height: 12),
                _KuyrukToggle(
                  deger: _kuyrugaAl,
                  degisti: (v) => setState(() => _kuyrugaAl = v),
                ),
              ],
            ),
          ),
          _KaydetBar(
            aktif: _neden != null,
            kaydet: () async {
              try {
                await widget.akis.basarisizBildir(
                  gorev,
                  neden: _neden!,
                  kuyrugaAl: _kuyrugaAl,
                );
              } on Object {
                if (!context.mounted) return;
                ScaffoldMessenger.of(context).showSnackBar(
                  const SnackBar(
                    content: Text(
                      'Kayıt senkron kuyruğuna yazılamadı; tekrar deneyin.',
                    ),
                  ),
                );
                return;
              }
              if (context.mounted) Navigator.of(context).pop();
            },
          ),
        ],
      ),
    );
  }
}

class _BasarisizHero extends StatelessWidget {
  const _BasarisizHero();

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
                'Teslimat Başarısız',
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

class _OzetKarti extends StatelessWidget {
  const _OzetKarti({required this.gorev});

  final KuryeGorev gorev;

  @override
  Widget build(BuildContext context) {
    final kalemler = gorev.kalemler
        .map((k) => '${k.tupAdi} ×${k.teslimDolu}')
        .join(', ');
    return KuryeKart(
      child: Row(
        children: [
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  '${gorev.belgeNo} • ${gorev.musteriAdi}',
                  style: const TextStyle(
                    color: KuryeRenkler.metin,
                    fontSize: 14,
                    fontWeight: FontWeight.w700,
                  ),
                ),
                const SizedBox(height: 6),
                Text(
                  kalemler,
                  style: const TextStyle(
                    color: KuryeRenkler.metinIkincil,
                    fontSize: 12,
                    fontWeight: FontWeight.w500,
                  ),
                ),
              ],
            ),
          ),
          const KuryeRozet(etiket: 'Başarısız', renk: KuryeRenkler.tehlike),
        ],
      ),
    );
  }
}

class _NedenSecimi extends StatelessWidget {
  const _NedenSecimi({required this.secili, required this.secildi});

  final BasarisizNedeni? secili;
  final ValueChanged<BasarisizNedeni> secildi;

  @override
  Widget build(BuildContext context) {
    return Container(
      height: 50,
      padding: const EdgeInsets.symmetric(horizontal: 12),
      decoration: BoxDecoration(
        color: KuryeRenkler.yuzey,
        border: Border.all(color: KuryeRenkler.sinir, width: 1.5),
        borderRadius: BorderRadius.circular(14),
      ),
      child: DropdownButtonHideUnderline(
        child: DropdownButton<BasarisizNedeni>(
          value: secili,
          isExpanded: true,
          icon: const Icon(
            Icons.keyboard_arrow_down,
            size: 18,
            color: KuryeRenkler.metinIkincil,
          ),
          hint: const Text(
            'Neden seçin',
            style: TextStyle(
              color: KuryeRenkler.metinSoluk,
              fontSize: 13,
              fontWeight: FontWeight.w500,
            ),
          ),
          style: const TextStyle(
            color: KuryeRenkler.metin,
            fontSize: 13,
            fontWeight: FontWeight.w500,
          ),
          items: [
            for (final neden in BasarisizNedeni.values)
              DropdownMenuItem(value: neden, child: Text(neden.etiket)),
          ],
          onChanged: (n) {
            if (n != null) secildi(n);
          },
        ),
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
      height: 86,
      padding: const EdgeInsets.symmetric(horizontal: 14, vertical: 14),
      decoration: BoxDecoration(
        color: KuryeRenkler.alanZemini,
        borderRadius: BorderRadius.circular(16),
      ),
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          const Icon(
            Icons.edit_outlined,
            size: 15,
            color: KuryeRenkler.metinIkincil,
          ),
          const SizedBox(width: 9),
          Expanded(
            child: TextField(
              controller: controller,
              maxLines: null,
              decoration: const InputDecoration(
                border: InputBorder.none,
                isDense: true,
                hintText: 'Açıklama...',
                hintStyle: TextStyle(
                  color: KuryeRenkler.metinIkincil,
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

class _StokUyarisi extends StatelessWidget {
  const _StokUyarisi();

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: const EdgeInsets.fromLTRB(11, 9, 14, 9),
      decoration: BoxDecoration(
        color: KuryeRenkler.turuncu.withValues(alpha: 0.1),
        border: Border.all(color: KuryeRenkler.turuncu.withValues(alpha: 0.35)),
        borderRadius: BorderRadius.circular(16),
      ),
      child: const Row(
        crossAxisAlignment: CrossAxisAlignment.center,
        children: [
          Icon(
            Icons.warning_amber_outlined,
            size: 18,
            color: KuryeRenkler.uyariMetni,
          ),
          SizedBox(width: 8),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  'Araç stoku değişmez',
                  style: TextStyle(
                    color: KuryeRenkler.uyariMetni,
                    fontSize: 12,
                    fontWeight: FontWeight.w700,
                  ),
                ),
                SizedBox(height: 4),
                Text(
                  'Teslimat tamamlanmadığı için FULL/EMPTY araç '
                  'stok hareketi üretilmez.',
                  style: TextStyle(
                    color: KuryeRenkler.uyariMetni,
                    fontSize: 10,
                  ),
                ),
              ],
            ),
          ),
        ],
      ),
    );
  }
}

class _KuyrukToggle extends StatelessWidget {
  const _KuyrukToggle({required this.deger, required this.degisti});

  final bool deger;
  final ValueChanged<bool> degisti;

  @override
  Widget build(BuildContext context) {
    return KuryeKart(
      padding: const EdgeInsets.fromLTRB(14, 12, 8, 12),
      child: Row(
        children: [
          const Expanded(
            child: Text(
              'Yeniden teslimat kuyruğuna al',
              style: TextStyle(
                color: KuryeRenkler.metin,
                fontSize: 13,
                fontWeight: FontWeight.w600,
              ),
            ),
          ),
          Switch(
            value: deger,
            onChanged: degisti,
            activeThumbColor: KuryeRenkler.yuzey,
            activeTrackColor: KuryeRenkler.birincil,
            inactiveTrackColor: KuryeRenkler.sinir,
          ),
        ],
      ),
    );
  }
}

class _KaydetBar extends StatelessWidget {
  const _KaydetBar({required this.aktif, required this.kaydet});

  final bool aktif;
  final VoidCallback kaydet;

  @override
  Widget build(BuildContext context) {
    return Container(
      height: 88,
      padding: const EdgeInsets.fromLTRB(16, 17, 16, 19),
      decoration: const BoxDecoration(
        color: KuryeRenkler.yuzey,
        border: Border(top: BorderSide(color: KuryeRenkler.sinir)),
      ),
      child: SizedBox(
        height: 52,
        width: double.infinity,
        child: FilledButton(
          onPressed: aktif ? kaydet : null,
          style: FilledButton.styleFrom(
            backgroundColor: KuryeRenkler.tehlike,
            disabledBackgroundColor: KuryeRenkler.tehlike.withValues(
              alpha: 0.4,
            ),
            shape: RoundedRectangleBorder(
              borderRadius: BorderRadius.circular(16),
            ),
          ),
          child: const Text(
            'Başarısız Kaydet',
            style: TextStyle(fontSize: 15, fontWeight: FontWeight.w600),
          ),
        ),
      ),
    );
  }
}
