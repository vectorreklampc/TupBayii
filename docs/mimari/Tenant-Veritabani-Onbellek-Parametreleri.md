# Tenant Veritabanı Data Source Önbellek Parametreleri

**Jira:** `TBP-63`
**Durum:** Geçici değerler — `TBP-71` (100+ tenant PoC) ölçümüyle kesinleşir
**Normatif dayanaklar:** ADR-015, `INV-TEN-003`, `INV-TEN-004`

Bu belge `TenantVeritabaniDataSourceOnbellegi` ve `TenantBaglantiCozucusu` için
seçilen ara parametreleri, bağlantı bütçesi matematiğini ve ölçüm kanıtını kaydeder.
ADR-015'in `TBP-63`'e devrettiği parametre kararının yeridir; nihai değerler `TBP-71`'dir.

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
