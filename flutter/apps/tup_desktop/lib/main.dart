import 'dart:io';

import 'package:material_ui/material_ui.dart';
import 'package:path_provider/path_provider.dart';
import 'package:tup_auth/tup_auth.dart';
import 'package:tup_database/tup_database.dart';

import 'pos/pos_ekrani.dart';

/// Gizli olmayan derleme zamani ayari:
/// `--dart-define=TUP_API_BASE_URL=https://...`.
const _apiTabanAdresi = String.fromEnvironment('TUP_API_BASE_URL');

Future<void> main() async {
  WidgetsFlutterBinding.ensureInitialized();
  final dizin = await getApplicationSupportDirectory();
  runApp(
    TupMasaustuUygulamasi(
      yonetici: oturumYoneticisiOlustur(_apiTabanAdresi),
      // Dosya ilk sorguda acilir; acilamazsa POS satis ekranini acmaz.
      bekleyenler: BekleyenGonderimDeposu(
        TupYerelVeritabani.dosyada(File('${dizin.path}/tup_yerel.db')),
      ),
    ),
  );
}

class TupMasaustuUygulamasi extends StatelessWidget {
  const TupMasaustuUygulamasi({
    super.key,
    required this.yonetici,
    required this.bekleyenler,
  });

  /// `null` ise sunucu adresi yapilandirilmamistir.
  final OturumYoneticisi? yonetici;

  final BekleyenGonderimDeposu bekleyenler;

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
                bekleyenler: bekleyenler,
              ),
      ),
    );
  }
}
