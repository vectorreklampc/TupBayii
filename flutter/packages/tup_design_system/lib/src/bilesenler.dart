import 'package:material_ui/material_ui.dart';

import 'renkler.dart';

/// Figma `Form Alan Grubu`: 12 semibold etiket ve 44px, 12 radius metin alani.
class TupFormAlanGrubu extends StatelessWidget {
  const TupFormAlanGrubu({
    super.key,
    required this.etiket,
    required this.denetleyici,
    this.etkin = true,
    this.gizli = false,
    this.otomatikDoldurma,
    this.klavyeEylemi,
    this.gonderildiginde,
  });

  final String etiket;
  final TextEditingController denetleyici;
  final bool etkin;
  final bool gizli;
  final Iterable<String>? otomatikDoldurma;
  final TextInputAction? klavyeEylemi;
  final ValueChanged<String>? gonderildiginde;

  @override
  Widget build(BuildContext context) {
    final kenar = OutlineInputBorder(
      borderRadius: BorderRadius.circular(12),
      borderSide: const BorderSide(color: TupRenkler.kenarlik),
    );
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        ExcludeSemantics(
          child: Text(
            etiket,
            style: const TextStyle(
              fontSize: 12,
              fontWeight: FontWeight.w600,
              color: TupRenkler.metin,
            ),
          ),
        ),
        const SizedBox(height: 6),
        SizedBox(
          height: 44,
          child: Semantics(
            label: etiket,
            child: TextField(
              controller: denetleyici,
              enabled: etkin,
              obscureText: gizli,
              autocorrect: !gizli,
              enableSuggestions: !gizli,
              autofillHints: otomatikDoldurma,
              textInputAction: klavyeEylemi,
              onSubmitted: gonderildiginde,
              style: const TextStyle(fontSize: 14, color: TupRenkler.metin),
              decoration: InputDecoration(
                filled: true,
                fillColor: TupRenkler.yuzey,
                contentPadding: const EdgeInsets.symmetric(horizontal: 12),
                border: kenar,
                enabledBorder: kenar,
                disabledBorder: kenar,
                focusedBorder: kenar.copyWith(
                  borderSide: const BorderSide(
                    color: TupRenkler.birincil,
                    width: 1.5,
                  ),
                ),
              ),
            ),
          ),
        ),
      ],
    );
  }
}

/// Figma `Buton`: tam genislik, 52px birincil buton. [yukleniyor] iken
/// dokunma kapali ve ilerleme gostergesi gorunur.
class TupButon extends StatelessWidget {
  const TupButon({
    super.key,
    required this.etiket,
    required this.basildiginda,
    this.yukleniyor = false,
  });

  final String etiket;
  final VoidCallback? basildiginda;
  final bool yukleniyor;

  @override
  Widget build(BuildContext context) {
    return SizedBox(
      height: 52,
      width: double.infinity,
      child: FilledButton(
        onPressed: yukleniyor ? null : basildiginda,
        style: FilledButton.styleFrom(
          backgroundColor: TupRenkler.birincil,
          disabledBackgroundColor: TupRenkler.birincil.withValues(alpha: 0.6),
          foregroundColor: TupRenkler.yuzey,
          disabledForegroundColor: TupRenkler.yuzey,
          shape: RoundedRectangleBorder(
            borderRadius: BorderRadius.circular(12),
          ),
          textStyle: const TextStyle(fontSize: 15, fontWeight: FontWeight.w600),
        ),
        child: Row(
          mainAxisSize: MainAxisSize.min,
          children: [
            if (yukleniyor) ...[
              const SizedBox.square(
                dimension: 18,
                child: CircularProgressIndicator(
                  strokeWidth: 2,
                  color: TupRenkler.yuzey,
                ),
              ),
              const SizedBox(width: 10),
            ],
            Text(etiket),
          ],
        ),
      ),
    );
  }
}

enum TupUyariTuru { hata, basari, bilgi }

/// Figma `Uyari Bant`: istege bagli baslik ve mesaj. Ekran okuyuculara
/// canli bolge olarak duyurulur.
class TupUyariBant extends StatelessWidget {
  const TupUyariBant({
    super.key,
    this.baslik,
    required this.mesaj,
    this.tur = TupUyariTuru.hata,
  });

  final String? baslik;
  final String mesaj;
  final TupUyariTuru tur;

  @override
  Widget build(BuildContext context) {
    final (zemin, metin) = switch (tur) {
      TupUyariTuru.hata => (TupRenkler.hataZemini, TupRenkler.hataMetni),
      TupUyariTuru.basari => (TupRenkler.basariZemini, TupRenkler.basariMetni),
      TupUyariTuru.bilgi => (TupRenkler.bilgiZemini, TupRenkler.bilgiMetni),
    };
    return Semantics(
      liveRegion: true,
      child: Container(
        padding: const EdgeInsets.all(12),
        decoration: BoxDecoration(
          color: zemin,
          borderRadius: BorderRadius.circular(12),
        ),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            if (baslik case final baslik?) ...[
              Text(
                baslik,
                style: TextStyle(
                  fontSize: 14,
                  fontWeight: FontWeight.w600,
                  color: metin,
                ),
              ),
              const SizedBox(height: 4),
            ],
            Text(mesaj, style: TextStyle(fontSize: 13, color: metin)),
          ],
        ),
      ),
    );
  }
}
