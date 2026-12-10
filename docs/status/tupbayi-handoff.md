# tupbayi-handoff.md — Teslim ve İletişim Kaydı

> Uygulayıcı ajan her iş paketi tesliminde `WORK_DONE` kaydı, durdurulmuş
> kararlarda `QUESTION` kaydı yazar. Yeni kayıtlar en alta eklenir.

## Format

```
### WORK_DONE | TBP-<no> | <tarih>
- Dal/commit: ...
- Kapsam: ...
- Acceptance kanıtı: <test adı + çıkış kodu + kanıt özeti>
- Çalıştırılan doğrulamalar: <komutlar + sonuçlar>
- Atlanan/koşamayan: ...
- Açık riskler / insan onayı gerekenler: ...
```

---

### WORK_DONE | TBP-249 | 2026-12-10
- Dal/commit: `feature/tbp-249-pilot-auth` → PR #35 merge
- Kapsam: Identity modülü (pilot kullanıcı + session kalıcılığı, login abuse
  kontrolleri), doğrulanmış session'dan tenant çözümleme (fail-closed),
  Flutter güvenli session çekirdeği + pilot login shell
- Acceptance kanıtı: BirimTests 30/30, MimariTests 61/61, EntegrasyonTests
  (Testcontainers Postgres) 127/127
- Doğrulamalar: `dotnet build` 0/0, `dotnet format --verify` temiz
- Ek düzeltmeler: regen admin-web client (MevcutOturum), pubspec.lock `listen`

### WORK_DONE | TBP-60 | 2026-12-10
- Dal/commit: `feature/tbp-60-metadata-secret` → PR #37 merge
- Kapsam: OpenBao entegrasyonu (AppRole giriş, wrapped secret-id teslimi,
  tenant secret okuyucu), compose.openbao.yaml, Dockerfile.api/operator,
  Flutter tup_auth paketi
- Acceptance kanıtı: BirimTests 30/30, MimariTests 66/66, EntegrasyonTests
  523/523

### WORK_DONE | infra | 2026-12-10
- Kapsam: main koruması kaldırıldı (VectorPos modeli), CI güvenlik kapıları
  onarıldı (braces istisnası + undici + next 16.5.1), PR #36 merge
- Kayıt: bu status dosya seti oluşturuldu (driver/todo/handoff/review)

### WORK_DONE | TBP-61 | 2026-12-10
- Dal/commit: `feature/tbp-61-tenant-provisioning` → PR #38 merge
- Kapsam: `TenantProvisioningIsi` aggregate'i (SOT-PRV-001 / SM-TEN-001) —
  kapali `ProvisioningDurumu` enum'u, tanimli gecis grafigi
  (Kuyrukta→Calisiyor→Tamamlandi/Hatali/Basarisiz, Hatali→Kuyrukta retry,
  Kuyrukta→IptalEdildi; terminallerden cikis yok), gecersiz geciste
  `PRV_GECIS_GECERSIZ` fail-closed. `tenant_provisioning_isi` tablosu:
  durum kapali-kume check kisiti, `tenant_id` unique (atomik idempotent
  claim), deneme sayisi, son hata kodu, `xmin` optimistic concurrency.
  Down migration'i satir varken `object_not_in_prerequisite_state` redder.
- Acceptance kaniti: BirimTests 55/55 (TenantProvisioningIsiTests — tam
  gecis grafigi + terminal/uygunsuz gecis reddi), MimariTests 67/67,
  EntegrasyonTests 532/532 (pg_catalog sema oracle'i, unique/FK/check
  kisitlari, eszamanli guncelleme concurrency ret'i, korumali Down)
- Dogrulamalar: `dotnet build` Release 0/0, `dotnet format --verify` PASS
- Ek duzeltme: testcontainer postgres `max_connections=500` (530+ testin
  Npgsql havuzu varsayilan 100 limitini asip 53300 uretiyordu)
- Acik riskler: worker/orchestrator tarafi yok — isi kuyruga alip
  calistiran bilesen sonraki ticket'in kapsami (ADR-016 devami)

## WORK_DONE — TBP-62 (2026-12-11)

Server-side TenantConnectionResolver (`TenantBaglantiCozucusu`, Tenancy.Altyapi):
DogrulanmisTenantBaglami -> TenantVeritabaniMetadataSaglayicisi (Master DB, tenancy_runtime)
-> ITenantVeritabaniParolaOkuyucu (Api kompozisyonunda DenetimliTenantVeritabaniParolaOkuyucu
uzerinden TenantSecretAuditKapisi audit'li) -> ADR-015 bayrakli Npgsql baglanti dizesi
(Pooling=true, NoResetOnClose=true, Multiplexing=false, IncludeErrorDetail=false) ->
TenantVeritabaniDataSourceOnbellegi bounded kiralama.

DI: TenantDataSourceCache:Capacity/MaxLifetime/IdleLifetime/SweepInterval/
ConnectionValidationTimeout ayarlariyla singleton onbellek + scoped resolver
(AddTenantSecretOkumaYolu icinde). Fail-closed: metadata/secret/adret hatasi parola
salmaz (TENANT_BAGLANTI_REDDEDILDI); request kodu baglanti dizesi secemez.

Kanitlar: PR #39; build 0 hata/0 uyari; format PASS; Birim 55/55; Mimari 67/67;
Entegrasyon 537/537 (5 yeni: SQL ile current_database/current_user dogrulamasi,
iki-tenant fiziksel izolasyon, KayitYok fail-closed, onbellek yeniden kiralama,
ADR-015 bayrak matrisi).

## WORK_DONE — TBP-63 (2026-12-11)

Bounded NpgsqlDataSource cache parametreleri olcumle belirlendi (ADR-015 devir isi):
- TenantBaglantiCozucusu MaxPoolSize'i baglanti dizesinde zorlar; ctor pozitif
  dogrular. DI: TenantDataSourceCache:MaxPoolSize (vars. 10).
- Client-side baglanti butcesi = kapasite x MaxPoolSize; server-side butce
  PgBouncer'da ayri yonetilir (docs/mimari/Tenant-Veritabani-Onbellek-Parametreleri.md).
- TenantBaglantiOnbellekOlcumTests (2 yeni): 10 tenant / kapasite 4 / havuz 4
  karsisinda pg_stat_activity <= butce (16) ve tahliye sonrasi <= kapasite (4);
  hit/miss/tahliye/olusturma sayaclari MeterListener ile deterministik okunur.
- Ara degerler (Capacity 100, MaxPoolSize 10, MaxLifetime 1h, IdleLifetime 10m,
  SweepInterval 1m, ConnectionValidationTimeout 5s) ve TBP-71 yeniden dogrulama
  kriterleri parametre belgesinde kayitli.

Kanitlar: PR #40; build 0 hata/0 uyari; format PASS; Birim 55/55; Mimari 67/67;
Entegrasyon 539/539.
