/// Sozlesme §3 offline yetenek matrisi — `Acik` komut tiplerinin kapali
/// kumesi. Kume disindaki tip zarfa alinamaz (`KOMUT_TIPI_BILINMIYOR`);
/// `Kapali` tipler (ters-satis, Accounting, Inventory, Orders vb.) da bu
/// kumede degildir — kume = yalniz Acik satirlari.
abstract final class KomutTipiKumesi {
  static const Set<String> acik = {
    'satis-taslak-olustur',
    'satis-kalem-ekle',
    'satis-kalem-cikar',
    'satis-tamamla',
    'gorev-yola-cik',
    'teslimat-basarisiz-bildir',
    'teslim-et',
  };

  /// §3 `Pending` etkili alt kume: finansal/stok etkisi server tek-tx'inde
  /// uretilir; client'ta bakiye degismis gosterilmez, pending rozeti zorunlu.
  static const Set<String> pendingEtkili = {'satis-tamamla', 'teslim-et'};

  static bool acikMi(String komutTipi) => acik.contains(komutTipi);

  static bool pendingEtkiliMi(String komutTipi) =>
      pendingEtkili.contains(komutTipi);
}
