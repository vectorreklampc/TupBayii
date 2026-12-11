# Tenant Veritabanı Data Source Önbellek Parametreleri

**Jira:** `TBP-63`
**Durum:** Kesinleşmiş — `TBP-71` PoC ölçümüyle doğrulandı (2026-12-11)
**Normatif dayanaklar:** ADR-015, `INV-TEN-003`, `INV-TEN-004`

Bu belge `TenantVeritabaniDataSourceOnbellegi` ve `TenantBaglantiCozucusu` için
seçilen ara parametreleri, bağlantı bütçesi matematiğini ve ölçüm kanıtını kaydeder.
ADR-015'in `TBP-63`'e devrettiği parametre kararının yeridir; `TBP-71` PoC ölçümüyle nihai durum §5'tedir.

## 1. Bağlantı bütçesi

```
client-side bağlantı bütçesi = onbellek kapasitesi × MaxPoolSize
```

Önbellek dolu iken uygulama sürecinin açabileceği fiziksel PostgreSQL bağlantısı bu
çarpımı aşamaz. `MaxPoolSize` connection string'de açıkça zorlanır; Npgsql varsayılanına
(100) bırakılmaz çünkü kapasite × 100 bütçeyi anlamsız kılar.

PgBouncer önünde bu bütçe **client-side**'dır: PgBouncer `default_pool_size` ile
server-side bağlantı sayısını ayrıca sınırlar. `MaxPoolSize` değeri PgBouncer'ın client
kabul kapasitesine (`max_client_conn` ve `pool_size × pool_mode` davranışına) göre
ortam başına ayarlanır.

## 2. Ara parametreler

| Ayar (`TenantDataSourceCache:*`) | Varsayılan | Anlam | Dayanak |
|---|---|---|---|
| `Capacity` | 100 | Önbellekteki maksimum canlı `NpgsqlDataSource` | `TBP-71`'in 100+ tenant hedefi |
| `MaxPoolSize` | 10 | Tenant DB başına maksimum havuz bağlantısı | Bütçe: 100×10 = 1000 client-side bağlantı; PgBouncer server-side'ı ayrı sınırlar |
| `MaxLifetime` | 1 saat | Data source'un oluşturulduktan sonraki azami ömrü | Secret rotation ve metadata değişiminin üst sınırı |
| `IdleLifetime` | 10 dk | Son kiralama iadesinden sonraki bekleme | Sıcak tenant sıklığı; PoC ölçümüyle daralabilir |
| `SweepInterval` | 1 dk | Temizleme turu aralığı | Idle/lifetime etkinleşme gecikmesi üst sınırı |
| `ConnectionValidationTimeout` | 5 sn | Kiralama öncesi bağlantı doğrulama zaman aşımı | Ölü bağlantının isteği tutma süresi |

`MaxPoolSize` dışındaki süreler `TenantVeritabaniDataSourceOnbellegiSecenekleri`'nin
doğruladığı pozitif değerlerdir; `MaxPoolSize` `TenantBaglantiCozucusu` ctor'unda
pozitif olarak zorlanır.

## 3. Ölçüm kanıtı

`TenantBaglantiOnbellekOlcumTests` (Entegrasyon, testcontainer postgres):

- **Bütçe sınırı:** 10 tenant, kapasite 4, `MaxPoolSize` 4 → `pg_stat_activity`'de
  gözlemlenen canli bağlantı ≤ kapasite × havuz (16) ve tahliye sonrası ≤ kapasite (4);
  tahliye sayacı ≥ 6.
- **Yaşam döngüsü ölçülebilirliği:** kapasite içinde tekrar turunda hit/miss sayaçları
  deterministik (4/4), tahliye 0; `MeterAdi` altındaki
  `tbp.tenancy.datasource.*` sayaçları `MeterListener` ile okunur.
- Bellek farkı test çıktısına yazılır (bilgilendirme; sert sınır `TBP-71`'de ölçülür).

## 4. TBP-71'de yeniden doğrulanacaklar

- 100+ tenant'ta `Capacity × MaxPoolSize` çarpımının gerçek bağlantı ve bellek maliyeti;
- `IdleLifetime`/`MaxLifetime`'ın sıcak-tenant dağılımına uyumu;
- `MaxPoolSize`'ın PgBouncer `default_pool_size` ile ilişkisi;
- tek instance ötesinde toplam bütçe (instance sayısı × çarpım).

## 5. TBP-71 PoC ölçüm sonucu (2026-12-11)

`TenantBaglantiPocTests.YuzUstuTenant_ButceBellekVeIzolasyonKorunur`
(testcontainer postgres, üretim varsayılanları: kapasite 100, `MaxPoolSize` 10):

```
tenant=120  kapasite=100  havuz=10
sunucu-baglanti=100  butce=1000
bellek-farki=14.060.224 bayt (~13,4 MB / ~117 KB data source başına)
sure=6674 ms (120 cozumle+acilis+sorgu, ~56 ms/tenant)
hit=0  miss=120  tahliye=20  olusturma=120  baglanti-hatasi=0
```

`TenantBaglantiPocTests.EszamanliErisimde_HavuzUstSiniriZorlanir` (eşzamanlı faz):

```
tenant=8  istek/tenant=30  havuz=10  kalan-baglanti=80 (= 8 × 10)
```

8 sıcak tenant'a aynı anda 30'ar bağlantı istemi açıldı (240 görev); gözlemci
her örneklemede `pg_stat_activity`'yi `datname` bazında saydı. Havuz başına
gözlemlenen üst sınır hiçbir örnekte 10'u aşmadı; tur sonunda her havuz tam
`MaxPoolSize`'a dolmuş olarak 80 canlı bağlantıda sabitlendi.

Gözlemler ve §4'teki açık maddelerin kapanışı:

- **Bağlantı bütçesi:** iki fazda kanıtlı — ardışık erişimde 120 tenant'a karşı
  canlı bağlantı 100'de sabitlendi (= kapasite; havuz başına 1 bağlantı);
  eşzamanlı erişimde havuz başına 30 istek altında tenant başına `MaxPoolSize`
  =10 üst sınırı `pg_stat_activity` örneklemesinde aşılmadı. Üst sınır
  `kapasite × MaxPoolSize` = 1000 her iki fazda da tuttu; tahliye sayısı 20
  (120 − 100) assert edilerek beklendiği gibi doğrulandı.
- **Bellek:** 120 data source için ~13,4 MB yönetilen bellek farkı
  (~117 KB/data source). Kapasite 100'de ~12 MB — kabul edilebilir; test 512 MB
  sert üst sınırıyla korunuyor.
- **İzolasyon:** 120/120 kiralamada `current_database()` kendi tenant DB'sini,
  `current_user` beklenen rolü döndürdü — INV-TEN-004 PoC ölçeğinde kanıtlı.
- **IdleLifetime/MaxLifetime:** PoC sıralı sentetik erişimle çalıştı; sıcak-tenant
  dağılımı gerçek trafikte farklıdır. Değerler değiştirilmedi; üretim metrikleriyle
  (`tbp.tenancy.datasource.*`) yeniden değerlendirme açık bırakıldı.
- **MaxPoolSize ↔ PgBouncer:** client-side tavan 1000 bağlantı/instance;
  PgBouncer `default_pool_size`/`max_client_conn` ile server-side'ı ayrı sınırlar.
  Ortam başına eşleştirme dağıtım kararıdır (bu belgeyle kapatılmaz).
- **Instance ötesi bütçe:** toplam client-side tavan =
  `instance_sayısı × 100 × 10`. Tek instance'da 1000; PgBouncer arkasında
  server-side maliyeti pool_mode'a göre çok daha düşük kalır.
