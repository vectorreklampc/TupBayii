//
// AUTO-GENERATED FILE, DO NOT MODIFY!
//

// ignore_for_file: unused_element
import 'package:tup_api/src/generated/model/satis_odeme_istegi.dart';
import 'package:tup_api/src/generated/model/satis_kalemi_istegi.dart';
import 'package:tup_api/src/generated/model/para_tutari.dart';
import 'package:json_annotation/json_annotation.dart';

part 'satis_tamamlama_istegi.g.dart';

@JsonSerializable(
  checked: true,
  createToJson: true,
  disallowUnrecognizedKeys: false,
  explicitToJson: true,
)
class SatisTamamlamaIstegi {
  /// Returns a new [SatisTamamlamaIstegi] instance.
  SatisTamamlamaIstegi({
    this.taslak = false,

    this.musteriId,

    this.aracLokasyonId,

    this.musteriLokasyonId,

    required this.kalemler,

    this.odemeler,

    this.indirimTutari,

    this.indirimGerekcesi,

    this.fiyatOnayKullaniciId,

    this.kasaId,

    this.subeId,
  });

  /// true: yalniz Taslak kaydi acilir (lokasyon/odeme zorunlu degil, stok/cari etkisi yok). false: tek adimda Tamamlandi.
  @JsonKey(
    defaultValue: false,
    name: r'taslak',
    required: false,
    includeIfNull: false,
  )
  final bool? taslak;

  /// Cari odeme satiri veya pozitif depozito varsa zorunludur.
  @JsonKey(name: r'musteriId', required: false, includeIfNull: false)
  final String? musteriId;

  /// Dolunun ciktigi arac lokasyonu (stok_lokasyon id).
  @JsonKey(name: r'aracLokasyonId', required: false, includeIfNull: false)
  final String? aracLokasyonId;

  /// Teslim/iade lokasyonu (musteri stok lokasyonu id).
  @JsonKey(name: r'musteriLokasyonId', required: false, includeIfNull: false)
  final String? musteriLokasyonId;

  @JsonKey(name: r'kalemler', required: true, includeIfNull: false)
  final List<SatisKalemiIstegi> kalemler;

  /// Odeme satirlari; toplamlari genel_toplam'i karsilamalidir.
  @JsonKey(name: r'odemeler', required: false, includeIfNull: false)
  final List<SatisOdemeIstegi>? odemeler;

  /// Satis-duzeyi indirim; urun ara toplamini asamaz, depozito indirilemez.
  @JsonKey(name: r'indirimTutari', required: false, includeIfNull: false)
  final ParaTutari? indirimTutari;

  /// indirimTutari>0 iken zorunlu.
  @JsonKey(name: r'indirimGerekcesi', required: false, includeIfNull: false)
  final String? indirimGerekcesi;

  /// Yonetici onayinin kullanici kimligi snapshot'i; politika isletme ayarindan okunur.
  @JsonKey(name: r'fiyatOnayKullaniciId', required: false, includeIfNull: false)
  final String? fiyatOnayKullaniciId;

  /// POS kasa context'i. taslak=false ve Cari disinda odeme satiri varsa zorunludur (sozlesme 2.5); o satirlarin kasa etkisi SatisTahsilat koprusu olarak ayni islemde yazilir. Tamamen Cari satista opsiyoneldir.
  @JsonKey(name: r'kasaId', required: false, includeIfNull: false)
  final String? kasaId;

  /// kasaId ile birlikte verilir; sahip kasanin bu subeye aitligini dogrular (uyumsuzlukta 422 KASA_UYGUNSUZ).
  @JsonKey(name: r'subeId', required: false, includeIfNull: false)
  final String? subeId;

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is SatisTamamlamaIstegi &&
          other.taslak == taslak &&
          other.musteriId == musteriId &&
          other.aracLokasyonId == aracLokasyonId &&
          other.musteriLokasyonId == musteriLokasyonId &&
          other.kalemler == kalemler &&
          other.odemeler == odemeler &&
          other.indirimTutari == indirimTutari &&
          other.indirimGerekcesi == indirimGerekcesi &&
          other.fiyatOnayKullaniciId == fiyatOnayKullaniciId &&
          other.kasaId == kasaId &&
          other.subeId == subeId;

  @override
  int get hashCode =>
      taslak.hashCode +
      musteriId.hashCode +
      aracLokasyonId.hashCode +
      musteriLokasyonId.hashCode +
      kalemler.hashCode +
      odemeler.hashCode +
      indirimTutari.hashCode +
      indirimGerekcesi.hashCode +
      fiyatOnayKullaniciId.hashCode +
      kasaId.hashCode +
      subeId.hashCode;

  factory SatisTamamlamaIstegi.fromJson(Map<String, dynamic> json) =>
      _$SatisTamamlamaIstegiFromJson(json);

  Map<String, dynamic> toJson() => _$SatisTamamlamaIstegiToJson(this);

  @override
  String toString() {
    return toJson().toString();
  }
}
