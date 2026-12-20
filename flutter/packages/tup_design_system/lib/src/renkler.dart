import 'package:flutter/painting.dart';

/// Figma `unveOhyF2AlrBYA34ez6x6` giris ekranlarindan alinan renkler.
abstract final class TupRenkler {
  static const tuval = Color(0xFFF4F7FB);
  static const yuzey = Color(0xFFFFFFFF);
  static const kenarlik = Color(0xFFE2E8F0);
  static const birincil = Color(0xFF0B6BFF);
  static const metin = Color(0xFF111827);
  static const ikincilMetin = Color(0xFF64748B);
  static const hataZemini = Color(0xFFFFF0F2);
  static const hataMetni = Color(0xFFB91C1C);

  // Basari bandi Figma baglaminda verilmedi; gorsel dogrulama bekliyor.
  static const basariZemini = Color(0xFFECFDF5);
  static const basariMetni = Color(0xFF047857);

  // Senkron-bekliyor/bilgi bandi (TBP-162): Figma dogrulamasi bekliyor.
  static const bilgiZemini = Color(0xFFFFFBEB);
  static const bilgiMetni = Color(0xFFB45309);
}
