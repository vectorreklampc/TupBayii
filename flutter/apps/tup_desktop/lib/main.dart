import 'package:flutter/material.dart';
import 'package:tup_auth/tup_auth.dart';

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
    return MaterialApp(
      title: 'TüpBayi',
      home: GirisKabugu(yonetici: yonetici, duzen: GirisDuzeni.masaustu),
    );
  }
}
