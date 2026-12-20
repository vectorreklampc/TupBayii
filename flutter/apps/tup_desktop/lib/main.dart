import 'package:material_ui/material_ui.dart';
import 'package:tup_auth/tup_auth.dart';

import 'pos/pos_ekrani.dart';

/// Gizli olmayan derleme zamani ayari:
/// `--dart-define=TUP_API_BASE_URL=https://...`.
const _apiTabanAdresi = String.fromEnvironment('TUP_API_BASE_URL');

void main() {
  runApp(
    TupMasaustuUygulamasi(yonetici: oturumYoneticisiOlustur(_apiTabanAdresi)),
  );
}

class TupMasaustuUygulamasi extends StatelessWidget {
  const TupMasaustuUygulamasi({super.key, required this.yonetici});

  /// `null` ise sunucu adresi yapilandirilmamistir.
  final OturumYoneticisi? yonetici;

  @override
  Widget build(BuildContext context) {
    final yonetici = this.yonetici;
    return MaterialApp(
      title: 'TüpBayi',
      home: GirisKabugu(
        yonetici: yonetici,
        duzen: GirisDuzeni.masaustu,
        // TBP-126: basarili giriste POS odeme/tamamlama ekrani
        // (Figma 7:609) acilir; ayni generated istemci ve Bearer oturumu
        // paylasilir. null ise kabuk yer tutucu davranisini korur.
        devamEkrani: yonetici == null
            ? null
            : (oturum, cikisYap) => PosEkrani(
                api: yonetici.api,
                oturum: oturum,
                onCikis: cikisYap,
              ),
      ),
    );
  }
}
