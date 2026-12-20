import 'package:material_ui/material_ui.dart';
import 'package:tup_auth/tup_auth.dart';

import 'kurye/gorevler_ekrani.dart';
import 'kurye/kurye_modeli.dart';

/// Gizli olmayan derleme zamani ayari:
/// `--dart-define=TUP_API_BASE_URL=https://...`.
const _apiTabanAdresi = String.fromEnvironment('TUP_API_BASE_URL');

void main() {
  runApp(
    TupMobilUygulamasi(yonetici: oturumYoneticisiOlustur(_apiTabanAdresi)),
  );
}

class TupMobilUygulamasi extends StatelessWidget {
  const TupMobilUygulamasi({super.key, required this.yonetici});

  /// `null` ise sunucu adresi yapilandirilmamistir.
  final OturumYoneticisi? yonetici;

  @override
  Widget build(BuildContext context) {
    return MaterialApp(
      title: 'TüpBayi',
      home: GirisKabugu(
        yonetici: yonetici,
        duzen: GirisDuzeni.mobil,
        // TBP-134: basarili giriste kurye gorev akisi (Figma 32:37)
        // acilir. Kurye HTTP yuzeyi henuz tanimli degil; model bos
        // gorev listesiyle baslar, akis servis tarafi eklenince
        // beslenecek (sozlesme §5 defer kaydi).
        devamEkrani: yonetici == null
            ? null
            : (oturum, cikisYap) => KuryeGorevlerEkrani(
                akis: KuryeAkisModeli(),
                onCikis: cikisYap,
              ),
      ),
    );
  }
}
