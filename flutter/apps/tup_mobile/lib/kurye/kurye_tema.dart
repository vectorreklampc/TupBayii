import 'package:material_ui/material_ui.dart';

/// Figma `unveOhyF2AlrBYA34ez6x6` kurye/teslimat ekranlarindan (32:37,
/// 32:92, 70:526) alinan palet ve ortak parcalar. POS ekraninin
/// yerel sabit kalibi izlenir; kurye akisi kendi gorsel dilini tasir.
abstract final class KuryeRenkler {
  static const tuval = Color(0xFFF4F5FA);
  static const yuzey = Color(0xFFFFFFFF);
  static const metin = Color(0xFF1A1B2E);
  static const metinIkincil = Color(0xFF6C6F85);
  static const metinSoluk = Color(0xFF9A9DB4);
  static const birincil = Color(0xFF4F46E5);
  static const mavi = Color(0xFF3E7BFA);
  static const yesil = Color(0xFF22A67A);
  static const turuncu = Color(0xFFE8912D);
  static const indigo = Color(0xFF5453D6);
  static const tehlike = Color(0xFFDC4444);
  static const sinir = Color(0xFFE7E8F0);
  static const alanZemini = Color(0xFFEEF0F8);
  static const uyariMetni = Color(0xFF9A5B12);
  static const golge = Color(0x171B184D);

  static const heroGradyan = LinearGradient(
    begin: Alignment.topLeft,
    end: Alignment.bottomRight,
    colors: [Color(0xFF211A58), Color(0xFF4C3FD1)],
  );
}

/// Beyaz kart: radius 18-20 + Figma golgesi (0 10 28 #1b184d17).
class KuryeKart extends StatelessWidget {
  const KuryeKart({super.key, required this.child, this.padding});

  final Widget child;
  final EdgeInsetsGeometry? padding;

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: padding ?? const EdgeInsets.all(14),
      decoration: BoxDecoration(
        color: KuryeRenkler.yuzey,
        borderRadius: BorderRadius.circular(20),
        boxShadow: const [
          BoxShadow(
            color: KuryeRenkler.golge,
            blurRadius: 28,
            offset: Offset(0, 10),
          ),
        ],
      ),
      child: child,
    );
  }
}

/// Durum rozeti: renkli zeminde kalin 10px etiket (rozet/* komponentleri).
class KuryeRozet extends StatelessWidget {
  const KuryeRozet({super.key, required this.etiket, required this.renk});

  final String etiket;
  final Color renk;

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 6),
      decoration: BoxDecoration(
        color: renk.withValues(alpha: 0.14),
        borderRadius: BorderRadius.circular(13),
      ),
      child: Text(
        etiket,
        style: TextStyle(
          color: renk,
          fontSize: 10,
          fontWeight: FontWeight.w700,
        ),
      ),
    );
  }
}

/// Yesil "Senkron" rozeti — hero cubugunda ve kartlarda tekrar eder.
class SenkronRozeti extends StatelessWidget {
  const SenkronRozeti({super.key});

  @override
  Widget build(BuildContext context) {
    return Container(
      height: 22,
      padding: const EdgeInsets.symmetric(horizontal: 10),
      decoration: BoxDecoration(
        color: KuryeRenkler.yesil.withValues(alpha: 0.9),
        borderRadius: BorderRadius.circular(11),
      ),
      alignment: Alignment.center,
      child: const Text(
        'Senkron',
        style: TextStyle(
          color: KuryeRenkler.yuzey,
          fontSize: 10,
          fontWeight: FontWeight.w600,
        ),
      ),
    );
  }
}

/// Gradyan ust bar (hero): yuvarlatilmis alt koseler + dekoratif daireler.
class KuryeUstBar extends StatelessWidget {
  const KuryeUstBar({super.key, required this.height, required this.child});

  final double height;
  final Widget child;

  @override
  Widget build(BuildContext context) {
    return Container(
      height: height,
      decoration: const BoxDecoration(
        gradient: KuryeRenkler.heroGradyan,
        borderRadius: BorderRadius.vertical(bottom: Radius.circular(28)),
      ),
      clipBehavior: Clip.antiAlias,
      child: Stack(
        children: [
          Positioned(right: -70, top: -90, child: _DekorDaire(boyut: 220)),
          Positioned(left: -40, bottom: -30, child: _DekorDaire(boyut: 140)),
          SafeArea(bottom: false, child: child),
        ],
      ),
    );
  }
}

class _DekorDaire extends StatelessWidget {
  const _DekorDaire({required this.boyut});

  final double boyut;

  @override
  Widget build(BuildContext context) {
    return Container(
      width: boyut,
      height: boyut,
      decoration: BoxDecoration(
        shape: BoxShape.circle,
        color: KuryeRenkler.yuzey.withValues(alpha: 0.06),
      ),
    );
  }
}
