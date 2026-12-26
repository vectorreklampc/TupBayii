import 'package:tup_api/src/generated/model/adres_olusturma_istegi.dart';
import 'package:tup_api/src/generated/model/arac_dispatch_satiri.dart';
import 'package:tup_api/src/generated/model/bildirim.dart';
import 'package:tup_api/src/generated/model/cari_acik_borc_kirilimi.dart';
import 'package:tup_api/src/generated/model/cari_bakiye_rapor_satiri.dart';
import 'package:tup_api/src/generated/model/cari_hareket.dart';
import 'package:tup_api/src/generated/model/cari_hareket_istegi.dart';
import 'package:tup_api/src/generated/model/cari_ozet.dart';
import 'package:tup_api/src/generated/model/dogrulama_detayi.dart';
import 'package:tup_api/src/generated/model/emanet_rapor_satiri.dart';
import 'package:tup_api/src/generated/model/gun_sonu_sayimi.dart';
import 'package:tup_api/src/generated/model/gun_sonu_sayimi_istegi.dart';
import 'package:tup_api/src/generated/model/gunluk_kasa_ozeti.dart';
import 'package:tup_api/src/generated/model/hata.dart';
import 'package:tup_api/src/generated/model/kasa.dart';
import 'package:tup_api/src/generated/model/kasa_acilis_istegi.dart';
import 'package:tup_api/src/generated/model/kasa_acilisi.dart';
import 'package:tup_api/src/generated/model/kasa_gunluk_rapor.dart';
import 'package:tup_api/src/generated/model/kasa_gunluk_rapor_satiri.dart';
import 'package:tup_api/src/generated/model/kredi_sarti.dart';
import 'package:tup_api/src/generated/model/kredi_sarti_istegi.dart';
import 'package:tup_api/src/generated/model/kurye_dispatch_kaynak_versiyonlari.dart';
import 'package:tup_api/src/generated/model/kurye_dispatch_raporu.dart';
import 'package:tup_api/src/generated/model/kurye_dispatch_satiri.dart';
import 'package:tup_api/src/generated/model/list_cari_bakiye_rapor200_response.dart';
import 'package:tup_api/src/generated/model/list_customer_addresses200_response.dart';
import 'package:tup_api/src/generated/model/list_customer_cari_hareketler200_response.dart';
import 'package:tup_api/src/generated/model/list_kasalar200_response.dart';
import 'package:tup_api/src/generated/model/list_notifications200_response.dart';
import 'package:tup_api/src/generated/model/list_products200_response.dart';
import 'package:tup_api/src/generated/model/list_sales200_response.dart';
import 'package:tup_api/src/generated/model/list_sessions200_response.dart';
import 'package:tup_api/src/generated/model/list_stock200_response.dart';
import 'package:tup_api/src/generated/model/list_stock_movements200_response.dart';
import 'package:tup_api/src/generated/model/list_stok_lokasyonlar200_response.dart';
import 'package:tup_api/src/generated/model/list_tup_turleri200_response.dart';
import 'package:tup_api/src/generated/model/mevcut_operator_oturumu.dart';
import 'package:tup_api/src/generated/model/mevcut_oturum.dart';
import 'package:tup_api/src/generated/model/musteri.dart';
import 'package:tup_api/src/generated/model/musteri_adresi.dart';
import 'package:tup_api/src/generated/model/musteri_guncelleme_istegi.dart';
import 'package:tup_api/src/generated/model/musteri_olusturma_istegi.dart';
import 'package:tup_api/src/generated/model/musteri_pasiflestirme_istegi.dart';
import 'package:tup_api/src/generated/model/oturum_acma_istegi.dart';
import 'package:tup_api/src/generated/model/oturum_ozeti.dart';
import 'package:tup_api/src/generated/model/oturum_sonlandirma_sonucu.dart';
import 'package:tup_api/src/generated/model/oturum_yaniti.dart';
import 'package:tup_api/src/generated/model/para_tutari.dart';
import 'package:tup_api/src/generated/model/parola_degistirme_istegi.dart';
import 'package:tup_api/src/generated/model/parola_degistirme_yaniti.dart';
import 'package:tup_api/src/generated/model/satis.dart';
import 'package:tup_api/src/generated/model/satis_gunluk_rapor.dart';
import 'package:tup_api/src/generated/model/satis_gunluk_rapor_satiri.dart';
import 'package:tup_api/src/generated/model/satis_iptal_istegi.dart';
import 'package:tup_api/src/generated/model/satis_kalemi_istegi.dart';
import 'package:tup_api/src/generated/model/satis_kalemi_sonucu.dart';
import 'package:tup_api/src/generated/model/satis_odeme_istegi.dart';
import 'package:tup_api/src/generated/model/satis_odeme_sonucu.dart';
import 'package:tup_api/src/generated/model/satis_tamamlama_istegi.dart';
import 'package:tup_api/src/generated/model/satis_taslak_tamamlama_istegi.dart';
import 'package:tup_api/src/generated/model/satis_ters_istegi.dart';
import 'package:tup_api/src/generated/model/sayfalama.dart';
import 'package:tup_api/src/generated/model/search_customers_by_phone200_response.dart';
import 'package:tup_api/src/generated/model/sistem_saglik.dart';
import 'package:tup_api/src/generated/model/stok_duzeltme_istegi.dart';
import 'package:tup_api/src/generated/model/stok_hareketi.dart';
import 'package:tup_api/src/generated/model/stok_kalemi.dart';
import 'package:tup_api/src/generated/model/stok_lokasyon.dart';
import 'package:tup_api/src/generated/model/stok_rapor_satiri.dart';
import 'package:tup_api/src/generated/model/tenant_provisioning_baslatma_istegi.dart';
import 'package:tup_api/src/generated/model/tenant_provisioning_durum.dart';
import 'package:tup_api/src/generated/model/teslimat_basarisiz_neden_satiri.dart';
import 'package:tup_api/src/generated/model/teslimat_performans_raporu.dart';
import 'package:tup_api/src/generated/model/teslimat_performans_satiri.dart';
import 'package:tup_api/src/generated/model/tup_arac_stok_raporu.dart';
import 'package:tup_api/src/generated/model/tup_turu.dart';
import 'package:tup_api/src/generated/model/urun.dart';
import 'package:tup_api/src/generated/model/urun_fiyati.dart';
import 'package:tup_api/src/generated/model/yonetici_dashboard.dart';
import 'package:tup_api/src/generated/model/yonetici_dashboard_finans.dart';
import 'package:tup_api/src/generated/model/yonetici_dashboard_satis.dart';
import 'package:tup_api/src/generated/model/yonetici_dashboard_stok.dart';
import 'package:tup_api/src/generated/model/yonetici_dashboard_teslimat.dart';

final _regList = RegExp(r'^List<(.*)>$');
final _regSet = RegExp(r'^Set<(.*)>$');
final _regMap = RegExp(r'^Map<String,(.*)>$');

ReturnType deserialize<ReturnType, BaseType>(
  dynamic value,
  String targetType, {
  bool growable = true,
}) {
  switch (targetType) {
    case 'String':
      return '$value' as ReturnType;
    case 'int':
      return (value is int ? value : int.parse('$value')) as ReturnType;
    case 'bool':
      if (value is bool) {
        return value as ReturnType;
      }
      final valueString = '$value'.toLowerCase();
      return (valueString == 'true' || valueString == '1') as ReturnType;
    case 'double':
      return (value is double ? value : double.parse('$value')) as ReturnType;
    case 'AdresOlusturmaIstegi':
      return AdresOlusturmaIstegi.fromJson(value as Map<String, dynamic>)
          as ReturnType;
    case 'AracDispatchSatiri':
      return AracDispatchSatiri.fromJson(value as Map<String, dynamic>)
          as ReturnType;
    case 'Bildirim':
      return Bildirim.fromJson(value as Map<String, dynamic>) as ReturnType;
    case 'CariAcikBorcKirilimi':
      return CariAcikBorcKirilimi.fromJson(value as Map<String, dynamic>)
          as ReturnType;
    case 'CariBakiyeRaporSatiri':
      return CariBakiyeRaporSatiri.fromJson(value as Map<String, dynamic>)
          as ReturnType;
    case 'CariHareket':
      return CariHareket.fromJson(value as Map<String, dynamic>) as ReturnType;
    case 'CariHareketIstegi':
      return CariHareketIstegi.fromJson(value as Map<String, dynamic>)
          as ReturnType;
    case 'CariHareketTuru':
    case 'CariOzet':
      return CariOzet.fromJson(value as Map<String, dynamic>) as ReturnType;
    case 'DegisimIzinSonucu':
    case 'DogrulamaDetayi':
      return DogrulamaDetayi.fromJson(value as Map<String, dynamic>)
          as ReturnType;
    case 'EmanetRaporSatiri':
      return EmanetRaporSatiri.fromJson(value as Map<String, dynamic>)
          as ReturnType;
    case 'GunSonuDurumu':
    case 'GunSonuSayimi':
      return GunSonuSayimi.fromJson(value as Map<String, dynamic>)
          as ReturnType;
    case 'GunSonuSayimiIstegi':
      return GunSonuSayimiIstegi.fromJson(value as Map<String, dynamic>)
          as ReturnType;
    case 'GunlukKasaOzeti':
      return GunlukKasaOzeti.fromJson(value as Map<String, dynamic>)
          as ReturnType;
    case 'Hata':
      return Hata.fromJson(value as Map<String, dynamic>) as ReturnType;
    case 'Kasa':
      return Kasa.fromJson(value as Map<String, dynamic>) as ReturnType;
    case 'KasaAcilisIstegi':
      return KasaAcilisIstegi.fromJson(value as Map<String, dynamic>)
          as ReturnType;
    case 'KasaAcilisi':
      return KasaAcilisi.fromJson(value as Map<String, dynamic>) as ReturnType;
    case 'KasaGunlukRapor':
      return KasaGunlukRapor.fromJson(value as Map<String, dynamic>)
          as ReturnType;
    case 'KasaGunlukRaporSatiri':
      return KasaGunlukRaporSatiri.fromJson(value as Map<String, dynamic>)
          as ReturnType;
    case 'KrediDurumu':
    case 'KrediSarti':
      return KrediSarti.fromJson(value as Map<String, dynamic>) as ReturnType;
    case 'KrediSartiIstegi':
      return KrediSartiIstegi.fromJson(value as Map<String, dynamic>)
          as ReturnType;
    case 'KuryeDispatchKaynakVersiyonlari':
      return KuryeDispatchKaynakVersiyonlari.fromJson(
            value as Map<String, dynamic>,
          )
          as ReturnType;
    case 'KuryeDispatchRaporu':
      return KuryeDispatchRaporu.fromJson(value as Map<String, dynamic>)
          as ReturnType;
    case 'KuryeDispatchSatiri':
      return KuryeDispatchSatiri.fromJson(value as Map<String, dynamic>)
          as ReturnType;
    case 'ListCariBakiyeRapor200Response':
      return ListCariBakiyeRapor200Response.fromJson(
            value as Map<String, dynamic>,
          )
          as ReturnType;
    case 'ListCustomerAddresses200Response':
      return ListCustomerAddresses200Response.fromJson(
            value as Map<String, dynamic>,
          )
          as ReturnType;
    case 'ListCustomerCariHareketler200Response':
      return ListCustomerCariHareketler200Response.fromJson(
            value as Map<String, dynamic>,
          )
          as ReturnType;
    case 'ListKasalar200Response':
      return ListKasalar200Response.fromJson(value as Map<String, dynamic>)
          as ReturnType;
    case 'ListNotifications200Response':
      return ListNotifications200Response.fromJson(
            value as Map<String, dynamic>,
          )
          as ReturnType;
    case 'ListProducts200Response':
      return ListProducts200Response.fromJson(value as Map<String, dynamic>)
          as ReturnType;
    case 'ListSales200Response':
      return ListSales200Response.fromJson(value as Map<String, dynamic>)
          as ReturnType;
    case 'ListSessions200Response':
      return ListSessions200Response.fromJson(value as Map<String, dynamic>)
          as ReturnType;
    case 'ListStock200Response':
      return ListStock200Response.fromJson(value as Map<String, dynamic>)
          as ReturnType;
    case 'ListStockMovements200Response':
      return ListStockMovements200Response.fromJson(
            value as Map<String, dynamic>,
          )
          as ReturnType;
    case 'ListStokLokasyonlar200Response':
      return ListStokLokasyonlar200Response.fromJson(
            value as Map<String, dynamic>,
          )
          as ReturnType;
    case 'ListTupTurleri200Response':
      return ListTupTurleri200Response.fromJson(value as Map<String, dynamic>)
          as ReturnType;
    case 'MevcutOperatorOturumu':
      return MevcutOperatorOturumu.fromJson(value as Map<String, dynamic>)
          as ReturnType;
    case 'MevcutOturum':
      return MevcutOturum.fromJson(value as Map<String, dynamic>) as ReturnType;
    case 'Musteri':
      return Musteri.fromJson(value as Map<String, dynamic>) as ReturnType;
    case 'MusteriAdresi':
      return MusteriAdresi.fromJson(value as Map<String, dynamic>)
          as ReturnType;
    case 'MusteriGuncellemeIstegi':
      return MusteriGuncellemeIstegi.fromJson(value as Map<String, dynamic>)
          as ReturnType;
    case 'MusteriOlusturmaIstegi':
      return MusteriOlusturmaIstegi.fromJson(value as Map<String, dynamic>)
          as ReturnType;
    case 'MusteriPasiflestirmeIstegi':
      return MusteriPasiflestirmeIstegi.fromJson(value as Map<String, dynamic>)
          as ReturnType;
    case 'MusteriTuru':
    case 'OturumAcmaIstegi':
      return OturumAcmaIstegi.fromJson(value as Map<String, dynamic>)
          as ReturnType;
    case 'OturumOzeti':
      return OturumOzeti.fromJson(value as Map<String, dynamic>) as ReturnType;
    case 'OturumSonlandirmaSonucu':
      return OturumSonlandirmaSonucu.fromJson(value as Map<String, dynamic>)
          as ReturnType;
    case 'OturumYaniti':
      return OturumYaniti.fromJson(value as Map<String, dynamic>) as ReturnType;
    case 'ParaTutari':
      return ParaTutari.fromJson(value as Map<String, dynamic>) as ReturnType;
    case 'ParolaDegistirmeIstegi':
      return ParolaDegistirmeIstegi.fromJson(value as Map<String, dynamic>)
          as ReturnType;
    case 'ParolaDegistirmeYaniti':
      return ParolaDegistirmeYaniti.fromJson(value as Map<String, dynamic>)
          as ReturnType;
    case 'Satis':
      return Satis.fromJson(value as Map<String, dynamic>) as ReturnType;
    case 'SatisDurumu':
    case 'SatisGunlukRapor':
      return SatisGunlukRapor.fromJson(value as Map<String, dynamic>)
          as ReturnType;
    case 'SatisGunlukRaporSatiri':
      return SatisGunlukRaporSatiri.fromJson(value as Map<String, dynamic>)
          as ReturnType;
    case 'SatisIptalIstegi':
      return SatisIptalIstegi.fromJson(value as Map<String, dynamic>)
          as ReturnType;
    case 'SatisKalemiIstegi':
      return SatisKalemiIstegi.fromJson(value as Map<String, dynamic>)
          as ReturnType;
    case 'SatisKalemiSonucu':
      return SatisKalemiSonucu.fromJson(value as Map<String, dynamic>)
          as ReturnType;
    case 'SatisOdemeIstegi':
      return SatisOdemeIstegi.fromJson(value as Map<String, dynamic>)
          as ReturnType;
    case 'SatisOdemeSonucu':
      return SatisOdemeSonucu.fromJson(value as Map<String, dynamic>)
          as ReturnType;
    case 'SatisOdemeTuru':
    case 'SatisTamamlamaIstegi':
      return SatisTamamlamaIstegi.fromJson(value as Map<String, dynamic>)
          as ReturnType;
    case 'SatisTaslakTamamlamaIstegi':
      return SatisTaslakTamamlamaIstegi.fromJson(value as Map<String, dynamic>)
          as ReturnType;
    case 'SatisTersIstegi':
      return SatisTersIstegi.fromJson(value as Map<String, dynamic>)
          as ReturnType;
    case 'Sayfalama':
      return Sayfalama.fromJson(value as Map<String, dynamic>) as ReturnType;
    case 'SearchCustomersByPhone200Response':
      return SearchCustomersByPhone200Response.fromJson(
            value as Map<String, dynamic>,
          )
          as ReturnType;
    case 'SistemSaglik':
      return SistemSaglik.fromJson(value as Map<String, dynamic>) as ReturnType;
    case 'StokDuzeltmeIstegi':
      return StokDuzeltmeIstegi.fromJson(value as Map<String, dynamic>)
          as ReturnType;
    case 'StokHareketi':
      return StokHareketi.fromJson(value as Map<String, dynamic>) as ReturnType;
    case 'StokKalemi':
      return StokKalemi.fromJson(value as Map<String, dynamic>) as ReturnType;
    case 'StokLokasyon':
      return StokLokasyon.fromJson(value as Map<String, dynamic>) as ReturnType;
    case 'StokLokasyonTuru':
    case 'StokRaporSatiri':
      return StokRaporSatiri.fromJson(value as Map<String, dynamic>)
          as ReturnType;
    case 'TenantProvisioningBaslatmaIstegi':
      return TenantProvisioningBaslatmaIstegi.fromJson(
            value as Map<String, dynamic>,
          )
          as ReturnType;
    case 'TenantProvisioningDurum':
      return TenantProvisioningDurum.fromJson(value as Map<String, dynamic>)
          as ReturnType;
    case 'TeslimatBasarisizNedenSatiri':
      return TeslimatBasarisizNedenSatiri.fromJson(
            value as Map<String, dynamic>,
          )
          as ReturnType;
    case 'TeslimatPerformansRaporu':
      return TeslimatPerformansRaporu.fromJson(value as Map<String, dynamic>)
          as ReturnType;
    case 'TeslimatPerformansSatiri':
      return TeslimatPerformansSatiri.fromJson(value as Map<String, dynamic>)
          as ReturnType;
    case 'TupAracStokRaporu':
      return TupAracStokRaporu.fromJson(value as Map<String, dynamic>)
          as ReturnType;
    case 'TupDurumu':
    case 'TupTuru':
      return TupTuru.fromJson(value as Map<String, dynamic>) as ReturnType;
    case 'Urun':
      return Urun.fromJson(value as Map<String, dynamic>) as ReturnType;
    case 'UrunFiyati':
      return UrunFiyati.fromJson(value as Map<String, dynamic>) as ReturnType;
    case 'VadeAsimDilimi':
    case 'YoneticiDashboard':
      return YoneticiDashboard.fromJson(value as Map<String, dynamic>)
          as ReturnType;
    case 'YoneticiDashboardFinans':
      return YoneticiDashboardFinans.fromJson(value as Map<String, dynamic>)
          as ReturnType;
    case 'YoneticiDashboardSatis':
      return YoneticiDashboardSatis.fromJson(value as Map<String, dynamic>)
          as ReturnType;
    case 'YoneticiDashboardStok':
      return YoneticiDashboardStok.fromJson(value as Map<String, dynamic>)
          as ReturnType;
    case 'YoneticiDashboardTeslimat':
      return YoneticiDashboardTeslimat.fromJson(value as Map<String, dynamic>)
          as ReturnType;
    default:
      RegExpMatch? match;

      if (value is List && (match = _regList.firstMatch(targetType)) != null) {
        targetType = match![1]!; // ignore: parameter_assignments
        return value
                .map<BaseType>(
                  (dynamic v) => deserialize<BaseType, BaseType>(
                    v,
                    targetType,
                    growable: growable,
                  ),
                )
                .toList(growable: growable)
            as ReturnType;
      }
      if (value is Set && (match = _regSet.firstMatch(targetType)) != null) {
        targetType = match![1]!; // ignore: parameter_assignments
        return value
                .map<BaseType>(
                  (dynamic v) => deserialize<BaseType, BaseType>(
                    v,
                    targetType,
                    growable: growable,
                  ),
                )
                .toSet()
            as ReturnType;
      }
      if (value is Map && (match = _regMap.firstMatch(targetType)) != null) {
        targetType = match![1]!.trim(); // ignore: parameter_assignments
        return Map<String, BaseType>.fromIterables(
              value.keys as Iterable<String>,
              value.values.map(
                (dynamic v) => deserialize<BaseType, BaseType>(
                  v,
                  targetType,
                  growable: growable,
                ),
              ),
            )
            as ReturnType;
      }
      break;
  }
  throw Exception('Cannot deserialize');
}
