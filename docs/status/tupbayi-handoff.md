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

## WORK_DONE — TBP-65 (2026-12-11)

Tenant DB bootstrap akisi (`TenantVeritabaniBootstrapper`, Tenancy.Altyapi):
Kuyruktaki TenantProvisioningIsi claim'lenir (Kuyrukta->Calisiyor; Hatali icin
TekrarKuyrugaAl->CalistirmayaAl), yonetim hattinda (ADR-015: PgBouncer bypass)
fiziksel CREATE DATABASE + kanonik `tup` semasi idempotent kurulur,
Tamamlandi/Hatali state makinesine yazilir.

- Idempotent: pg_database kontrolu + duplicate_database (42P04) toleransi;
  CREATE SCHEMA IF NOT EXISTS; Tamamlandi is ikinci cagrida no-op.
- Crash-resume: DB kurulup Tamamlandi yazilamamissa tekrar cagri semayi tamamlar.
- Fail-closed: PRV_IS_YOK / PRV_IS_TERMINAL / PRV_METADATA_YOK / PRV_VERITABANI_HATASI.
- Karar kaydi: kanonik tenant business semasi `tup` olarak secildi; tenant business
  tablolari henuz tanimli degil (P06+), bu yuzden bootstrap yalniz DB+sema kurar —
  insan onayina acik ara karar.
- DI: scoped TenantVeritabaniBootstrapper (MasterVeritabaniBaglami + TimeProvider).

Kanitlar: PR #41; build 0 hata/0 uyari; format PASS; Birim 55/55; Mimari 67/67;
Entegrasyon 547/547 (8 yeni: DB+sema fiziksel kanit, idempotent ikinci cagri,
crash-resume, Hatali resume, terminal/is-yok/metadata-yok ret, sunucu hatasi).

## WORK_DONE — Codex review turu (2026-12-11)

TBP-61/62/63/65 `codex exec review` ile incelendi; 3 bulgu PR #42 ile duzeltildi,
1 bulgu (TBP-62 MaxPoolSize) TBP-63'te zaten kapaliydi. Detay: tupbayi-review.md.

## WORK_DONE — TBP-66 Tenant migration version registry (2026-12-11)

`TenantMigrationSurumu` aggregate + `master.tenant_migration_surumu` tablosu.
Forward-only `SurumYukselt` (MIG_SURUM_GERI); surum kimligi kanonik EF bicimi
(`yyyyMMddHHmmss_Ad`) hem domainde hem DB check kisitinda zorlanir — ordinal
karsilastirma boylece monotonlukla esdeger (codex P1 bulgusuyla sikilastirildi).
tenant_id unique atomik claim, xmin optimistic concurrency, satir varken
reddedilen Down. Kanit: 10 birim + 7 entegrasyon testi; tam suit yesil
(Birim 73, Mimari 68, Entegrasyon 555). PR #43.

## WORK_DONE — TBP-67 Tenant migration queue + worker (2026-12-11)

`TenantMigrationIsi` (provisioning ile ayni durum makinesi, hedef_surum_id kanonik
EF biciminde) + `master.tenant_migration_isi`: (tenant_id, hedef_surum_id) unique
idempotent kuyruk, tenant basina tek canli is icin kismi unique indeks, xmin,
korumali Down. `TenantMigrationIsleyici`: en eski Kuyrukta isi tek UPDATE ile
atomik claim'ler (`FOR UPDATE SKIP LOCKED` + `RETURNING id AS "Value"`), tenant
DB'ye `ITenantMigrationUygulayici` port'u uzerinden hedef surumu uygular,
registry satiri ve is tamamlamayi tek transaction'da yazar. Registry hedefte →
idempotent Tamamlandi; ileride → Basarisiz (MIG_SURUM_GERI); fiziksel icerik
uretimi TBP-68+'dir. Kanit: 31 birim + 8 worker + 7 entegrasyon testi; tam suit
yesil (Birim 104, Mimari 69, Entegrasyon 576). PR #44.

## WORK_DONE — TBP-68 Migration batch, throttle, retry ve recovery (2026-12-11)

`TenantMigrationToplayici`: tur bazli kosucu, uc faz — (1) kurtarma: kirasi
dolmus Calisiyor isler MIG_KIRA_DOLDU ile Hatali'ye dusurulur (deneme sayacini
tuketir, fiziksel idempotentlik sayesinde tekrar guvenli); (2) siniflandirma:
Hatali isler DenemeSayisi < MaxDeneme ise TekrarKuyrugaAl, dolmussa
MIG_DENEME_LIMITI_ASILDI ile Basarisiz — bounded retry, kor tekrar yok;
(3) isleme: TopluBoyutu'na kadar is atomik claim'lenip uygulanir, isler arasi
IsArasiBekleme throttle. Tur butcesi deneme sayisi (islenen+beklenmeyenHata)
ile sinirlidir — sistemik hata sonsuz claim'e donusmez. Is basina istisna
izolasyonu: tek isin beklenmeyen hatasi turu kesmez, is Calisiyor'da kalir ve
sonraki turun kurtarma fazi gorur; DbUpdateConcurrencyException (xmin yarisi)
fail-closed yukselir. `TenantMigrationTurSonucu` sayaclari host/denetim
kaydinin gorunur ciktisidir. Kanit: 8 yeni entegrasyon testi (toplu boyut,
throttle alt siniri, retry, exhaustion, stale/fresh recovery, kismi batch
hatasi, interceptor ile istisna izolasyonu); tam suit yesil (Birim 104,
Mimari 69, Entegrasyon 584). Parametreler `TenantMigrationQueue:*` config
ile DI'da — kesin degerler 100+ tenant PoC'ye ertelendi. PR #45.

## WORK_DONE — TBP-69 Provisioning application service + API contract (2026-12-11)

`TenantProvisioningServisi` (Tenancy.Altyapi, OturumServisi kalibi): Baslat
tenant + tenant_veritabani (BaglantiYaz ile dolu metadata) + provisioning isi
tek transaction'da yazar — bootstrapper'in kosabilecegi tam girdi. DurumGetir
okuma modeli; YenidenDene (Hatali->Kuyrukta) ve IptalEt (Kuyrukta->IptalEdildi)
acik gecis kenarlari; uygunsuz cagri PRV_GECIS_GECERSIZ ile state birakmadan
reddedilir. `TenantVeritabani.BaglantiYaz` ck_tenant_veritabani_* kisitlarinin
domain aynasi; secret_referansi tenant_id'den turetilir.
openapi.json'a 4 operasyon (startTenantProvisioning + Idempotency-Key,
getTenantProvisioningDurum, retryTenantProvisioning, cancelTenantProvisioning),
TenantProvisioningBaslatmaIstegi/Durum semalari; admin-web + flutter generated
client'lari pinli Flutter 3.41.6 konteyneriyle uretildi (build_runner 2.15.1).
Runtime endpoint yok — SaaS operator authz modeli insan kararidir (QUESTION);
18 pilot op ile ayni contract-first durumu.
Kanit: 10 servis + 17 domain testi; Birim 121, Mimari 69, Entegrasyon 594;
contracts validate PASS; flutter konteynerde enforce-lockfile/format/analyze/
test PASS. Ayrica main'deki pubspec.lock'un CI SDK'siyla uyuşmadigi bulundu —
pinli 3.41.6 ile yeniden uretildi (18 bagimlilik dustu). PR #46.

## QUESTION — TBP-69 operator authz (2026-12-11)

Provisioning HTTP uclari contract'ta bearerAuth ile tanimli ama tenant
oturumu control-plane yetkisi degildir: her tenant kullanicisi tenant
yaratabilir hale gelir (INV-TEN riski). Operator kimligi/rol modeli Jira'da
veya standartlarda tanimli degil — runtime endpoint icin insan karari gerek.

## WORK_DONE — TBP-70 (2026-12-11)

TenantProvisioningStateChanged yasam dongusu durum yayilim sozlesmesi
event-contracts registry'sine eklendi: sema (envelope: messageId/
correlationId/causationId/kaynakId/kaynakVersion/olustuguZamanUtc +
tenantId/provisioningIsiId/oncekiDurum/yeniDurum/hataKodu), ornek payload,
registry girdisi. Test listesi 6 olaya guncellendi.
Kanit: npm run validate 6 olay PASS; npm test 17/17 PASS.
Codex review: tek turda temiz. PR #47.

## WORK_DONE — TBP-71 (2026-12-11)

100+ tenant connection PoC tamamlandi; onbellek parametreleri kesinlesti
(docs/mimari/Tenant-Veritabani-Onbellek-Parametreleri.md §5). Olcumler:
120 tenant DB, kapasite 100, MaxPoolSize 10 — sunucu baglantisi 100'de
sabitlendi (ardisik) / havuz basina 10 hicbir ornekte asilmadi (eszamanli
faz, bariyer ile deterministik saturasyon); bellek ~13 MB; 120/120
current_database izolasyonu.
Kanit: Entegrasyon 596 (2 yeni PoC testi), Birim 121, Mimari 69;
Codex review 4 tur -> temiz. PR #48.

## QUESTION — TBP-36 PR #23 merge kapisi (2026-12-11)

PR #23 (feature/tbp-36-synthetic-quality-runner) incelendi: sentetik runner +
8 test + spec taslaği; CI 6/6 yesil. Ancak PR'in kendi spec belgesi son
paragrafta acikca soyler: "Bu dort karar ve 23 alanli Jira DoR onaylanmadan
gercek Factory kodu runner'a verilmez, PR #23 merge edilmez veya TBP-36
Tamamlandi yapilmaz." Spec'in 4 acik karari (oracle revizyonu, container
izolasyon kaniti, trusted adapter, retention) insan onayi istiyor.
Ajan bu kendi-kapili artefaktı onaysiz merge edemez -> HUMAN_REQUIRED.

## WORK_DONE — TBP-269 (2026-12-11)

Worktree'deki 6 commit'siz dosya degerlendirilip main'e rebase edildi ve
merge edildi: deneyim-hafizasi.mjs (kaydet/geriCagir — sonlu sozluk +
alan allowlist'i hassas veri siniri, git-diff bayatlik, ustKuralKontrolu
kapisi) + gozlemlenebilirlik allowlist export'u + 17 TEST-TBP-269 testi.
Modul DOGRULANDI/ONERI uretmez; AC-1 ve AC-7 acik birakildi (authoritative
test/review kanit kaynagi yok — TBP-38 ve ayri Jira karari gerek).
Kanit: factory npm test 341/341, npm run check PASS; Codex review temiz.
PR #49.

## QUESTION — P04-GATE (TBP-72) kapi paketi (2026-12-11)

P04 kapsami (TBP-58…71) tamamlandi; GATE insan kararidir (INV-GOV). Kanit ozeti:

- TBP-58/59/246 Master DB sahipligi + DbContext + audit kanitlari: PR #25/26/28
- TBP-60 secret altyapisi (OpenBao + operator + tup_auth): PR #37
- TBP-61 provisioning durum makinesi (SOT-PRV-001): PR #38
- TBP-62 TenantConnectionResolver (ADR-015): PR #39
- TBP-63 bounded cache + olcum: PR #40
- TBP-64 PgBouncer uyumluluk PoC: 9/9 test
- TBP-65 bootstrap akisi: PR #41; codex fix'leri PR #42
- TBP-66/67/68 migration registry/queue/recovery: PR #43/44/45
- TBP-69 provisioning servis + contract: PR #46 (operator authz QUESTION)
- TBP-70 yasam dongusu event contract'i: PR #47
- TBP-71 100+ tenant PoC + nihai parametreler: PR #48
- TBP-269 factory deneyim hafizasi (bagimsiz): PR #49

Son durum: Birim 121, Mimari 69, Entegrasyon 596; tum kapilar yesil;
her PR codex-review'lu. GATE karari insana ait — onaylarsa P05/P06 acilir.

AciK insan kararlari (todo.md 'Acik sorular' + bu kayit):
1. P04-GATE onayi (bu paket).
2. TBP-69 SaaS operator authz modeli (provisioning endpoint'lerinin yetki modeli).
3. TBP-36 PR #23 merge'i (spec 4 karar + 23 alanli Jira DoR onayi istiyor).
4. TBP-269 AC-1/AC-7 (authoritative kanit kaynagi + TBP-38/Jira karari).
5. P03 Figma kapsami; TBP-37…45 durumu; 18 pilot endpoint'in zamanlamasi.

## DECISION — İnsan kararları kapanışı (2026-12-11)

Kullanıcı kararları (seçenekli soru, öneriler onaylandı):

1. P04-GATE: ONAYLANDI — P04 (TBP-58…71) kapanır, P05 Identity/Security açılır.
2. TBP-69 operator authz: SaaS operatör rolü — P05 Identity fazında
   control-plane kapsamlı rol/claim ile implemente edilecek.
3. TBP-36 PR #23: 4 açık karar uygulayıcı tarafından doldurulup spec
   güncellenecek, ardından merge.
4. P03 Figma: pilot kapsam onaylı sayılır (R0-1 VERIFIED 12 satır +
   login state'ler + Premium Kit); kalan ekranlar taslak.
5. TBP-269 AC-1/AC-7: açık kalır — TBP-38 + Jira kararına bağlı.
6. TBP-37…45: P02 backlog'da tutulur; P02 'KISMİ' kalır.
7. 18 pilot endpoint: P05 authz modelinden sonra implemente edilir.

## WORK_DONE — TBP-36 sentetik kalite runner (2026-12-11)

PR #23 merge edildi (squash `ce419d4`). Spec'in 4 açık kararı insan
yetkilendirmesiyle spec'e işlendi (TBP-36-Factory-Runner-Spec.md
"Kararlar (2026-12-11, insan onaylı)" bölümü):

1. Oracle revizyonu: 9 baseline test değişmeden kalır; runner testi kendi
   TEST-TBP-36-* oracle'inda. Güven kökü: runner/test/fixture/spec SHA-256
   pinleri spec'te kayıtlı.
2. Runtime: node:24-alpine index digest
   sha256:0b0195...c7de477c pinlendi; --network none / --read-only /
   no-new-privileges profili + sentetik negatif kanıtlar.
3. Trusted adapter: sentetik-kalite-runner.mjs — karar stdout'a değil
   exitKodu+nedenKodu tuple'ina bağli; sahte PASS/erken exit/timeout
   BLOCKED.
4. 1 MiB çıktı sınırı + 7 gün maintainer-only retention onaylı; attempt
   sahipliği SQLite append + bounded-retry reclaim (TBP-68 kalıbı).

Kanıt: factory `npm run check` PASS, `npm test` 349/349 (rebase sonrası
main'de), CI Kalite Kapilari yeşil. Rebase'de package.json check listesi
birleştirildi. Not: PR bir ara yanlışlıkla kapanmıştı (head dal erken
silindi); dal geri yüklenip reopen + ready + squash merge ile kapatıldı.

## WORK_DONE — TBP-74 Identity SOT ve tenant çözümleme contract'ı (2026-12-11)

PR #50 merge edildi (`38268ba`). `docs/mimari/Identity-SOT-ve-Tenant-Cozumleme-Sozlesmesi.md`
eklendi: SOT-IDN-001 authoritative kapsam tablosu, DogrulanmisOturum ->
OturumTenantBaglamiCozucusu -> DogrulanmisTenantBaglami zinciri, belirteç/kilit
kuralları ve defer kayıtları (çoklu üyelik, rol TBP-77, scope TBP-78, operatör
authz TBP-69 kararı, cihaz TBP-79/81). Kod değişikliği yok; her kural mevcut
implementasyon + testle bağlandı. Codex review temiz, CI yeşil.

## WORK_DONE — TBP-75 auth primitives + session modeli (2026-12-11)

PR #51 merge edildi (`6af0af8`). Eklendi: `Kullanici.ParolaDegistir`
(hash rotasyonu + kilit/sayac sifirlama), `OturumServisi.ParolaDegistirAsync`
(mevcut parola dogrulamali; diger acik oturumlar tek islemde iptal),
`OturumlariListeleAsync` (sayfali kendi-oturum listesi). Uclar:
`GET /api/v1/oturumlar` (listSessions, data/pagination) ve
`POST /api/v1/oturumlar/mevcut/parola` (changePassword). openapi +
generated client'lar (admin-web + flutter) uretildi. Kanit: Birim 124,
Mimari 69, Entegrasyon 604; contracts validate + pilot matris PASS;
admin-web ve flutter kapilari pinned SDK'da yesil. Codex 2 tur -> temiz
(P2: null-alan NRE 400 + sayfa offset tasmasi duzeltildi).

## WORK_DONE — TBP-76 tenant context türetme (2026-12-11)

PR #52 merge edildi (`bf3c3bf`). `OturumKimlikDogrulamaIsleyicisi.TenantBaglami(baglam)`
statik erisicisi eklendi — yetkilendirilmis uclarin DogrulanmisTenantBaglami'yi
okudugu tek yuzey; feature yoksa fail-fast. Turetme zinciri (Bearer ->
DogrulanmisOturum -> OturumTenantBaglamiCozucusu -> DogrulanmisTenantBaglami)
zaten auth handler'da kosuyordu; TBP-74 sozlesme dokumani §2'ye islendi.
Kanit: Entegrasyon 607 (+2: pipeline'da erisici + fail-fast); Birim 124,
Mimari 69. Codex review temiz.

## WORK_DONE — TBP-77 SaaS operatör kimliği + operatör oturum yüzeyi (PR #53, `e8b2af3`)

- Ayrı `SaaSOperatoru` + `SaaSOperatoruOturumu` (`master.saas_operatoru*`, migration
  `IdentitySaaSOperatoru`) — 2026-12-11 insan kararı: tenant `Kullanici`'den ayrı
  control-plane kimliği; tenant bağlantı alanı yok, INV-TEN hava geçirmez.
- `OperatorOturumServisi`: OturumServisi ile aynı atomik kilit (5/15 dk), sahte
  özet, pasifleştirme tüm oturumları kapatır.
- Auth: `oturum_tipi` claim (`tenant`|`operator`) + `TenantOturumu`/`OperatorOturumu`
  politikaları; yanlış token tipi 403 `FORBIDDEN` zarfı
  (`HataZarfliYetkilendirmeSonuclandirici`). `DogrulanmisOperator` internal ctor.
- Uçlar: `POST`/`GET`/`DELETE /api/v1/operator-oturumlar*`; openapi + üretilen
  admin-web/flutter client'ları; whitelist 16 kayıt; SOT sözleşmesi §4 eklendi.
- Kanıt: Birim 135 (+11), Mimari 69, Entegrasyon suite'de 15 yeni operatör testi
  (403 çapraz + tenant bağlamı üretmez gözlemi); codex "no actionable defect".
- Kapsam dışı notu: tenant tarafı kullanıcı–rol–şube ataması Tenant Ops (P06,
  SOT-OPS-003); provisioning uçlarını OperatorOturumu politikasına bağlama
  contract-only kalır (uç implementasyonu bekliyor).

## WORK_DONE — TBP-79 kullanıcı revoke yayılımı (PR #54, `a40481e`)

- `Kullanici.PasiflestirmeZamani` + idempotent `Pasiflestir()`; migration
  `IdentityKullaniciPasiflestirme` (nullable `master.kullanici.pasiflestirme_zamani`).
- `OturumServisi.KullaniciPasiflestirAsync`: pasifleştirme + açık tüm oturumların
  `IptalZamani` ile fiziksel iptali tek transaction'da; `DogrulaAsync` pasif
  filtresi revoke'u yeni doğrulama beklemeden tüm istemcilere yayar; pasif hesap
  login'de genel 401.
- Codex P1 fix: `GirisYapAsync` koşullu UPDATE'i `PasiflestirmeZamani == null`
  şartı taşır — tenant doğrulaması beklerken pasifleştirilen hesap oturum açamaz.
- Kanıt: Birim 136, Mimari 69, Entegrasyon 626; 4 pasifleştirme entegrasyon testi
  (yayılım, idempotent tekrar, kullanıcı izolasyonu, deterministik yarış).
  Codex tur-2 temiz.
- Kapsam dışı: cihaz revoke yarısı Licensing `Cihaz` + oturum–cihaz bağı
  gerektirir → TBP-81 + P08'e ertelendi (SOT-DEV-001).

## WORK_DONE — TBP-80 login abuse koruması (PR #55, `d62be59`)

- `ParolaDegistirAsync` mevcut parola doğrulaması öncesi `GirisYapAsync` ile aynı
  atomik `DenemeHakkiAyirAsync`'i tüketir — çalınmış oturumla parola sözlüğü
  denemesi `AzamiBasarisizGiris`'te hesabı kilitler (sayaç login ile ortak;
  kilit penceresinde doğru parola bile hak ayrılmadan genel 401, PBKDF2 çalışmaz).
- Codex P2 ×2: hem login hem parola-değişim koşullu UPDATE'i doğrulanan
  `ParolaOzeti` ile eşleşir — eşzamanlı değişimde eski parola ikinci kez kabul
  edilemez; login beklerken parola değişirse eski parolayla oturum açılmaz.
- Mevcut kontroller doğrulandı: hesap kilidi (5/15dk) atomik, sahte PBKDF2
  (hesap varlığı sızmaz), shared rate limiter 30/dk + 4 eşzamanlı her iki login
  ucunda, 4KB gövde sınırı, generic 401 zarfları — operator tarafı da aynı.
- Kanıt: Birim 136, Mimari 69, Entegrasyon 630; 3 yeni deterministik test
  (kilit kurma + süre sonu, sayaç sıfırlama, bariyerli login–parola yarışı).
  Codex 3 tur → temiz.

## WORK_DONE — TBP-81 auth shell parola değişimi + oturum listesi (PR #56, `8624085`)

flutter/packages/tup_auth OturumYoneticisi TBP-75 ile gelen generated client
operasyonlarını sarmaladı: `parolaDegistir` (POST /oturumlar/mevcut/parola)
ve `oturumlariListele` (GET /oturumlar, sayfalı). İkisi de `_sirala` ile
serileştirilmiş ve fail-closed: aktif oturum yokken istek atmadan
`OTURUM_YOK`; `oturumlariListele` 401'de kaydı siler (oturumIptalEt ile
tutarlı), `parolaDegistir` 401'de kaydı korur (yanlış mevcut parola ile
ölü oturum ayırt edilemez). Token istek gövdesine yazılmaz.

- Testler: 8 yeni (happy path, hata taşıma, 401 davranışları, OTURUM_YOK,
  serileştirme regresyonu) → tup_auth 114/114 yeşil.
- Kapılar: dart format + flutter analyze temiz (pinned SDK
  ghcr.io/cirruslabs/flutter:3.41.6), CI 6/6 yeşil.
- codex exec review 2 tur: P2 serileştirme regresyon testi eklendi →
  "no actionable defect".
- Kapsam notu: GirisKabugu'ne parola değişim/oturum listesi UI eklenmedi;
  bu tur yalnız manager yüzeyi. UI bağlantısı ilgili ekran paketiyle gelir.

## WORK_DONE — TBP-82 authz/revocation/tenant-boundary negatif test paketi (PR #57, `df15abb`)

P05 yüzeyinin kalan negatif kanıtları 5 testle tamamlandı (test-only):

- `TenantBaglami_IstemciTenantBeyani_YoksayilirOturumTenantiCozulur`:
  X-Tenant-Id header + tenantId query istemci beyanı yoksayılır; bağlam
  oturumun tenant'ından sunucuda çözülür (INV-TEN).
- `Bearer_SuresiDolmus_DigerUclar401VeYanEtkisiz`: süresi dolmuş belirtec
  parola/listele/revoke'ta genel 401; parola özeti ve hedef oturum değişmez.
- `Revoke_IptalEdilmisBelirtec_TumUclarda401`: iptal edilmiş belirtec
  okuma/yazma/başka iptal dahil tüm uçlarda ölür.
- `OperatorUcu_TenantTokeni_Logout403VeOperatorOturumuYasar` +
  `TenantUclari_OperatorTokeni_TumUclar403VeYanEtkisiz`: iki yön hava
  geçirmez; yan etki iddiası 'kayıt duruyor ve iptal edilmemiş' düzeyinde
  (fiziksel silinme de yakalanır) — codex P2 fix'i.

Kapılar: odaklı 92/92 + 17/17; tam süit Birim 136, Mimari 69, Entegrasyon
635; format temiz; codex 2 tur → "no actionable defect"; CI 6/6.

## QUESTION — TBP-83 P05-GATE insan onayı paketi (2026-12-11)

P05 Identity/Security kapsamı TBP-74…82 ile tamamlandı (TBP-78 → P06'ya
ertelendi). GATE onayı için kanıt özeti:

| TBP | Teslim | Kanıt |
| --- | --- | --- |
| TBP-74 | Identity SOT + tenant çözümleme contract'ı | PR #50, docs |
| TBP-75 | auth primitives: login/logout, parola değişimi, oturum listesi, revoke | PR #51, openapi + generated client'lar |
| TBP-76 | DogrulanmisTenantBaglami türetme ve erişici | PR #52 |
| TBP-77 | SaaS operatör kimliği + operatör oturumu + TenantOturumu/SaaSOperatoru politikaları + zarflı 403 | PR #53, migration + whitelist |
| TBP-79 | kullanıcı pasifleştirme → açık oturumların fiziksel iptali | PR #54 |
| TBP-80 | login abuse koruması: parola değişimi deneme hakkı + login/parola yarış fixleri | PR #55 |
| TBP-81 | Flutter auth shell: parolaDegistir + oturumlariListele (serileştirilmiş, fail-closed) | PR #56 |
| TBP-82 | negatif test paketi: tenant-beyan manipülasyonu, expired/revoked token, çift yön 403 | PR #57 |

Ölçümler: Birim 136, Mimari 69, Entegrasyon 635, tup_auth 114; CI 6 gate.
Codex review her PR'da temiz son tur.

Açık kalanlar (P05 dışı kabul edildi): TBP-78 tenant kullanıcı rol/şube
ataması → P06; cihaz revoke → P08; 18 pilot endpoint implementasyonu →
P05 sonrası sıraya alınabilir (operatör authz modeli artık mevcut);
tenant business audit hedefi → normatif karar bekliyor.

Karar istenen: P05-GATE ONAYLANDI mı? Onay → P06 Tenant Operasyon
Çekirdeği (TBP-84+) açılır ve pilot endpoint'ler sıraya alınır.

## DECISION — P05-GATE (2026-12-11, insan onayı)

P05-GATE **ONAYLANDI**. TBP-83 DONE; P06 Tenant Operasyon Çekirdeği
(TBP-84+) açıldı. Sıradaki iş sırası kararı: P06 önce, pilot endpoint'ler
ve tenant audit kararı P06 sonrasına.

## WORK_DONE — TBP-85 Tenant Operations SOT ve sahiplik sözleşmesi (PR #58)

`docs/mimari/Tenant-Operasyon-SOT-ve-Sahiplik-Sozlesmesi.md` eklendi:
SOT-OPS-001..004 authoritative kapsam tablosu; per-tenant DB `tup` şeması
ve Master-DB yasağı; cross-DB FK'siz kimlik referansları; modül sınırı
(`Moduller/TenantOperations`, yalnız Sozlesmeler erişimi);
`TenantOturumuPolitikasi` + `DogrulanmisTenantBaglami` tek authority;
defer kayıtları (TBP-86…92, audit hedefi, sunucu outbox, 18 pilot
endpoint). Kod değişikliği yok — TBP-74 kalıbı. Codex review temiz, CI 6/6.

## WORK_DONE — TBP-86 İşletme profili ve şube domaini (PR #59)

İlk tenant business modülü `backend/src/Moduller/TenantOperations/` kuruldu:

- `Domain`: `Isletme` (unvan ≤200, vergi_numarasi ≤32, UUIDv7, oluşturma/
  güncelleme zamanı) ve `Sube` (ad ≤120, isletme_id, idempotent
  pasifleştirme). Public setter yok; doğrulama ArgumentException ile.
- `Altyapi`: `TenantOperationsTenantVeritabaniBaglami` — DbContext ctor'u
  `DogrulanmisTenantBaglami` ister (server-side authority zorlanır,
  INV-TEN-003); `TupBayiVeritabaniSiniri=Tenant` +
  `TupBayiTenantBasinaFizikselVeritabani=true` beyanı MimariKuralMotoru
  tarafından doğrulanıyor.
- Tenant DB migration zinciri tamamlandı (ADR-016): `TenantMigrationAdimi`
  contract'ı Tenancy.Sozlesmeler'de; `SqlTenantMigrationUygulayici`
  (Tenancy.Altyapi) ITenantMigrationUygulayici'nin somut hali — katalog
  sürüm-id doğrulaması, ordinal forward-only kontrolü, adım başına
  transaction, `tup.__tenant_migration_gecmisi` ile idempotent devam.
  İlk katalog `20261212000000_IsletmeVeSubeIlkSema` DDL'i içeriyor.
- Kanıt: Birim 16 test, Entegrasyon 9 test (gerçek PostgreSQL); tam süit
  152 + 69 + 644 yeşil; codex tur-1'de 2 bulgu düzeltildi (char_length,
  now()), tur-2 temiz; CI 6/6.

## WORK_DONE — TBP-87 Depo domaini ve depo türleri (PR #60, `9dc6787`)

- `Domain`: `Depo` varlığı + `DepoTuru` kapalı enum'u (AnaDepo, SubeDepo,
  AracDepo — SOT-OPS-002). Tür-şube tutarlılığı domain'de zorlanır:
  SubeDepo için SubeId zorunlu, AnaDepo/AracDepo şube referansı taşıyamaz.
  Pasifleştirme idempotent; v7 UUID, ad trim + 1-120 kural.
- `Altyapi`: `tup.depo` tablosu `DepoSurumu` (20261212010000_DepoSema)
  migration adımında kurulur — `ck_depo_id_v7`, `ck_depo_ad`,
  `ck_depo_turu`, `ck_depo_sube_turu` ((turu='SubeDepo')=(sube_id IS NOT
  NULL)), `ck_depo_pasif`; `fk_depo_isletme`, TBP-86'dan kalan
  `fk_sube_isletme` bu adımda tamamlandı.
- Codex tur-1 bulgusu düzeltildi: ayrı FK'ler depo'nun başka işletmeye ait
  şubeye işaret etmesine izin verirdi -> `sube`'ye `ux_sube_isletme_id`
  unique index + depo'da bileşik FK `(isletme_id, sube_id)`; EF'te
  alternate key eşlemesi (insert sırası deterministik).
- Kanıt: Birim 11 yeni test (DepoTests), Entegrasyon +5 test (persist
  roundtrip, varchar turu, DB check/FK reddi); tam süit 163 + 69 + 649
  yeşil; codex tur-2 "no actionable defect"; CI 6/6.

## WORK_DONE — TBP-88 Tenant kullanıcı referansı ve şube atama modeli (PR #61, `8c1f913`)

- `Domain`: `KullaniciSubeAtamasi` (SOT-OPS-003) — `KullaniciId` Identity
  `kullanici`'sine mantiksal referanstır; tenant–Master DB arası fiziksel FK
  sözleşme §2.3 ile yasak olduğundan bilerek FK'siz bırakıldı. Boş kimlikler
  reddedilir; `Pasiflestir` idempotent, `AktifMi` türetilmiş.
- `Altyapi`: `tup.kullanici_sube_atamasi` — `KullaniciAtamaSurumu`
  (20261212020000_KullaniciAtamaSema) migration adımı; `ck_atama_id_v7`,
  `ck_atama_pasif`, `fk_atama_isletme`, bileşik `fk_atama_sube`
  (isletme_id, sube_id) — depo kalıbıyla aynı işletme tutarlılığı.
- `ux_atama_kullanici_sube_aktif` kısmi unique index: aynı (kullanici, sube)
  çifti tek aktif kayıtla tutulur; pasifleştirme sonrası yeniden atamaya
  izin verir. Kullanıcı başına çoklu şube ataması desteklenir (TBP-78 scope
  modelinin tabanı).
- Defer: rol ve depo scope authorization TBP-78'e bırakıldı; sözleşme defer
  tablosu güncellendi.
- Kanıt: Birim +5 test, Entegrasyon +5 test (persist, FK'siz kimlik
  referansı, çift aktif atama 23505, pasif-sonrası yeniden atama, olmayan
  şube 23503); tam süit 168 + 69 + 654 yeşil; codex "no actionable
  defect"; CI 6/6.

## WORK_DONE — TBP-89 Ürün ve tüp ürün kataloğu temeli (PR #62)

- `Domain`: `Urun` + `UrunTuru` kapalı kümesi (Tup, Diger — SOT-OPS-004).
  Yalnız ad + tür taşır; fiyat Pricing'e, stok Inventory'ye, tüp türü
  registry'si Cylinders'e (SOT-CYL-001, TBP-106+) ait — kayıtta o alanlar
  bilinçli yok.
- `Altyapi`: `tup.urun` — `UrunSurumu` (20261212030000_UrunSema);
  `ck_urun_id_v7`, `ck_urun_ad`, `ck_urun_turu`, `ck_urun_pasif`,
  `fk_urun_isletme`; `ux_urun_isletme_ad` aynı işletmede ürün adını tekil
  kılar.
- Codex tur-1 bulgusu düzeltildi: `btrim` yalnız boşluk kırpardığı için
  sekme/satır-sonu ile dolu adlar DB kısıtından geçebiliyordu → tüm ad
  kısıtları `btrim(col, E' \t\n\r\f\v')` ile ASCII beyaz-karakter
  kapsamına alındı (isletme, sube, depo, urun) + sekme-only regresyon
  testi.
- Kanıt: Birim +8 test, Entegrasyon +5 test; tam süit 176 + 69 + 659
  yeşil; codex tur-2 "no actionable defect"; CI 6/6.

## WORK_DONE — TBP-90 Tenant operasyon ayarları (PR #63)

- `Domain`: `IsletmeOperasyonAyarlari` — işletme başına tek kayıt;
  politika kümesi Figma 'Ayarlar / İşletme ve Operasyon' ekranının kapalı
  listesi (negatif stok izni, fiyat değişikliği / kredi limit aşımı
  yönetici onayı, sayım farkı gerekçesi, farklı marka değişimi, gün sonu
  fark onayı). Kısıtlı varsayılanlar: izinler kapalı, onay/gerekçe zorunlu.
- `Altyapi`: `tup.isletme_operasyon_ayarlari` — `OperasyonAyarSurumu`
  (20261212040000_OperasyonAyarSema); `ck_ayar_id_v7`, `fk_ayar_isletme`,
  `ux_ayar_isletme` (işletme başına tek satır).
- Farklı marka değişim eşleşme tablosu SOT-CYL-002'ye defer; burada yalnız
  izin bayrağı tutulur. SOT sözleşmesi §2.2 + defer tablosu güncellendi.
- Kanıt: Birim +3 test, Entegrasyon +3 test; tam süit 179 + 69 + 662
  yeşil; codex "no actionable defect"; CI 6/6.

## WORK_DONE — TBP-91 İnsan okunabilir belge numaralandırma (PR #64)

- `Domain`: `BelgeTuru` kapalı sözlüğü (SAT/ORD/TAH/IA/DUZ — Figma
  ekranlarından teyitli prefixler) + `BelgeNumaraSayaci`.
  Kanonik format `{ONEK}-{YYYY}-{NNNNNN}` (örn. ORD-2026-000124).
- `Altyapi`: `BelgeNumaraUretici` — atomik `INSERT ... ON CONFLICT
  DO UPDATE ... RETURNING`; check-then-act yok. `tup.belge_numara_sayaci`
  (`BelgeNumaraSurumu` = 20261212050000_BelgeNumaraSema); işletme+tür+yıl
  başına tek sayaç (`ux_belge_sayac`).
- Codex tur-1 P2'leri düzeltildi: `NumaraMetni` yıl doğrulaması (1..9999),
  DDL PK adı EF eşlemesiyle eşlendi.
- Kanıt: 18 birim + 3 entegrasyon (eşzamanlı 8 istek → tekrarsız 1..8);
  tam süit yeşil; codex tur-2 temiz; CI 6/6.

## WORK_DONE — TBP-92 Sınır negatif testleri (PR #65)

- `TenantOperationsVeritabaniTests`'e 7 DB-kısıt negatif testi:
  - FK 23503: `tup.sube`, `tup.urun`, `tup.isletme_operasyon_ayarlari`
    var olmayan işletmeye bağlanamaz.
  - ck 23514: `ck_depo_sube_turu` ters yön (AnaDepo + sube_id),
    `ck_depo_pasif`/`ck_atama_pasif` (pasif < oluşturma),
    `ck_belge_sayac_sira` (son_sira ≤ 0).
- Kapsam notu: tenant DB `ux_isletme_tek` gereği tek işletme tutar;
  çapraz-işletme negatifleri şema gereği imkânsız.
- Kanıt: dosya 37/37 yeşil; tam süit 197 + 69 + 672 (2 bilinen flaky
  test izole koşuda yeşil); codex "no actionable defect"; CI 6/6.

## QUESTION — P06-GATE insan onayı (TBP-93 / TBP-84 epic)

P06 Tenant Operasyon çekirdeği tamamlandı. Onay istenen kapsam:

- **SOT sahipliği**: `Tenant-Operasyon-SOT-ve-Sahiplik-Sozlesmesi.md`
  (TBP-85, PR #58) — SOT-OPS-001..004 sahiplik sınırları, defer tablosu.
- **Şema**: `tup.isletme` + `tup.sube` (PR #59), `tup.depo` + bileşik
  FK (PR #60), `tup.kullanici_sube_atamasi` (PR #61), `tup.urun` (PR #62),
  `tup.isletme_operasyon_ayarlari` (PR #63), `tup.belge_numara_sayaci`
  (PR #64). Migration kataloğu forward-only + idempotent, 5 adım.
- **Negatif kanıtlar**: 37 DB-kısıt testi; FK/CK/unique ihlalleri
  (PR #65). Tenant DB tek işletme kısıtlı (`ux_isletme_tek`).
- **Defer'ler**: fiyat→Pricing, stok→Inventory, tüp türü/marka değişim
  eşleşmeleri→Cylinders (SOT-CYL-002), rol modeli→TBP-78, business
  audit hedefi→TBP-202, 18 pilot endpoint→P06 sonrası.
- **Kanıt**: tam süit 197 Birim + 69 Mimari + 672 Entegrasyon yeşil;
  her PR'da codex diff review + CI 6/6.

Soru: P06-GATE onaylanıyor mu? Onayla P07 (sonraki faz) açılır.

## WORK_DONE — TBP-95 Müşteri/Pricing/Cari SOT sahiplik sözleşmesi (PR #66)

- `docs/mimari/Musteri-Pricing-Cari-SOT-ve-Sahiplik-Sozlesmesi.md`:
  P07 üç bounded context'i (Customers, Pricing, Accounting cari
  çekirdeği) için kapalı sahiplik sözleşmesi — TBP-85 kalıbı.
- Bağlanan kurallar: fiyat çözümleme → satış snapshot'ı, cari ledger
  reversal/correction (INV-FIN-001..004), `BelgeNumaraUretici`
  sözlük sahipliği, `TenantOturumu` politikası.
- Defer: SOT-ACC-002 (kasa/vardiya) sonraki faza; CYL-003 Cylinders'a;
  TBP-96…103 paketleri defer tablosunda.
- Kanıt: doc-only; CI 6/6.

## WORK_DONE — TBP-96 Müşteri domaini ve Customers modülü (PR #67)

- Yeni `Customers` modülü (Domain + Altyapi): `Musteri` entity +
  `MusteriTuru` kapalı kümesi (Bireysel/Ticari) — SOT-CUS-001 kapsamı
  (kimlik, iletişim, durum). Pasiflestirme kalıbı idempotent.
- `CustomersTenantVeritabaniBaglami` + `CustomersMigrationAdimlari`
  (`20261212060000_MusteriSema`): `tup.musteri` — ck tur/ad/pasif,
  `ix_telefon` (TBP-98 aramasının fiziksel dayanağı; tekil değil,
  duplicate policy bağlı değil).
- Modül sınırı kararı: `fk_musteri_isletme` yalnız DDL'de —
  Customers.Altyapi, TenantOperations.Domain'e referans vermez
  (MimariKuralMotoru ihlali bu şekilde çözüldü).
- Kanıt: 10 birim + 4 entegrasyon; tam süit 207 + 69 + 676 yeşil;
  codex "no actionable defect"; CI 6/6.

## WORK_DONE — TBP-97 Müşteri çoklu adres + teslimat notu (PR #68)

SOT-CUS-002 implemente edildi: `MusteriAdresi` domain entitysi ve
`tup.musteri_adresi` tablosu (`MusteriAdresSurumu` migration adimi).
Musteri basina tek aktif birincil adres `ux_adres_musteri_birincil` kismi
unique indeksiyle; adres yalnizca ayni isletmeye ait musteriye baglanabilir
(`ux_musteri_isletme_id` + bilesik FK — depo->sube kalibi). SOT doc defer
kaydi kapatildi.

Kanıt: Birim 7/7 (MusteriAdresiTests), Entegrasyon 8/8 (CustomersVeritabaniTests —
EF round-trip, kismi unique 23505, bilesik FK 23503), tam suit 214+69+680,
codex temiz, CI 6/6, squash merge cade066.

## WORK_DONE — TBP-98 Telefonla arama + duplicate policy (PR #69)

SOT-CUS-001 uzantisi baglandi: telefon domain'de kanonik rakam bicimine
normalize edilir (10-15 ASCII rakam; bicimlendirme isaretleri atilir).
Duplicate kurali: ayni isletmede iki aktif musteri ayni telefonu tasiyamaz;
pasif kayit numarayi serbest birakir. DB tarafinda ck_musteri_telefon_format
(DO blogu ile idempotent) + ux_musteri_isletme_telefon kismi unique indeks.
Backfill adim oncesi bicimli/tekrarli kayitlari guvenli gecirir (en eski
aktif kayit numarayi tutar).

Kanıt: Birim 25/25 Customers (4 bicim normalizasyon + 4 red), Entegrasyon
14/14 (backfill regresyon + 23505 duplicate + 23514 format + pasif serbest),
tam suit 222+69+685, codex tur-2 temiz (P1 x2 -> backfill), CI 6/6,
squash merge 6622c29.

## WORK_DONE — TBP-99 Fiyat geçmişi + müşteri özel fiyat (PR #70)

SOT-PRI-001 implemente edildi: yeni Pricing modulu; `UrunFiyatKaydi` ve
`MusteriOzelFiyatKaydi` append-only kayit defterleri (aktif fiyat = en son
kayit; duzeltme geriye donuk degil yeni kayitla). `tup.urun_fiyat_kaydi` +
`tup.musteri_ozel_fiyat_kaydi` tablolari, bilesik FK'ler urun/musteri'ye
(TBP-99 `ux_urun_isletme_id`, depo->sube kalibi). Append-only DB'de zorunlu:
`tup.append_only_engelle()` + UPDATE/DELETE/TRUNCATE trigger'lari. EF modul
sinirini asmaz — FK'ler yalniz DDL'de. Program.cs katalog birlesimi
TenantOps+Customers+Pricing.

Kanıt: Birim 8/8 Pricing, Entegrasyon 8/8 (round-trip, aktif=en-son,
FK 23503 x2, tutar 23514, append-only P0001 UPDATE/DELETE/TRUNCATE), tam
suit 230+69+694, codex tur-3 temiz (P2 x2 -> trigger'lar), CI 6/6, squash
merge.

## WORK_DONE — TBP-100 (PR #71)

Yeni `src/Moduller/Accounting/` modulu (SOT-ACC-001 sahibi): `CariHareket`
append-only cari defteri — Borc/Alacak, tutar>0 (numeric 19,4, en fazla 4
hane), zorunlu idempotency anahtari, belge_no/aciklama. Bakiye kayitlardan
turetilir (INV-FIN-001); duzeltme TersKayitOlustur ile `ters_kayit_id` bagli
ters hareket, tersin tersi yasak (INV-FIN-002); `ux_cari_idempotency` tekil
anahtar (INV-FIN-004); `ux_cari_ters_tek` kismi unique — kayit basina tek
reversal (codex P2 fix). Bilesik FK musteri'ye + self-FK ters_kayit_id;
append-only UPDATE/DELETE/TRUNCATE trigger'lari. Katalog zinciri 11 tenant
adimi + bootstrap = 12 gecmis kaydi.

Kanit: Birim 12/12 Accounting, Entegrasyon 7/7 (round-trip, reversal
bakiye=0, 23505 idempotency + ikinci reversal, 23503 bilesik FK, append-only
P0001 x3), tam suit 242+69+701, codex tur-2 temiz (P2 -> ux_cari_ters_tek),
CI 6/6, squash merge b74e15c.

## WORK_DONE — TBP-101 (PR #72)

`MusteriKrediSarti` (tup.musteri_kredi_sarti): musteri basina tek kayitlik
ayar — kredi_limiti null=limitsiz (numeric 19,4, >=0), vade_gunu null=pesin
(0-3650); bilesik PK + bilesik FK musteri'ye. `CariHareket.VadeTarihi`
(nullable date, ix_cari_vade): posting'de kredi sartindan hesaplanir; vade
yalniz Borc kaydinda (domain reddi + ck_cari_vade_borc — codex P2 fix).
`VadeAsimDilimi` kapali kumesi (VadesiGelmemis/1-30/31-60/61-90/90+) +
`VadeAsimi.Dilim` siniflandiricisi; `KrediDurumu` degerlendiricisi
(LimitTanimliDegil/Dahilinde/Asiminda). Asim aksiyonu TenantOps
KrediLimitAsimiYoneticiOnayiZorunlu politikasina ait (defer). KrediSurumu
zincirin 13. surumu.

Kanit: Birim 35/35 Accounting, Entegrasyon 11/11 (round-trip, vade yazimi,
23514 x2, 23505 PK), tam suit 264+69+705, codex tur-2 temiz, CI 6/6,
squash merge e0bd72a.
## WORK_DONE — TBP-102 Müşteri/cari API + authorization (PR #73)

`MusteriCariUclari.cs` — 12 uç `/api/v1/musteriler` altinda, hepsi
`TenantOturumu` politikasi (operator -> 403): liste/detay/telefonla-ara/
olustur/guncelle/pasiflestir + adres liste/ekle/sil + cari-ozet/
hareket-liste/posting/ters-kayit + kredi-sarti PUT. openapi.json sozlesmesi
ile birebir: ParaTutari {tutar metin, TRY}, Idempotency-Key zorunlu yazma
uclari, `version` optimistic concurrency (PATCH/pasiflestirme 409
CONCURRENCY_CONFLICT). `Musteri.Versiyon` EF concurrency token +
MusteriVersiyonSurumu (ADD COLUMN IF NOT EXISTS versiyon).

INV-FIN-003: cari posting'ler pg_advisory_xact_lock ile musteri bazinda
serilestirilir; bakiye+limit kontrolu ve kayit tek transaction'da (codex P2
fix). Idempotent replay tam mantiksal istekle karsilastirilir (farkli
payload -> 409 IDEMPOTENCY_CONFLICT; codex P2 fix) ve kredi kontrolunden
once ele alinir — limit dolu retry'de replay 200 doner (codex P2 fix).
vadeGunu minimum 1 (pesin=null; codex P3 fix). Strict JSON deserializer:
bilinmeyen alan/eksik zorunlu alan -> 400 VALIDATION_FAILED; duplicate
telefon -> 409 MUSTERI_TELEFON_TEKRAR; kredi asimi -> 409
KREDI_LIMIT_ASIMI.

Generated client'lar (admin-web + flutter) sozlesmeden yeniden uretildi.
CI breaking-change kapsisi: createCustomer zorunlu `turu` — etki+gecis
plani PR body'sinde; regeditt onayi ile human gate gecti (telefon nullable
yanlisligi duzeltildi).

Kanit: MusteriCariApiEntegrasyonTests 16/16 (authz 403/401, happy path,
idempotency replay/conflict, kredi, retry-after-limit-fill), tam suit
265+69+722, codex tur-3 temiz, CI 6/6, squash merge 851bd33.

## WORK_DONE — TBP-103 Müşteri/fiyat/cari bütünlüğü negatif testleri (PR #74)

Üç modülün (Customers/Pricing/Accounting) DB kısıt envanteri test matrisiyle
karşılaştırıldı; kalan boşluklar raw-SQL/EF-dışı yazım yoluyla negatif teste
çevrildi (23503/23514/22001/P0001 kanıtlı). Kodun yakaladığı gerçek boşluklar:
musteri_ozel_fiyat_kaydi append-only tetik kapsamı, ck_cari_vade_borc,
fk_kredi_musteri, uuid-v7 kısıtları, ck_*_pasif zaman tutarlılığı,
ck_musteri_ad/ck_adres_baslik btrim-whitespace, ck_ozel_fiyat_tutar.

Gerçek bug giderildi: DB ck_kredi_vade >=0 iken domain
(MusteriKrediSarti.Dogrula) ve openapi >=1 istiyordu. Yeni migration adımı
KrediVadeSinirSurumu (20261214100000) eski vade_gunu=0 (pesin) satırlarını
anlam korunarak NULL'a normalize eder (backfill), kısıtı >=1 ile yeniden kurar;
EF HasCheckConstraint hizalı (codex tur-1'deki 2 P2 fix).

API sınır negatifleri: tutar<=0, geçersiz turu/paraBirimi, bilinmeyen JSON
alanı -> 400 VALIDATION_FAILED.

Kanit: 61/61 odaklı koşu (backfill regresyonu dahil), tam suit
265+69+733 (bir flaky tekrarda yeşil), format temiz, codex tur-2 temiz,
CI 6/6, squash merge 3a3af55.

## QUESTION — P07-GATE insan onayı (TBP-104 / TBP-94 epic)

P07 Müşteri, fiyatlandırma ve cari çekirdeği tamamlandı. Onay istenen kapsam:

- **SOT sahipliği**: `docs/mimari/Musteri-Pricing-Cari-SOT-ve-Sahiplik-Sozlesmesi.md`
  (TBP-95, PR #66) — SOT-CUS-001/002, SOT-PRI-001, SOT-ACC-001 sahiplik
  sınırları ve defer tablosu.
- **Customers**: `tup.musteri` + `MusteriTuru` kapalı kümesi (PR #67),
  `tup.musteri_adresi` + tek aktif birincil + bileşik FK (PR #68),
  kanonik telefon (10-15 rakam) + `ux_musteri_isletme_telefon` kısmi
  unique + backfill (PR #69).
- **Pricing**: `tup.urun_fiyat_kaydi` + `tup.musteri_ozel_fiyat_kaydi`
  append-only defterler, UPDATE/DELETE/TRUNCATE engelli tetikler (PR #70).
- **Accounting cari**: `tup.cari_hareket` ledger + reversal
  (`ux_cari_ters_tek` tek reversal, PR #71); `tup.musteri_kredi_sarti`
  (tek satır/müşteri), `vade_tarihi`, aging dilimleri, `ck_cari_vade_borc`
  (PR #72); `ck_kredi_vade >=1` düzeltmesi + pesin backfill (PR #74).
- **API**: 12 uç TenantOturumu altında — müşteri CRUD/liste/ara, adres
  CRUD, cari özet/hareket/posting/ters, kredi şartı (PR #73).
  Idempotency-Key zorunlu + atomik claim + replay; posting'ler müşteri
  advisory lock ile bakiye+limit tek transaction'da (INV-FIN-003);
  optimistic `versiyon`; strict JSON (bilinmeyen alan -> 400).
  Breaking-change human gate uygulandı: createCustomer zorunlu `turu`
  (etki+geçiş planı + farklı hesap onayı).
- **Negatif kanıtlar**: ~15 yeni DB-kısıt testi FK/CK/unique/trigger
  ihlallerini kanıtlıyor (PR #74); append-only ve reversal teklikleri
  regresyon korumalı.
- **Defer'ler**: SOT-ACC-002 (kasa/vardiya/gider) sonraki faza; CYL-003
  Cylinders'a; tenant business audit hedefi TBP-202; fiyat çözümleme/
  satış snapshot'ı Sales fazına.
- **Kanıt**: tam süit 265 Birim + 69 Mimari + 733 Entegrasyon yeşil;
  her PR'da codex diff review (tur-1 bulguları düzeltildi) + CI 6/6.

Soru: P07-GATE onaylanıyor mu? Onayla P08 açılır.

## WORK_DONE — TBP-106 Cylinder/Inventory SOT sahiplik sözleşmesi (PR #75)

- `docs/mimari/Cylinder-Inventory-SOT-ve-Sahiplik-Sozlesmesi.md`: P08'in iki
  bounded context'i (Cylinders, Inventory) için kapalı sahiplik sözleşmesi —
  TBP-85/95 kalıbı.
- Bağlanan kurallar: SOT-CYL-001..003 (tüp türü, canonical movement sözlüğü,
  exchange policy, müşteri-tüp/depozito), SOT-INV-001..004 (lokasyon, ledger,
  projection, sayım/fark), INV-STK-001..005, ADR-004/005.
- Lokasyon kümesi kapalı: Depo (SOT-OPS-002), Arac (Fleet kimliği — Vehicle
  Stock bağımsız lokasyon), Müşteri (SOT-CUS-001).
- Codex bulguları düzeltildi: CYL-003 ilişki/depozito vs INV fiziksel miktar
  ayrımı (paralel bakiye yasak); cross-owner atomiklik — tek commit sınırı
  bağlayıcı, outbox koreografisi ayrı Sales kararı; projection drift
  reconciliation'ı Inventory sahipliğinde ve görünür kayıtlı.
- Kanıt: doc-only; codex tur-3 temiz; CI 6/6; squash merge 0cc7d69.

## WORK_DONE — TBP-107 Cylinders modülü: tup_turu + HareketTuru (PR #76)

- Yeni `Cylinders` modülü 3 katmanlı kuruldu (Domain / Sozlesmeler /
  Altyapi); slnx, Api csproj+Program.cs, her iki test csproj'una bağlandı.
- `tup.tup_turu` katalog tablosu (CylindersMigrationAdimlari): ad 1-80,
  marka 1-60, kapasite_kg numeric(6,2); işletme başına aktif tekil ad
  (kısmi unique), bileşik isletme FK, whitespace CHECK (btrim kalıbı).
- `HareketTuru` kapalı enum `Cylinders.Sozlesmeler`'de — Inventory
  movement türlerini bu sözlükten tüketir (SOT-CYL-001).
- Codex P2'leri düzeltildi: kapasite domain doğrulaması numeric(6,2)
  aralık+2 ondalık hizalı; Guncelle validate-then-assign (kısmi
  mutasyon yok). Tur-3 temiz.
- SOT sözleşmesi §5 defer satırı "TBP-107'de implemente edildi" olarak
  kapatıldı.
- Kanıt: 15 Birim + 5 Entegrasyon odaklı; tam süit 278 Birim + 69
  Mimari + 738 Entegrasyon (tek düşen bilinen flaky
  TenantBaglantiPocTests, izole 1/1 yeşil); CI 6/6; squash 3440481.

## WORK_DONE — TBP-108 Inventory: stok lokasyon modeli (PR #77)

- Yeni `Inventory` modülü (Domain + Altyapi); `tup.stok_lokasyon` kapali
  lokasyon kümesi: `LokasyonTuru` (Depo/Arac/Musteri, SOT-INV-001 /
  INV-STK-003). `ck_lokasyon_tek_hedef` tur-hedef kolon uyumu,
  `ck_lokasyon_pasif` zaman tutarliligi.
- Her fiziksel hedefin tek aktif lokasyon kaydi:
  `ux_lokasyon_{depo,arac,musteri}_aktif` kismi unique'leri; pasif kayit
  hedefi serbest birakir.
- Bilesik FK'ler: (isletme_id, depo_id) -> tup.depo ve
  (isletme_id, musteri_id) -> tup.musteri; `ux_depo_isletme_id` TenantOps
  kataloguna `DepoBilesikAnahtarSurumu` adimiyla eklendi (TBP-99 emsali).
  arac_id fiziksel FK'siz — Fleet modulu sonraki faz (SOT doc'ta kayitli).
- Kanit: 6 Birim + 6 Entegrasyon odakli; tam suit 286 Birim + 69 Mimari +
  744 Entegrasyon sifir dusen; codex tur-1 temiz; CI 6/6; squash bc9243f.

## WORK_DONE — TBP-109 Inventory: hareket defteri + envanter projection (PR #78)

- `tup.stok_hareket` append-only defter: id v7, `hareket_turu` varchar(40)
  (canonical sozluk `StokHareketYazici`'de enum parametresiyle zorlanir;
  MimariKuralMotoru Domain->Sozlesmeler'i yasaklar), taraf basina
  `kaynak_durumu`/`hedef_durumu` (musteri emaneti Dolu duser, araca Bos
  girer), `miktar>0`, bilesik FK'ler, `ux_hareket_anahtar` idempotency +
  `ux_hareket_ters_tek` tek reversal; UPDATE/DELETE/TRUNCATE engelli.
- `tup.stok_bakiye` projection: AFTER INSERT trigger ile ayni
  transaction; kaynak UPDATE-first (CHECK kisiti ON CONFLICT
  arbiter'inden once calisir — eksi aday satir conflict'e ulasmaz,
  scratch postgres'te dogrulandi); dogrudan INSERT/UPDATE/DELETE/
  TRUNCATE engelli (SOT-INV-003).
- Yon kurallari yazicida kapali (TedariktenDoluKabul->Depo/Dolu,
  MusteridenBosAlim: Musteri Dolu->Arac Bos vb.); `ck_hareket_iki_uclu`
  eksik ucu DB'de reddeder; `ck_hareket_transfer_durum` transferde durum
  esitligi. Yeni Cylinders adimi `ux_tup_turu_isletme_id` bilesik FK icin.
- Codex 3 tur: P1 bakiye INSERT engeli, P1 transfer durum esitligi,
  P2 iki-uclu eksik uc duzeltildi; tur-2 "var olan surumu degistirme"
  bulgusu reddedildi (adim bu PR'da yeni, hic uygulanmadi).
- Kanit: 10 Birim + 14 Entegrasyon odakli; tam suit 296 Birim + 69
  Mimari + 752 Entegrasyon (2 dusen bilinen yuk-alti flaky, izole 2/2
  yesil); CI 6/6; squash 3cb1d48.

## WORK_DONE — TBP-110 (PR #79, squash a192aba)

Stok sayimi ve fark duzeltme is akisi (SOT-INV-004, Figma 8:87 'Sayim
farki' VERIFIED):

- `tup.stok_sayim` tutanagi + `tup.stok_sayim_kalemi` satirlari; kapali
  `SayimDurumu` (Acik->OnayBekliyor->Onaylandi->Uygulandi|Iptal);
  farksiz sayim dogrudan Uygulandi'ya gecer; zaman-damga tutarliligi
  ck'si, terminal-durum ve kalem-kilit trigger'lari.
- `StokSayimServisi`: farklar onay sonrasi SayimFarkDuzeltme
  hareketleriyle tek transaction'da deftere yazilir (INV-STK-005);
  deterministik `sayim:{id}:{sira}` anahtarlari.
- Gerekce zorunlulugu TenantOps politikasi servis parametresi olarak
  uygulanir (modul siniri); API ucu ayri pakette.
- Codex 4 tur: P2 kalem-kilidi yarisi (FOR SHARE trigger + servis FOR
  UPDATE ile serilestirildi), P2 anahtar cakismasi (deterministik sira
  no ile sifirlandi), P2 ozet uzunlugu -> nihai cozumle gecti -> temiz.
- Kanit: 15 Birim + 11 Entegrasyon odakli (eszamanlilik serilestirme
  testi dahil); tam suit 311 + 69 + 763 (tek dusen bilinen flaky,
  izole 2/2 yesil); CI 6/6.

## WORK_DONE — TBP-111 (PR #80, squash 264417b)

Musteri-tup emaneti ve depozito kaydi (SOT-CYL-003):

- `tup.musteri_tup_emaneti`: iliski + depozito sorumlulugu; adet basina
  depozito_birim_tutari (numeric(19,4), >=0, 0=depozitosuz); fiziksel
  adet tutulmaz — Inventory ledger'indan turetilir (sinir kurali).
- Kapali EmanetDurumu (Aktif->Kapali); tek aktif donem kismi unique;
  Kapali kayit degisime kapali ve kayit silinemez (trigger); bilesik
  FK'ler musteri + tup_turu'yu ayni isletmeye baglar.
- Codex 1 tur: P2 "Aktif kayit da silinemiyor" reddedildi — depozito
  yukumlulugu finansal iz tasir, yanlis kayit Kapat ile kapanir
  (no-delete disiplini).
- Kanit: 6 Birim + 4 Entegrasyon odakli; tam suit 317 + 69 + 767
  sifir dusen; CI 6/6.

## WORK_DONE — TBP-112 (PR #81, squash f717ad9)

Cross-brand CylinderExchangePolicy veri modeli (SOT-CYL-002):

- `tup.tup_degisim_kabul`: isletme basina marka kabul listesi — hangi
  markanin bos tupu takas kabul ediliyor. Aktif kabul
  (isletme_id, lower(marka)) harf-duyarsiz kismi unique; pasif kayit
  markayi serbest birakir.
- Evaluation semantigi domain doc'unda: ayni tur degisimi implicit
  izin; capraz markada iade markasi aktif kabulde + kapasite esit.
  Policy evaluation contract'i Sales'e sonraki pakette acilir
  (defer tablosunda acik kalir).
- Codex 2 tur: tur-1 P2 (raw marka tekilligi harf-duyarliydi)
  lower(marka) unique ile giderildi; tur-2 P2 (evaluation kodu
  yok) kapsam disi — ticket veri modeli, contract defer'da.
- Kanit: 5 Birim + 4 Entegrasyon odakli; tam suit 322 + 69 + 771
  sifir dusen; CI 6/6.

## WORK_DONE — TBP-113 (PR #82, squash 0059ca4)

Tedarikci dolu kabul / bos iade hareketleri (SOT-INV-002):

- StokHareketYazici tek-tarafli turlerde fazladan taraf kabul
  ediyordu — kaynakli TedariktenDoluKabul fiilen gizli transfer
  yaziyordu (canonical tur semantigi, INV-STK-001). KaynakYasak/
  HedefYasak/TekTaraf kural modlari eklendi; SayimFarkDuzeltme
  tam bir taraf gerektiriyor.
- Inventory 4. migration adimi StokHareketTekTarafSurumu:
  ck_hareket_tek_uclu (tek-tarafli turlerde fazladan taraf ret) +
  ck_hareket_tedarik_durum (kabul Dolu / iade Bos) DB savunmasi.
- TedarikciyeBosIade davranis kanitlari tamamlandi (oncesi yalniz
  enum varlik testiydi).
- Codex 1 tur: temiz. Not — tarihsel kayit ihlali riski teorik;
  yazici hep tek taraf yaziyordu, uretim tenant'i yok.
- Kanit: 6 Entegrasyon odakli; tam suit 322 + 69 + 777 sifir
  dusen; CI 6/6.

## WORK_DONE — TBP-114 (PR #83, squash 893cef4)

Concurrency ve oversell korumasi (INV-STK-005):

- Gercek bulgu: kutuplu transferde (A->B ve B->A eszamanli) sabit
  'kaynak once' islemi circular wait uretiyordu — uykulu trigger
  kopyasiyla deterministik 40P01 deadlock kanitlandi (red).
- Fix: Inventory 5. migration adimi StokKilitSirasiSurumu — bakiye
  anahtarlari (lokasyon_id, durum) lexicographic sirada islenir;
  circular wait imkansiz. stok_bakiye_dus/stok_bakiye_ekle helper'lari;
  hedef taraf UPDATE-first + NOT FOUND'da race-safe INSERT..ON CONFLICT.
- StokEszamanlilikTests (6): eszamanli oversell (23514), duplicate
  claim (23505), lost-update yok, olmayan bakiyede ilk cekim reddi,
  deadlock'suz kutuplu transfer (uykulu override ile deterministik).
- Codex 1 tur: temiz.
- Kanit: 6/6 odakli; tam suit 322 + 69 + 783 sifir dusen; CI 6/6.
- Not: disaridan sirasiz satir kilidi alan (SELECT..FOR UPDATE)
  cagiranlar ordering'i bozabilir — dogrudan bakiye yazimi zaten
  trigger'la yasak; sinir review kaydina islendi.

## WORK_DONE — TBP-115 (PR #84, squash 9739727)

- Kapsam: SOT-INV-003/ADR-005 reconciliation sahiplik contract'i —
  tup.stok_uyum append-only calisma kaydi (drift sessizce
  duzeltilemez; her calisma gorunur iz birakir) + tup.stok_bakiye_rebuild
  deterministik rebuild (ayni ledger ayni projection; guncelleme_zamani
  ledger'daki son katki hareketinden, now() yok).
- StokBakiyeUyumlastirici (Altyapi): bagimsiz ledger hesabiyla drift
  tespiti; tespit+onarim+kayit tek tx; tetikleme istek-uzerine.
- Codex tur-1 gercek bulgulari: (P1) rebuild_izni GUC'i herhangi bir
  cagiran tarafindan set_config ile acilabilirdi — flag kaldirildi,
  trg_bakiye_dogrudan artik deger denetimi yapar: derinlik 0'da yalniz
  ledger agregatiyla birebir ayni (miktar, guncelleme_zamani) yazimi
  gecer; UPDATE'te anahtar kolonlar kilitli; DELETE yalniz net-0
  kovada. Bypass imkansiz — drift uretebilecek yazim deger bazinda
  reddedilir, rebuild satirlari tanim geregi tutarlidir. (P2) okuma ile
  rebuild arasinda hareket kabulu — tx basinda LOCK TABLE stok_hareket
  SHARE ROW EXCLUSIVE ile ledger donduruldu (hareket INSERT'i ROW
  EXCLUSIVE ile cakisir; kilit ilk isken deadlock olusmaz). (P2) detay
  4000 char tasmasi — sinirda kirpilir, kalan farklar sayiyla isaretlenir.
- Codex tur-2: P3 doc duzeltmesi (SOT satiri yeni modeli anlatiyor),
  baska bulgu yok.
- Kanit: 10 Entegrasyon + 3 Birim odakli; tam suit 325 + 69 + 793
  (tek dusen DenetimYaziciTests — yuk-alti flaky, izole 20/20 yesil,
  diff'le iliskisiz); CI 6/6.
- Drift enjeksiyonu testlerde DISABLE/ENABLE TRIGGER ile yapilir —
  tutarlilik denetimi drift'li yazima izin vermez (kasten).

## QUESTION — P08-GATE insan onayı (TBP-116 / TBP-105 epic)

P08 Tüp Hareket Defteri ve Envanter çekirdeği tamamlandı. Onay istenen kapsam:

- **SOT sahipliği**: `docs/mimari/Cylinder-Inventory-SOT-ve-Sahiplik-Sozlesmesi.md`
  (TBP-106, PR #75) — SOT-CYL-001..003, SOT-INV-001..004, INV-STK-001..005,
  ADR-004/005 sınırları + defer tablosu.
- **Cylinders**: `tup.tup_turu` katalog + `HareketTuru` canonical sozlugu
  (PR #76); `tup.musteri_tup_emaneti` iliski+depozito sorumlulugu, tek aktif
  donem, fiziksel adet tutulmaz (PR #80); `tup.tup_degisim_kabul` marka kabul
  listesi — harf-duyarsiz tekil, degerlendirme semantigi kayitli (PR #81).
- **Inventory**: kapali lokasyon kumesi Depo/Arac/Musteri (PR #77);
  `tup.stok_hareket` append-only ledger + `tup.stok_bakiye` projection,
  taraf-basi kaynak/hedef durum, yon disiplini yazici+DB CHECK'leri (PR #78);
  `tup.stok_sayim`+`stok_sayim_kalemi` sayim tutanagi, kapali state machine,
  farklar SayimFarkDuzeltme hareketiyle deftere (PR #79); tek-tarafli
  tedarik turlerinde fazladan-taraf = gizli transfer yasagi (PR #82).
- **Concurrency**: deterministik kilit sirasi — kutuplu transfer deadlock'u
  tamamen onlendi (red kanitli), oversell/duplicate/lost-update/ilk-cekim
  eszamanlilik kanitlari (PR #83).
- **Reconciliation**: `tup.stok_uyum` append-only gorunur kayit +
  deterministik `stok_bakiye_rebuild` (ayni ledger ayni projection);
  dogrudan-yazim guard'i deger denetimi (ledger agregatiyla birebir
  tutarli olmayan derinlik-0 yazimi gecemez); uyum SHARE ROW EXCLUSIVE
  ile dondurulmus ledger'da tek tx (PR #84).
- **Defer'ler**: sayim/adjustment API ucu, depozito tahsilati ve policy
  evaluation contract'i Sales fazi; audit hedefi TBP-202.
- **Kanit**: tam suit 325 Birim + 69 Mimari + 793 Entegrasyon; her PR'da
  codex diff review (bulgular giderildi) + CI 6/6.

Soru: P08-GATE onaylanıyor mu? Onayla P09 (Satış ve POS) açılır.

## WORK_DONE — TBP-118 (PR #85, squash 47261ed)

P09 faz-acilis contract paketi: Satis-POS-Transaction-Contract-ve-
Sahiplik-Sozlesmesi.md — Sales SOT kapsami (SOT-SAL-001/002), tek-commit
orchestration modeli ve sahip domainlerle erisim kurallari.

- Sale aggregate + kapali durum kumesi: Taslak -> Tamamlandi ->
  (Iptal | Ters); serbest state yok, hard-delete yok.
- Tek transaction sinirinda sahip cagrilari: stok etkisi
  StokHareketYazici (AractanMusteriyeTeslim / MusteridenBosAlim), cari
  posting Accounting, emanet Cylinders — kismi commit yasak, outbox
  koreografisi bu sozlesmede secilmedi.
- Odeme modeli: OdemeTuru kapali kumesi {Nakit,Kart,Banka,Cari};
  parcali odeme kompozisyon (cok satir), sum(odeme)=genel_toplam
  tamamlama onkosulu. Cari satir tahsilat degil borclandirma —
  Accounting'e brut borc + Nakit/Kart/Banka tahsilat etkileri.
- Policy evaluation satis tx'i icinde tek seferde; karar ani
  degerlendirme — politika degisimi ileriye donuk, snapshot satira
  yazilir (marka+kapasite+sonuc).
- Reversal: orijinal-id uzerinde unique tek aktif reversal;
  satis-ters:{orijinalId}:{sira} idempotency kalibi; reversal kendi
  SAT belge nosunu BelgeNumaraUretici'nden alir (BelgeTuru uzantisi
  TBP-119).
- Figma VERIFIED dayanak: 4:2 POS ana, 7:609 odeme/tamamlama (Nakit/
  Kart/Cari/Parcali cipleri, bos iade 'Parasal etki yok', SAT-2026-
  000184 belge no, Taslak/Satisi Tamamla), 8:169 yetersiz stok,
  8:211 kredi limiti.
- Defer tablosu TBP-119..127 ile birebir; ara lokasyon cozumleme
  TBP-119 karari.
- Codex 3 tur -> temiz: tur-1 (policy yarisi, cari ayrimi, reversal
  kapsami, INV eslestirmesi), tur-2 (OdemeTuru/Banka celiskisi,
  karar-ani kurali), tur-3 temiz.
- Doc-only paket: backend testi gerekmiyor; kabul yolu tutarlilik
  incelemesi + CI 6/6 (factory flake re-run'da yesil — TEST-TBP-238-
  LOCK-01 setImmediate yarisi, diff'le iliskisiz, lokal 5/5+3x20 yesil).

## WORK_DONE — TBP-119 (PR #86, squash 7f71be2, 2026-12-19)

- Sales modulu kuruldu: Sales.Domain (Satis aggregate'i, SatisKalemi,
  SatisOdeme, kapali SatisDurumu Taslak->Tamamlandi|Ters, OdemeTuru
  {Nakit,Kart,Banka,Cari}) + Sales.Altyapi (DbContext, migration adimi,
  SatisServisi). Mimari testler 69/69 yesil — proje taramasi uyumlu.
- satis/satis_kalemi/satis_odeme tablolari + trigger'lar: kanonik giris
  yalniz Taslak, geri-gecis yasak, terminal satis silinemez, Tamamlandi
  gecisinde odeme-toplami=genel_toplam + cari-musteri baglari +
  kalemler/odemeler kilitli.
- SatisServisi tek NpgsqlTransaction orchestration'i: SAT belge no +
  aggregate + AractanMusteriyeTeslim stok hareketleri ayni commit'te;
  hareket anahtarlari satis:{id}:{sira}; FOR UPDATE + atomik
  ux_satis_idempotency claim'i; istek ozeti SHA-256 replay/conflict.
- Sahip contract'lari (DbConnection, DbTransaction) parametreli:
  IStokHareketSozlesmesi (Inventory) + IBelgeNumaraSozlesmesi
  (TenantOps) + Altyapi uyarlayicilari; BelgeNumaraUretici tx-aware
  cekirdek (standalone API korunur, BelgeTuru.Satis TBP-91'den).
- Lokasyon cozumleme karari: cagiran kaynak/hedef lokasyon id'sini acik
  verir — servis cozumlemez (sozlesmeye islendi).
- Bos-iade stok etkisi TBP-121 defer'i: bos_iade>0 kalemli satis
  Tamamla'da SATIS_BOS_IADE ile reddedilir (yarim akis yok).
- Codex 2 tur -> temiz: tur-1 P2 x2 giderildi — (a) idempotency ozeti
  decimal'lari InvariantCulture'a alindi (kultur degisiminde sahte
  conflict riski); (b) unique-claim recovery sorgusu rollback'lu tx
  uzerinden kosuyordu -> UseTransactionAsync(null) detach + autocommit,
  eszamanli ayni-anahtar replay testiyle kanitlandi.
- Testler: 12 Birim + 9 Entegrasyon; tam suit 337+69+802 sifir dusen;
  dotnet format verify temiz; CI 6/6.

## WORK_DONE — TBP-120 (PR #87, squash 1aa1342, 2026-12-19)

- Accounting.Sozlesmeler projesi kuruldu: ICariSatisPostingSozlesmesi
  (conn+tx sahip-cagri modeli) + CariTahsilatSatiri(sira, tutar).
- CariSatisPostingSozlesmeUyarlayici: musteri advisory lock
  (20261214+hashtext, MusteriCariUclari kalibi) + acik bakiye + net
  cari etki limit degerlendirmesi ayni tx'te; KREDI_LIMIT_ASIMI
  kararli hata. Brut Borc (genel_toplam, vade_tarihi kredi sartindan)
  + Alacak satirlari (Nakit/Kart/Banka); Cari satiri ayri tahsilat
  uretmez — net etki tanim geregi cari tutari. Deterministik
  anahtarlar: satis-cari:{satisId}:borc / :tahsilat:{sira}.
- SatisServisi orchestration'a 3. adim eklendi (belge -> stok -> cari):
  musteri varken posting ayni tx'te; isletme kredi politikasi TenantOps
  ayarindan in-tx okunur (satir yoksa fail-closed true). Musterisiz
  satis posting atlar.
- Testler: 5 yeni Entegrasyon (brut/tahsilat ayrimi + net 0 bakiye,
  cari bakiye +400 + vade=30g, limit+politika tam rollback — satis/
  cari/hareket/sayac izi temiz, politika-acik commit, musterisiz
  posting yok) + replay testinde cari tekillik kaniti.
- Tam suit 337+69+807 (tek dusen MigrationIsi_GecersizDurumDegeri —
  conn-timeout yuk flak'i, izole 2/2 yesil, diff'le iliskisiz);
  Codex tur-1 temiz; CI 6/6.

## WORK_DONE — TBP-121 (PR #88, squash b2c8226, 2026-12-19)

- IStokHareketSozlesmesi.BosIadeYazAsync + StokHareketSozlesmeUyarlayici:
  HareketTuru.MusteridenBosAlim, musteri/Dolu -> arac/Bos (emanet duser,
  bos girer; parasal etki uretmez). conn+tx sahip-cagri modeli korunur.
- Satis.Tamamla'daki SATIS_BOS_IADE defer gate'i kaldirildi; orchestration
  kalem basina teslim + iade hareketini ayni tx'e yazar; deterministik
  anahtar kalibi satis:{satisId}:{sira}:iade.
- Ayni tup turu degisimi implicit izinlidir; capraz marka/tur takas
  policy evaluation'i sozlesme 2.5 uyarinca TBP-123 defer'inda kalir
  (defer satiri guncellendi).
- Testler: iade hareketi + bakiye kanitlari (musteri Dolu -1, arac Bos +1),
  emaneti asan iade tam rollback (satis/cari/hareket/sayac izi temiz);
  birim testi bos-iadeli tamamlamanin parasal etkisiz oldugunu kanitlar.
- Odakli: 12 Birim + 16 Entegrasyon; tam suit 337+69+809 sifir dusen;
  dotnet format verify temiz; Codex tur-1 temiz; CI 6/6.

## WORK_DONE — TBP-122 (PR #89, squash, 2026-12-19)

- IMusteriEmanetSozlesmesi (Cylinders.Sozlesmeler) + MusteriEmanetSozlesmeUyarlayici:
  conn+tx sahip-cagri modeli; Aktif emanet yoksa acilir, varsa depozito
  birim tutari son anlasmaya guncellenir (idempotent upsert).
  Serilestirme: (musteri, tup turu) bazinda pg_advisory_xact_lock,
  namespace 20261222 (cari'nin 20261214'uyle cakismaz).
- SatisKalemi: depozito_birim_tutari snapshot + depozito_tutari =
  (miktar - bos_iade) x birim — degisim net adet uzerinden; bos_iade <=
  miktar zorlanir (net negatif = depozito iadesi, defer'da: fail-closed).
- genel_toplam = sum(tutar + depozito_tutari); satis_kilit_engelle
  guncellendi (depozito dahil sum + musteri-depozito kontrolu);
  depozito>0 musteri baglantisi gerektirir (SATIS_DEPOZITO).
- Orchestration adim 4: musterili satista her kalem icin emanet ayni
  tx'te islenir (depozitosuz satirda iliski kaydi yine acilir — fiziksel
  adet ledger'dan turetilir). IstekOzeti depozito dahil invariant.
- Sales migration 2. adim (SatisDepozitoSurumu): depozito kolonlar,
  ck_skalem_bos_sinir/depozito_*, trigger guncellemesi.
- Kararlar sozlesme 2.1'e islendi (TBP-122 kararlari blogu) + defer
  satiri kapatildi.
- Testler: 5 yeni Birim + 5 yeni Entegrasyon (emanet acilis, son-anlasma
  guncelleme, depozitosuz iliski, musterisiz SATIS_DEPOZITO rollback,
  DB kisit kanitlari); bosIade>miktar testi domain reddine cevrildi.
- Tam suit 342+69+814 sifir dusen; Codex tur-1 temiz; CI 6/6.

## WORK_DONE — TBP-123 (PR #90, squash 63fb866)

SOT-CYL-002 / Satis-POS sozlesmesi 2.5: capraz-tur degisim politikasinin
satis transaction'i icinde degerlendirilmesi.

- IDegisimPolitikasiSozlesmesi (Cylinders.Sozlesmeler, conn+tx sahip-cagri,
  yalniz okuma) + DegisimPolitikasiSozlesmeUyarlayici: ayni tur implicit
  izin; capraz turde iade markasi aktif kabul listesinde (aktiflik
  PasiflestirmeZamani==null uzerinden — Aktif property EF'de Ignore),
  tam eslesme OrdinalIgnoreCase (bellek ici; ILIKE joker semantigi
  tasimaz); kapasite esitligi zorunlu.
- SatisKalemiGirdisi.IadeTupTuruId: capraz-tur iade kimligi; etkin iade
  turu MusteridenBosAlim hareketine yazilir; istek ozetine dahil.
- Karar snapshot'i satira: iade_marka + iade_kapasite_kg +
  degisim_sonucu (ImplicitIzin/KabulIzin); ret SATIS_DEGISIM ile tam
  rollback. Bos iadesiz kaleme iade turu verilemez.
- Sales migration 3. adim (SatisDegisimSurumu): yeni kolonlar +
  fk_skalem_iade_tup_turu + ck_skalem_iade_tur + ck_skalem_degisim
  (snapshot hep-birlikte; sonuc iade turuyle uyumlu) +
  satis_kilit_engelle Tamamlandi dalinda karar zorunlulugu.
- Implementation notu: karar snapshot'i durum gecisinden once ayni tx'te
  ayri SaveChanges'le flush edilir — trigger satirlarin son halini gorur.
- Codex tur-1: iki soru cozuldu — karar zorunlulugu yalniz
  Taslak→Tamamlandi gecisinde (Iptal/Ters etkilenmez; migration-oncesi
  Taslak'lar serviste otomatik yeniden degerlendirilir → sozlesmeye not);
  politika-yarisi kurali sozlesme 2.5'te zaten kabul edilmis (committed-
  liste aninda karar, snapshot ileriye donuk belge).
- Testler: 6 yeni Birim + 7 yeni Entegrasyon (implicit snapshot, capraz-
  tur tam akis + iade-turu hareketi, marka-kabulde-degil/kapasite-farkli/
  pasif-kabul rollback, ozet ayrimi conflict, bos-iadesiz iade turu
  reddi, migration adim sayisi).
- Tam suit 348+69+821 — tek dusen TenantBaglantiPocTests havuz ust
  siniri (izole 2/2 yesil, diff'le iliskisiz); CI 6/6 (ilk Flutter job
  Maven 429 — rerun'da gecti).

## WORK_DONE — TBP-124 (2026-12-19, PR #91, squash 2874367)

- satis basligina indirim_tutari + indirim_gerekcesi +
  fiyat_onay_kullanici_id snapshot'i; genel_toplam = urun ara toplami -
  indirim + depozito toplami (Figma 7:609 Tutar Ozeti). Indirim yalniz
  urun ara toplamini asamaz — depozito indirilemez (SATIS_INDIRIM).
- satis_kalemi.liste_birim_fiyat: cagiranin Pricing'den cozdugu
  referans fiyat snapshot'i (lokasyon cozumleme precedenti);
  birim_fiyat <> liste = override (FiyatOverrideMi). Liste verilmezse
  override tespit edilemez — caller yukumlulugu sozlesmeye yazildi.
- Yetki kurali: fiyat_degisikligi_yonetici_onayi_zorunlu TenantOps
  ayarindan in-tx okunur (degerlendirme-ani committed deger; satir
  yoksa fail-closed zorunlu). Ayar acikken indirim>0 veya override'li
  kalem onaysizsa SATIS_FIYAT_YETKI tam rollback; kural servis +
  satis_kilit_engelle (P0001) cift katman; tamamlanmista alanlar
  dondurulur. Onaylayan kimligin rol dogrulamasi TBP-78 rol modeline
  defer (sozlesme 4) — kayit beyan+karar ani belgesi.
- Cylinders: DegisimPolitikasiSozlesmeUyarlayici'na
  farkli_marka_degisimi_izinli ana anahtari baglandi (TBP-123 boslugu)
  — false iken capraz degisim kabul listesinden bagimsiz ret; ayni-tur
  implicit etkilenmez; ayar satiri yoksa fail-closed kapali.
- Sales migration 4. adim (SatisFiyatYetkiSurumu): yeni kolonlar +
  ck_satis_indirim_tutar/gerekce + ck_skalem_liste_fiyat +
  satis_kilit_engelle toplam formulu ve yetki zorunlulugu.
- KrediPolitikasiOkuAsync -> IsletmeAyarlariOkuAsync (iki bayrak tek
  sorguda); istek ozeti liste_fiyat+indirim+onay segmentleriyle genisledi.
- Codex: 2 tur — P2 rol-dogrulamasi bulgusu sozlesme 4 TBP-78 defer'i
  ile belgelenmis (kaynak yok, bilincli sinir); P2 test eksigi (cari+
  hareket izi kanitlari) giderildi.
- Testler: 6 yeni Birim + 8 yeni Entegrasyon (marka-izni-kapali capraz
  ret, indirim+onay tam akis + cari brut borc indirimli, onaysiz ayar
  acik/kapali, override onaysiz/onayli, gerekce/ara-toplam domain
  reddi, trigger P0001 kaniti); capraz testler flag=true seed'ler.
- Tam suit 354+69+829 — 3 dusen hep Npgsql conn-timeout flake'i
  (TenantBaglantiPocTests x2 + DenetimYaziciTests, izole 3/3 yesil,
  diff'le iliskisiz); CI 6/6.

## WORK_DONE TBP-125 — satis iptal/ters (reversal) akislari (2026-12-19)

- Kapsam: contract 3 (SOT-SAL-002) iptal + reversal orchestration;
  yeni DDL yok (ters_satis_id/ux_satis_ters_tek/ux_*_ters_tek
  TBP-119'da kurulmustu).
- SatisServisi.IptalEtAsync: FOR UPDATE satis; Taslak -> Iptal
  effectsiz, Tamamlandi -> Iptal stok+cari ters etkileri ayni tx'te;
  Iptal replay idempotent. TersSatisOlusturAsync: orijinal FOR UPDATE
  + mirror reversal satis (kalem/odeme/karar/indirim/onay kopyasi,
  kendi SAT belge no, ters_satis_id=orijinal.Id); orijinal Ters'e
  gecer — cift yonlu bag; reversal idempotency 'satis-ters:{orijId}'.
- IStokHareketSozlesmesi.TersHareketYazAsync: taraflari swap'li
  TersKayit (bakiye etkisi geri alinir); ters-in-tersi + orijinal
  yoklugu STOK_TERS.
- ICariSatisPostingSozlesmesi.SatisTersPostingYazAsync:
  satis-cari:{id}:* kayitlarina satis-ters:{id}:* ters kayitlar;
  orijinal borc yoksa CARI_TERS.
- Emanet karari (sozlesme 3): reversal'da ayri Cylinders yazimi yok —
  depozito yukumlulugu birim x ledger adedinden turemsel, ters
  hareketler sayimi geri aldigindan yukumluluk kendiliginden duzelir;
  sart 'son anlasma' kalir.
- Bug fix: tum tx'li servis metotlari finally'de context'i islemden
  ayirir — ayni baglamda ardisik cagrilarda olu-tx enlistment hatasi
  ("Transaction is already completed") giderildi; TBP-119 recovery
  dersinin genellemesi.
- Codex: 1 tur — P0/P1 yok; P2 eszamanlilik kaniti eksigi 2 yeni
  yaris testiyle kapatildi (iki reversal cagrisi tek reversal replay;
  iptal+ters yarisinda tek kazanan + tek ters-etki seti).
- Testler: 3 yeni Birim (IptalEt gecisleri, Tamamla tersSatisId) +
  8 yeni Entegrasyon (iptal tam akis, replay, taslak iptal, reversal
  tam akis bos-iadeli, replay, durum reddi, 2 eszamanli yaris).
- Tam suit 357+69+835 — sifir dusen; CI 6/6. PR #92 squash df0b789.

## WORK_DONE TBP-126 — Satis API uclari + Figma 7:609 desktop POS (2026-12-19)

- Tam dikey dilim: openapi Satis semalari TBP-119..125 gercegine
  guncellendi (kalemler/odemeler[]/aracLokasyonId/musteriLokasyonId/
  indirim+fiyatOnayKullaniciId, durum Taslak/Tamamlandi/Iptal/Ters,
  belgeNo, tersSatisId); yeni ops listSales/getSale/completeDraftSale
  (taslak bayragi)/cancelSale/reverseSale/listTupTurleri/
  listStokLokasyonlar; pilot matris satirlari revize + 6 yeni davranis.
- Backend: SatisUclari (TenantOturumuPolitikasi; SATIS_*/KREDI_LIMIT_
  ASIMI/STOK_*/CARI_TERS -> HATA_ZARFI 400/409 eslemesi) + PosUclari
  lookup uclari (cagiran lokasyon kimligini acik verir — contract
  kurali); TenantUcYardimcilari'na ortak helper'lar tasindi;
  SalesMigrationAdimlari DI'a eklendi.
- Flutter: GirisKabugu devamEkrani callback + OturumYoneticisi.api
  getter (tup_auth); PosEkrani — katalog, musteri secici, kalem
  kartlari, Tutar Ozeti (ara toplam - indirim + depozito, Figma 7:609),
  Nakit/Kart/Banka/Cari + Parcali odeme, Taslak/Tamamla, Idempotency-
  Key intent'ten, hata kodlari POS uyarisina mapli.
- tup_api + admin-web uretilen client regen; pubspec.lock CI'daki
  Flutter 3.41.6 pin'leriyle uretildi (3.50.1 cozumlemesi SDK-pinned
  paketleri yukseltiyordu).
- Codex: P0/P1 yok; Idempotency-Key-on-derived-key bulgusu contract
  invariant'i yonunde korundu (stok/finans yazmasi header zorunlu).
- Testler: SatisApiEntegrasyonTests 12/12; contracts test 52/52;
  flutter tup_desktop 5/5, tup_auth 114/114, analyze temiz; tam suit
  357+69+848/849 (1 Npgsql conn-timeout flake, izole rerun yesil).
- Canli dogrulama: yerel docker stack (postgres + openbao TLS/AppRole
  + api + seed) uzerinden POST /api/v1/oturumlar login ve
  /tup-turleri + /stok-lokasyonlar gercek veri dondu.
- PR #93. CI 5/6 yesil; kalan kapi kirici-degisiklik-onay — PR
  body'sinde etki/gecis plani bolumleri dolu; yazardan farkli kisiden
  head SHA (b088b35) icin APPROVED review gerekli (Human Gate,
  merge bekliyor).

## WORK_DONE TBP-127 — POS Golden Scenario + yaris/idempotency kanitlari (2026-12-19, PR #94, squash d87f0f8)

- docs/mimari/Satis-POS-Golden-Senaryolari.md: GS-TBP-127-01..06
  normatif senaryolari (Test Oracle std 10 sablonu; Jira erisilemez
  oldugundan todo.md SOT kuraliyla burada) — kanonik satis, atomik
  rollback, idempotency replay/conflict, 5 eszamanli yaris, reversal/
  iptal, yetki/limit retleri; her satir 8 etki matrisi + gercek test
  adiyla eslenik (41 referans dogrulandi).
- Yeni testler: TamamlaAsync_FarkliAnahtarSonStokYarisi_TekKazanan
  (dis FOR UPDATE bariyeri ile garantili gercek yaris; kaybeden
  ck_bakiye_miktar 23514) ve TaslagiTamamlaAsync_EszamanliIkiCagri_
  TekTamamlanma (kaybeden SATIS_DURUM; final state tam exact).
- Davranis degisikligi yok — kanit katmani (test + dokuman).
- Codex: P1 (kaybeden ret-nedeni + final state eksigi) ve P2 (senkron
  baslangic + wildcard test adlari) fix'lendi; kilit bariyeri
  kalibi eklendi.
- Odakli: 46/46 SatisVeritabaniTests; yaris testleri 3/3 tekrar yesil.
- Tam suit 357+69+851 — 2 Npgsql conn-timeout flake'i (izole 4/4
  yesil, diff'le ilgisiz); CI 6/6.

## WORK_DONE TBP-128 — P09-GATE insan onayi (2026-12-19)

- Politika 5'in 6 kriteri saglandi: 10/10 is Done (PR #85-94),
  cikis kaniti GS-TBP-127-01..06 + 48 satis + 12 API + 5 widget
  testi, acik karar yok, risk kapilari gecmis, kanit kayitli,
  cycle/bypass yok.
- Defer kayitlari sozlesme 5'te belgeli olarak ileri tasindi.
- Kayit: review.md ACCEPTED(insan onayi); todo.md P09 DONE / P10 acik.

## WORK_DONE — TBP-130 (PR #95, squash ebaa201)

P10 faz-acilis contract paketi: docs/mimari/Siparis-Teslimat-Filo-
Sahiplik-ve-Durum-Sozlesmesi.md — Orders/Delivery/Fleet SOT kapsami
(SOT-ORD-001/002, SOT-DEL-001/002, SOT-FLT-001/002), kapali durum
kumeleri, tek-tx sinirlari, idempotency ve TBP-131..139 dogrulama
eslemesi.

- Siparis durum kumesi: Olusturuldu -> Atandi -> Yolda -> (TeslimEdildi
  | Basarisiz | Iptal); taslak yok — telefonla hizli siparis tek
  atomik cagri, kalem+fiyat/lokasyon snapshot + ORD belge no.
- Dispatch gorevi: siparis basina tek aktif gorev (unique partial);
  GorevAta atomic claim, kurye/arac aktif-gorev kisitlari; uygunluk
  sonucu Fleet contract'indan snapshot.
- Teslimat + deneme ayrimi: BasarisizBildir yalniz denemeyi kapatir
  (teslimat Yolda'da kalir, siparis bildirilmez); TeslimatiKapat
  terminal kapanis + TeslimSonucuBildir(Basarisiz). Retry = yeni
  deneme (SOT-DEL-002 reconcile), yalniz teslimat Yolda'dayken.
- TeslimEt tek-tx: siparis dogrulama + Inventory hareketleri
  (AractanMusteriyeTeslim/MusteridenBosAlim) + emanet + tahsilat
  (tahsilat:{deliveryId}) + TeslimSonucuBildir; kismi commit yok.
- IadeKapat (TBP-138): AractanDepoya + farkta SayimFarkDuzeltme.
- Idempotency: siparis:{intent-key}; atama:{gorevId} ve adim anahtarlari
  turetilmis; HTTP yazmalari Idempotency-Key tasir.
- Defer: dispatch/kurye Figma UI (R0.3), rota/GPS, offline kurye
  (INV-OFF), siparis reaktivasyonu -> TBP-137 karari.
- Codex 3 tur: P1 x2 (deneme/teslimat kapanis ayrimi, terminal
  teslimatta retry) duzeltildi -> tur-3 temiz.
- Doc-only paket: backend testi yok; tutarlilik incelemesi + CI 6/6.

## WORK_DONE — TBP-131 (PR #96, squash 17bbd15)

Orders modulu dikey dilimi: telefonla hizli siparis servis katmani
(SOT-ORD-001/002 + sozlesme 2.1/4) — POST /siparisler ucu yok
(openapi'da path yok; endpoint icat edilmez kurali).

- Orders Domain: Siparis aggregate'i (kapali gecis Olusturuldu ->
  Atandi -> Yolda -> TeslimEdildi|Basarisiz|Iptal), SiparisKalemi
  (urun + tup_turu + miktar + fiyat snapshot), SiparisDurumu,
  SiparisFiyatKaynakTuru.
- Orders Altyapi: OrdersTenantVeritabaniBaglami + OrdersMigrationAdimlari
  (tup.siparis + tup.siparis_kalemi, ux (isletme,idempotency_key),
  ux belge_no, kimlik/idempotency immutability + kapali-gecis trigger'lari,
  kalem age(xmin) olusturma-tx kisiti); SiparisServisi.OlusturAsync
  tek-tx: istek ozeti SHA -> claim -> ORD belge no -> referans + kalem
  dogrulama -> per-kalem fiyat snapshot -> tek commit.
- Pricing.Sozlesmeler (yeni proje): IFiyatCozumlemeSozlesmesi.CozAsync
  cagiranin conn+tx'inde calisir; FiyatCozumlemeServisi — musteri ozel
  fiyat (en guncel) > aktif liste fiyati > kararli FIYAT_YOK.
- TenantOperations: SonrakiSiparisNumarasiAsync + adapter (BelgeTuru
  Siparis/'ORD' zaten kanonik).
- Customers migration: ux_adres_isletme_musteri_id — siparisin bilesik
  adres FK hedefi.
- Kalem dogrulamasi: urun aktif + turu='Tup', tup_turu aktif;
  urun<->tup_turu kanonik eslesmesi yok (UrunTuru yorumu: mantiksal
  referans ileride) — eslestirme satis emsali gibi operasyonel girdi.
- Testler: 14 birim + 12 entegrasyon; 4 paralel ayni-anahtar yarisi
  tek kazanan + izlemesiz replay; FIYAT_YOK/dogrulama ret'lerinde
  belge sayaci harcanmaz.
- Codex 3 tur: P1 x3 (ghost-entity replay -> ChangeTracker.Clear +
  AsNoTracking; generic catch'e rollback; kalem urun/tup dogrulamasi)
  + P2 x2 (geri-tarih mutasyonsuz red; belge no dogrulama sonrasi)
  duzeltildi -> tur-3 temiz.
- Tam suit: 370 Birim + 69 Mimari + 860/861 Entegrasyon (1 Npgsql
  conn-timeout flake, izole yesil); CI 6/6.

## WORK_DONE 2026-12-19 — TBP-132 (PR #97, squash 2687131)

- Orders dispatch: TeslimatGorevi aggregate + GorevDurumu kapali kume
  (Bekliyor->Atandi->Tamamlandi|Basarisiz|Iptal); atamada kurye/arac/
  lokasyon/kapasite snapshot'i.
- tup.teslimat_gorev: ux_gorev_siparis_aktif / ux_gorev_kurye_aktif /
  ux_gorev_arac_aktif partial unique + kilit/gecis trigger'lari.
- DispatchServisi: GorevOlusturAsync (FOR UPDATE siparis kilidi ile
  uygunluk+insert tek tx; aktif-gorev replay) ve GorevAtaAsync
  (tek-tx atomic claim: gorev FOR UPDATE + Fleet uygunluk + arac
  lokasyon snapshot + siparis Atandi ayni commit; replay /
  ATAMA_CAKISMA / FILO_UYGUNSUZ kararli ret'ler).
- Yeni Fleet modulu (SOT-FLT-001/002): Arac (plaka+kapasite) +
  IAracUygunlukSozlesmesi/AracUygunlukServisi — arac aktif, kapasite
  yeterli, kurye aktif kullanici_sube_atamasi (salt-okunur).
- Testler: 14 birim + 13 entegrasyon; eszamanli atama yarisi tek
  kazanan + ATAMA_CAKISMA; FILO_UYGUNSUZ yollari (pasif arac,
  kapasite, atamasiz kurye); trigger terminal kilidi.
- Bug fix (latent): commit sonrasi EF CurrentTransaction temizligi —
  ayni DbContext uzerinde sonraki sorgularin tamamlanmis tx'e komut
  baglamasini onler (SiparisServisi + DispatchServisi).
- Codex 2 tur: P1 (GorevOlustur siparis kilitleme — FOR UPDATE)
  duzeltildi -> tur-2 temiz.
- Tam suit: 382 Birim + 69 Mimari + 876 Entegrasyon, 0 hata; CI 6/6.
- Siradaki: TBP-133 arac yukleme/bosaltma transferleri (Inventory
  DepodanAraca/AractanDepoya akisinin dispatch baglami).

## WORK_DONE TBP-133 (2026-12-19, PR #98, squash 6d4aa85)

- Yeni Delivery modulu (SOT-DEL-001): Teslimat aggregate + kapali gecis
  kumesi (Planlandi->Yuklendi->Yolda->TeslimEdildi|Basarisiz;
  Yolda->Basarisiz TeslimatiKapat ile gecerli); tup.teslimat +
  ux_teslimat_siparis (teslimat:{siparisId} turetilmis anahtar) +
  ux_teslimat_isletme_id + kilit/gecis trigger'lari.
- ITeslimatSozlesmesi/TeslimatSozlesmeUyarlayici: TeslimatiBaslatAsync
  get-or-create replay (unique yarisi kaybedeni kazanani okur);
  YuklemeyiTamamlaAsync Planlandi->Yuklendi + Yuklendi replay no-op;
  cagiranin conn+tx'ine enlist olur.
- IStokHareketSozlesmesi genisletildi: YuklemeYazAsync (DepodanAraca)
  + BosaltmaYazAsync (AractanDepoya) — sahip yon/durum kurallari
  (AyniDurum) tek govdede; kaynak bakiyesi sahip kisitla zorlanir.
- DispatchServisi.GorevYukleAsync: tek-tx — gorev FOR UPDATE (Atandi),
  TeslimatiBaslat, kalem basina 'yukle:{teslimatId}:{sira}' DepodanAraca,
  YuklemeyiTamamla; teslimat Yuklendi ise replay no-op, Yolda+ uzeri
  TESLIMAT_DURUM. Yetersiz depo stogu ck_bakiye_miktar ile tam rollback.
- DispatchServisi.GorevBosaltAsync: fiziksel AractanDepoya yazimi
  ('bosalt:{gorevId}:{no}:{sira}'); durum etkisi uretmez — iade
  kapanisi TBP-138'e defer; tekrar ayni bosaltma BOSALT_CAKISMA.
- Testler: 7 birim (Teslimat) + 10 entegrasyon (tek-tx kanit, replay,
  yetersiz stok rollback, STOK_YON ret, trigger gecis redleri).
- Codex tur-1 temiz (bulgu yok). Tam suit: 392 Birim + 69 Mimari +
  885/887 Entegrasyon (2 Npgsql conn-timeout flake, izole 2/2 yesil);
  CI 6/6.
- Siradaki: TBP-134 kurye mobile teslimat akisi (Figma R0.3 defer
  kontrolu + TeslimEt orchestration).

WORK_DONE TBP-134 (2026-12-19, PR #99, squash 6924fff)
- Delivery: teslimat_denemesi aggregate + sema — kapali kume
  Acik->Yolda->TeslimEdildi|Basarisiz|IptalEdildi; ux partial index
  teslimat basina tek Acik|Yolda deneme; kilit/gecis trigger'lari.
- ITeslimatSozlesmesi.YolaCikAsync: teslimat Yuklendi->Yolda + deneme
  Acik->Yolda ayni tx; replay no-op; DENEME_YOK kararli ret.
- DispatchServisi.GorevYolaCikAsync: tek-tx — gorev FOR UPDATE
  (Atandi) -> teslimat+deneme Yolda -> siparis FOR UPDATE + Yolda,
  ayni commit (sozlesme 2.2-2.3).
- Mobil (tup_mobile): Figma 32:37/32:92/70:526 kurye akisi — gorev
  listesi + ozet + filtre, teslimat detay (FULL/EMPTY sayac, Alinan
  EMPTY stepper 0..beklenen, not), basarisiz (neden kapali kume,
  'Arac stoku degismez' uyarisi, kuyruk toggle). KuryeAkisModeli
  domain guard'larini UI'da yansitir; retry yeni denemeNo ile.
- Kapsam disi (defer): kurye HTTP yuzeyi openapi'da yok — mobil akis
  model uzerinden calisir; TeslimEt -> TBP-135, DenemeTekrarla -> TBP-137.
- Testler: 24 birim + 19 entegrasyon + 9 mobil widget; tam suit
  406+69+893/895 (2 Npgsql flake, izole yesil); CI 6/6.
- Codex: tur-1 1xP2 (kapali deneme yeniden aciliyordu -> denemeNo
  modellemesi), tur-2 temiz. pubspec.lock yerel-SDK gurultusu main
  surumune donduruldu (CI enforce-lockfile).
- Siradaki: TBP-135 teslimat tamamlama TeslimEt tek-tx orkestrasyon
  (sozlesme 2.4 adim 1-3,5-6: Inventory + emanet + tahsilat
  tahsilat:{deliveryId} + TeslimSonucuBildir).

WORK_DONE TBP-135 (2026-12-19, PR #100, squash d4780be)
- DispatchServisi.GorevTeslimEtAsync: sozlesme 2.4 tek-tx — gorev
  FOR UPDATE (Atandi, Tamamlandi->replay) -> siparis FOR UPDATE
  (Yolda) -> her kalem AractanMusteriyeTeslim + alinan bos icin
  MusteridenBosAlim ('teslim:{teslimatId}:{sira}' / 'teslim-bos:...')
  -> IMusteriEmanetSozlesmesi (kalem depozito sarti) -> teslimat +
  deneme TeslimEdildi + kanit -> siparis TeslimEdildi + gorev
  Tamamlandi, ayni commit; hata'da tam rollback.
- teslimat_denemesi.alinan_bos_adet + ck_deneme_alinan_bos; kilit
  fonksiyonu: kanit yalniz TeslimEdildi denemeye yazilir.
- ITeslimatSozlesmesi += TeslimEtAsync + TeslimatGetirByGorevAsync.
- Girdi sozlesmesi: kume bire-bir eslesme (eksik/fazla/cift ->
  SIPARIS_KALEM), alinanBos 0..miktar, depozito>=0, kalemsiz siparis
  savunma ret'i.
- Kapsam disi (defer): tahsilat adimi -> TBP-136; kismi-teslimat
  (kalem-basi teslim adedi) sozlesme degisikligi gerektirir — §2.4
  tam-adet semantigi; BasarisizBildir/DenemeTekrarla -> TBP-137.
- Testler: 4 deneme birim + 10 entegrasyon (tek-tx, replay, rollback,
  trigger kanit); tam suit 412+69+900/902 (2 Npgsql flake, izole yesil).
- Codex: 5 tur — P1x4 + P2x1 duzeltildi (fazla/cift kalem girdisi,
  negatif depozito on-ret, kismi-teslim notu, kalemsiz guard); tur-5
  temiz. CI 6/6.
- Siradaki: TBP-136 teslimatta tahsilat (tahsilat:{deliveryId}
  turetilmis anahtar, Accounting command conn+tx).

WORK_DONE TBP-136 (2026-12-19, PR #101, squash bea1e87)
- GorevTeslimEtAsync icine sozlesme 2.4 adim 4: siparis tahmini_toplam
  pozitifse teslim tx'inin icinde cari posting — BRUT Borc (genel
  toplam) + kurye tahsilat satirlari ayri Alacak (INV-FIN-001 brut
  ayrim); sifir-toplamli sipariste posting yok.
- Yeni ITeslimatTahsilatSozlesmesi (Accounting): TeslimatTahsilatYazAsync
  cagiranin conn+tx'ine katilir; anahtar kalibi
  'tahsilat:{teslimatId}:borc' / ':{sira}' — replay ikinci etki uretmez.
- Satis ile ayni advisory-lock namespace'i (20261214, hashtext
  musteriId) — ayni musterinin posting'leri serilestirilir (INV-FIN-003).
- Kredi limit kontrolu ayni tx'te; kredi_limit_asimi_yonetici_onayi_
  zorunlu Tenant Operations ayarindan okunur, ayar yoksa fail-closed;
  asimda KREDI_LIMIT_ASIMI ile tam rollback.
- GorevTeslimEtAsync imzasi tahsilatlar parametresiyle genisletildi;
  siparis FOR UPDATE sorgusu belge_no + tahmini_toplam da okur.
- Testler: 5 yeni entegrasyon (borc+alacak kaniti, tam cari, replay,
  limit asimi full rollback, tahsilat>toplam ret); odakli 33+13;
  tam suit 412+69+907/909 (2 Npgsql/tenancy flake, izole yesil).
- Codex: 1 tur, bulgu yok. CI 6/6.
- Siradaki: TBP-137 basarisiz teslimat nedenleri + DenemeTekrarla
  (retry/cancellation).
WORK_DONE TBP-137 (2026-12-19, PR #102, squash c2ec448)
- BasarisizBildir: yalniz aktif (Yolda) denemeyi Basarisiz + neden_kodu
  yapar — teslimat Yolda'da kalir, siparis/gorev etkilenmez, stok
  hareketi yok (sozlesme 2.3). BasarisizlikNedeni kapali kumesi:
  MUSTERI_YOK, ADRES_HATALI, ODEME_REDDI, DIGER.
- ck_deneme_neden + deneme_kilit_engelle genisletildi: neden yalniz
  Basarisiz denemeye yazilir, Basarisiz deneme neden kodsuz olamaz
  (kanit guard'i emsali).
- DenemeTekrarla: teslimat Yolda + aktif deneme yoksa ayni teslimat
  altinda yeni deneme Acik (sira+1); Basarisiz deneme terminal kalir
  (SOT-DEL-002 tek-actif-deneme index'i korunur).
- GorevTeslimatiKapatAsync: tek tx'te teslimat + siparis + gorev
  Basarisiz (TeslimSonucuBildir(Basarisiz)); aktif deneme varken
  DENEME_AKTIF reddi.
- SiparisIptalAsync: Olusturuldu/Atandi'dan — gorev Iptal + acik deneme
  IptalEdildi + siparis Iptal ayni commit'te (sozlesme 3 iptal agaci).
- GorevIptalAsync: gorev Iptal; deneme KORUNUR — yeniden-dispatch'te
  TeslimatiBaslat replay'i teslimat gorev_id'sini yeni goreve
  GoreveYenidenBagla ile baglar (gorev_id trigger kayit-alani
  korumasindan cikarildi, terminal guard korunur).
- Yeniden-dispatch bosluklari kapandi: GorevOlustur Atandi siparise de
  acilabilir; GorevAta Atandi replay'i no-op; yoldaki teslimatli gorev
  iptali reddedilir (DENEME_AKTIF).
- Testler: 9 birim + 12 entegrasyon (neden kumesi, zincir-tamamlayan
  retry, tek-commit iptal agaci, yeniden-dispatch uctan uca, trigger
  cift katman); odakli 48+25; tam suit 423+69+923/924 (1 Tenancy flake,
  izole yesil).
- Codex: 1 tur — 1xP1 (terminal teslimat + yeni gorev rebind throw'u);
  mevcut kod yollarinda erisilemez (terminal teslimat ancak terminal
  siparisle var olur, GorevOlustur erken reddeder). Guard invariant
  ihlalini gorunur kilmasi icin korunur; PR notunda belgelendi.
- CI 6/6.
- Kapsam disi (defer): yoldaki teslimatin yeniden-dispatch'i — deneme
  iptal + yeni gorev + YolaCik zinciri sozlesmede kapali degil, karar
  gerektirir.
- Siradaki: TBP-138 vehicle return ve reconciliation (sozlesme 2.5
  IadeKapat + AractanDepoya toplu kapanis).
WORK_DONE TBP-138 (2026-12-19, PR #103, squash da94815)
- GorevIadeKapatAsync (sozlesme 2.5 IadeKapat): tek tx'te gorev FOR
  UPDATE (terminal + iade kapansiz) -> iade sayim tutanagi (pre-return
  snapshot) -> AractanDepoya hareketleri (iade:{gorevId}:{sira}) ->
  teslimat + gorev iade_kapanis_zamani.
- iade_kapanis_zamani write-once kolon hem teslimat (Delivery) hem
  teslimat_gorev (Orders) tablosunda; teslimat_kilit_engelle /
  gorev_kilit_engelle trigger'lari yeniden kuruldu — terminal kayitta
  yalniz iade_kapanis_zamani NULL->deger yazimi serbest.
- ITeslimatSozlesmesi.IadeKapatAsync: goreve bagli teslimat varsa
  IadeyiKapat — write-once, replay no-op (SOT-DEL-002: kurye
  reconciliation Delivery sahipliginde, Orders orkestre eder).
- Yeni IStokSayimSozlesmesi + StokSayimSozlesmeUyarlayici: sayilan !=
  sistem ise arac lokasyonunda Acik StokSayim tutanagi acar; fark
  duzeltme hareketleri (SayimFarkDuzeltme) mevcut onay->uygula akisina
  aittir — IadeKapat duzeltme yazmaz (SOT-INV-004).
- Sifir sayilan kalem: tutanakta reconcile farki olarak kalir, fiziksel
  hareket yazilmaz (0 miktar hareket defterince reddedilir).
- Yetersiz arac stogu (sayilan > arac bakiyesi): ck_bakiye_miktar ihlali
  kararli IADE_STOK hatasina maplenir; tx tamamen geri alinir.
- Testler: 9 birim (gorev+teslimat IadeyiKapat: terminal-gerekir,
  write-once, replay, zaman kisiti) + 9 entegrasyon (tek-tx, replay
  no-op, sayim farki tutanagi, sifir-sayilan, IADE_STOK, non-terminal
  ret). Odakli 70/70; tam suit 432+69+933/934 (1 bilinen
  TenantBaglantiPocTests flake — izole 2/2 yesil).
- Codex: 1xP2 (sifir-miktar kalem hareketi tx'i reddeder — fix + test);
  tur-2 temiz.
- CI 6/6.
- Siradaki: TBP-139 Delivery GS test paketi (duplicate/assignment-race/
  vehicle-stock oracle'lari), sonra TBP-140 P10-GATE.
WORK_DONE TBP-139 (2026-12-19, PR #104, squash 302ee00)
- docs/mimari/Siparis-Teslimat-Golden-Senaryolari.md — TBP-127
  formatinda 5 Golden Scenario: GS-01 kanonik teslimat turu (gorev ->
  atama -> yukle -> yola cik -> teslim+tahsilat -> iade kapanis), GS-02
  duplicate/replay matrisi (11 adim), GS-03 gorev/atama yarislari,
  GS-04 vehicle-stock concurrency, GS-05 retry+iade kapanis yarislari.
- 5 yeni gercek-paralel test (GS standardi 9.3):
  GorevOlusturAsync_EszamanliIkiCagri_TekAktifGorevReplay
  (ux_gorev_siparis_aktif kaybedeni kazanani replay eder);
  GorevTeslimEtAsync_EszamanliIkiCagri_TekKazanan (Tamamlandi bariyeri
  replay — sozlesme 4; hareket+cari cardinality 1);
  GorevDenemeTekrarlaAsync_EszamanliIkiCagri_TekYeniDeneme (kaybeden
  DENEME_AKTIF, tek aktif deneme);
  GorevIadeKapatAsync_EszamanliIkiCagri_TekKapanis (write-once replay);
  TeslimEtVePosSatis_EszamanliSonStokYarisi_TekKazanan (ayni arac
  lokasyonunda teslimat vs POS satis — ck_bakiye_miktar tek kazanan,
  kaybeden sifir iz).
- Fixture: TumAdimlar += SalesMigrationAdimlari (POS bacagi icin satis
  semasi); OperasyonAyarlariTanimlaAsync seed (fail-closed politika
  okumasi); sema-sayisi assert'i 31->35 (yorum guncellendi).
- Davranis notu: TeslimEt eszamanli kaybedeni GOREV_DURUM degil
  sahip-ozet replay'i dondurur — sozlesme 4 ile uyumlu; GS-04b
  oracle bu davranisa gore yazildi.
- Testler: 30/30 eszamanli filtreli; tam suit 432+69+931/939 (8 bilinen
  Npgsql havuz flake'i — izole 8/8 yesil).
- Codex: bulgu yok (test-only patch).
- CI 6/6.
- Siradaki: TBP-140 P10-GATE — siparis/teslimat/filo dikey dilimi
  dogrulamasi (sozlesme 5 kriterleri).

## QUESTION — P10-GATE insan onayi (TBP-140 / TBP-129 epic)

P10 Siparis, Teslimat ve Filo dikey dilimi tamamlandi. Onay istenen
kapsam:

- **SOT sozlesmesi**: `docs/mimari/Siparis-Teslimat-Filo-Sahiplik-ve-
  Durum-Sozlesmesi.md` (TBP-130, PR #95) — SOT-ORD-001/002,
  SOT-DEL-001/002, SOT-FLT-001/002; kapali durum kumeleri, tek-tx
  sinirlari, idempotency anahtar sozlugu, TBP-131..139 dogrulama
  eslemesi ve defer tablosu.
- **Orders**: `Siparis` aggregate — kapali kume Olusturuldu->Atandi->
  Yolda->(TeslimEdildi|Basarisiz|Iptal); `ORD-*` belge no, kalem+fiyat/
  lokasyon snapshot, intent-key replay/conflict (PR #96);
  `TeslimatGorevi` + dispatch kuyrugu — siparis/kurye/arac basina tek
  aktif gorev partial unique, GorevAta tek-tx atomic claim +
  FILO_UYGUNSUZ, Atandi replay no-op, gorev iptali denemeyi korur ve
  yeniden-dispatch GoreveYenidenBagla ile baglar (PR #97, #102).
- **Delivery**: `Teslimat` + `TeslimatDenemesi` aggregate'leri —
  Planlandi->Yuklendi->Yolda->(TeslimEdildi|Basarisiz), deneme
  Acik->Yolda->(TeslimEdildi|Basarisiz|IptalEdildi), teslimat basina
  tek aktif deneme; Yukle/Bosalt/YolaCik/TeslimEt/BasarisizBildir/
  DenemeTekrarla/TeslimatiKapat/IadeKapat adimlarinin hepsi tek-tx,
  turetilmis idempotency anahtarlari ve durum-bariyeri replay'iyle
  (PR #98, #99, #100, #102, #103).
- **Fleet**: `Arac` aggregate + IAracUygunlukSozlesmesi (aktif arac +
  kapasite + kurye sube atamasi, salt-okur) (PR #97).
- **Teslimat finansi**: TeslimEt ayni tx'te AractanMusteriyeTeslim +
  MusteridenBosAlim + emanet (alinan_bos_adet kaniti trigger-korumali)
  + tahsilat:{teslimatId} brut Borc/Alacak cari posting + kredi limiti
  fail-closed + TeslimSonucuBildir (PR #100, #101).
- **Iade/reconciliation**: IadeKapat iade_kapanis_zamani write-once +
  sayim farki varsa Acik StokSayim tutanagi; fark duzeltmesi mevcut
  sayim onay->uygula akisina ait (SOT-INV-004) (PR #103).
- **Mobil**: kurye akisi tup_mobile'da — gorev listesi, teslimat detay,
  basarisiz neden ekrani (Figma 32:37/32:92/70:526 dogrulamali) (PR
  #99).
- **Oracle paketi**: GS-TBP-139-01..05 normatif senaryolari
  (docs/mimari/Siparis-Teslimat-Golden-Senaryolari.md) + 5 gercek-
  paralel yaris testi — atama, gorev-acma, TeslimEt, DenemeTekrarla,
  IadeKapat ve teslimat-vs-POS son-stok yarisi (PR #104).
- **Defer'ler** (sozlesme 5'te kayitli): kurye HTTP yuzeyi, kismi
  teslimat adedi, rota optimizasyonu, GPS takip, offline komut zarfi,
  e-Fatura, TES-* belge no, kurye komisyonu, Basarisiz siparis
  reaktivasyonu, depozito iade/mahsup kapanisi.
- **Kanit**: 10 PR (#95-104), her birinde CI 6/6 + codex review;
  son tam suit 432 Birim + 69 Mimari + 934 Entegrasyon (bilinen
  Npgsql havuz flake'leri izole yesil).

Soru: P10-GATE onaylaniyor mu? Onayla P11 (Kasa, Tahsilat ve Gun Sonu)
acilir.

WORK_DONE TBP-140 (2026-12-19, insan onayi)
- P10-GATE politika 5.2'nin 6 kriteri saglandi: 10/10 is Done
  (PR #95-104), cikis kaniti SOT sozlesmesi + GS-TBP-139-01..05 +
  per-ticket acceptance testleri, acik karar yok, risk kapilari
  gecmis (her PR CI 6/6 + codex), kanit kayitli, cycle/bypass yok.
- Defer kayitlari sozlesme 5'te belgeli olarak ileri tasindi.
- Kayit: review.md ACCEPTED(insan onayi); todo.md P10 DONE / P11 acik.

WORK_DONE TBP-142 (2026-12-19, PR #105, squash 6423207)
- docs/mimari/Kasa-Tahsilat-Gider-GunSonu-Sahiplik-ve-Durum-Sozlesmesi.md —
  P11 normatif sozlesmesi (TBP-130 sablonu). SOT-ACC-002 rafine: kasa+vardiya
  (tek acik vardiya claim), kasa_hareket append-only ledger (yon+kapali
  KasaHareketTuru), musteri tahsilati (cari Alacak + kasa Giris + TAH-*
  ayni tx), operasyonel gider (kapali GiderTuru + yetki), gun sonu
  (unique kasa+gun claim, beklenen turetimi SayimFarki haric, sayim
  write-once, fark onayi ayrı yetki, gun kilidi FOR UPDATE trigger).
- Codex tur-1: 3xP1+5xP2 duzeltildi (fark satiri kilit sirasi, SayimFarki
  beklenen haric, is_gunu server-turetimi + FOR UPDATE yaris kurali,
  SayimYaz write-once/conflict, KasaAcis intent-key, Cari tahsilat
  TAHSILAT_TUR ret, TAH/DUZ belge bicimi {onek}-{yyyy}-{sira6}).
  Tur-2: 1 Orta (kapali-gun SayimYaz: ayni sayim replay, farkli GUN_KAPALI)
  duzeltildi; baska bulgu yok.
- CI 6/6. Doc-only — test kosulmadi.
- Sıradaki: TBP-143 kasa/vardiya acilis modeli (sozlesme §2.1-2.2).

WORK_DONE TBP-143 (2026-12-19, PR #106, squash c385497)
- SOT-ACC-002 §2.1-2.2: kasa + vardiya + kasa_hareket (append-only ledger)
  domain, migration (KasaSurumu 20261219160000) ve contract uyarlayicisi.
- KasaServisi: KasaTanimla (ux_kasa_sube_ad → KASA_AD_TEKRAR), KasaAcis
  (tek-tx: kasa FOR UPDATE → vardiya insert → AcilisDevir devir>0 ise,
  'kasa-acis:{id}' turetilmis anahtar; intent-key replay/conflict),
  VardiyaKapat (FOR UPDATE + beklenen = SUM(Giris−Cikis) SayimFarki haric,
  negatif legal; Kapali replay), AktifVardiyaGetir, KasaGetir.
- IKasaHareketSozlesmesi + uyarlayici (owner-call, cagiranin conn+tx):
  SatisTahsilat/MusteriTahsilat/GiderOdeme/Manuel/SayimFarki/TersKayit/
  Listele. vardiyasiz yazim istisnasi yalniz SatisTahsilat (§2.1).
  Savepoint'li unique-recovery (25P02 onlemi); replay karsilastirmasinda
  tum payload + is_gunu + acanKullaniciId. AcilisDevir/SayimFarki tersi
  reddedilir (TERS_KAYIT). Serilestirme: kasa/vardiya/orijinal FOR UPDATE.
- Trigger'lar: vardiya kilit (yalniz Acik→Kapali; Kapali immutable),
  kasa_hareket append-only; self-FK fk_kasahareket_ters ALTER sonrasi.
- Codex 8 tur: tur-2 savepoint+negatif-beklenen; tur-3 ters vardiya kilidi;
  tur-4 ChangeTracker.Clear (2 P1 sözlesmeyle uyumlu korundu: kaybeden
  intent-key VARDIYA_ACIK kararlidir — ret kayit uretmez; recovery sorgusu
  yalniz commitli satir gorur); tur-5 ayni-anahtar eszamanli replay;
  tur-6 null-vardiya+replay karsilastirmasi; tur-7 is_gunu+rezerv-tur
  ters ret; tur-8 temiz.
- Test: 22 birim + 38 entegrasyon yesil; tam suit 432 birim + 69 mimari +
  943/954 (11 bilinen flake — izole 11/11 yesil). CI 6/6.
- Siradaki: TBP-144 musteri tahsilati (sozlesme §2.3, TAH-* makbuz).

WORK_DONE TBP-144 (2026-12-20, PR #107, squash bd16499)
- IMusteriTahsilatSozlesmesi (Accounting.Sozlesmeler, owner-call conn+tx):
  TahsilatYazAsync / TahsilatTersYazAsync / TahsilatListeleAsync +
  TahsilatSonucu(Id, BelgeNo) / TahsilatSatiri kayit tipleri (string tur/durum
  — Sozlesmeler projesi Domain referansi tasimaz).
- Domain: Tahsilat (Olustur/IptalEt; TAHSILAT_TUR Cari ret, TAHSILAT_TUTAR
  pozitif, belge<=32/anahtar<=64), TahsilatDurumu Tamamlandi->IptalEdildi,
  TahsilatOdemeTuru (Nakit/Kart/Banka/Cari — Cari §2.3 mahsup defer).
- Migration TahsilatSurumu (20261225100000_TahsilatSema): tup.tahsilat +
  ux_tahsilat_idempotency + kilit trigger (yalniz Tamamlandi->IptalEdildi;
  IptalEdildi immutable; delete/alan-update P0001).
- IBelgeNumaraSozlesmesi.SonrakiTahsilatNumarasiAsync (BelgeTuru.Tahsilat,
  TAH-{yil}-{sira:D6}); BelgeNumaraSozlesmeUyarlayici TenantOperations'ta
  genisletildi.
- Uyarlayici yazim sirasi: intent-key tekil okuma (replay tum icerik
  karsilastirmali; farkli icerik IDEMPOTENCY_CONFLICT) → musteri advisory
  lock (20261214 — satis/teslimat ile ayni namespace) → acik vardiya
  cozumleme (VARDIYA_YOK) → TAH-* belge no → tahsilat insert (savepoint
  claim; eszamanli kaybeden kazananin commitli makbuzunu replay eder)
  → cari Alacak 'tahsilat:{id}' → kasa MusteriTahsilat Giris
  'tahsilat:{id}:kasa' (KasaHareket uyarlayicisina delege).
- Ters akis: makbuz FOR UPDATE → IptalEdildi replay no-op → advisory lock
  → cari ters 'tahsilat:{id}:ters' (TersKayitOlustur Borc'a cevirir) →
  kasa TersKayitYazAsync 'tahsilat-ters:{id}' (kapali vardiyada
  VARDIYA_DURUM) → IptalEt — hepsi ayni tx.
- Test: 7 birim + 10 entegrasyon yeni; odakli 48/48 entegrasyon + 64/64
  birim. Tam suit 461 birim + 69 mimari + 965/971 (6 bilinen Npgsql flake —
  izole 30/30 yesil). Codex review temiz. CI 6/6.
- Siradaki: TBP-145 gider modeli (sozlesme §2.4, IGiderSozlesmesi).

## WORK_DONE — TBP-145 operasyonel gider modeli (PR #108, squash bc5b5be)

- `Gider` aggregate + kapali `GiderTuru` (Personel/Yakit/Bakim/Kira/
  VergiResmi/Nakliye/Diger); 'Diger' turu aciklama zorunlu — domain
  guard + ck_gider_aciklama cift katman; belge no uretilmez (§5 defer).
- `tup.gider` (GiderSurumu 20261226080000): ux_gider_idempotency +
  tek yonlu Kaydedildi -> IptalEdildi kilit trigger'i.
- `IGiderSozlesmesi` (GiderSozlesmeUyarlayici): owner-call conn+tx —
  intent-key replay + savepoint unique claim; operasyon ayarlari
  fail-closed yetki kapisi (satir yoksa GIDER_YETKI); acik vardiya
  zorunlu (VARDIYA_YOK); kasa GiderOdemesi 'gider:{id}:kasa' ayni tx
  (INV-FIN-003); ters 'gider-ters:{id}' + IptalEt tek tx (INV-FIN-002).
- Codex 2 tur: P2 Enum.TryParse sayisal-string bypass -> Enum.IsDefined
  + sayisal ret testi; tur-2 temiz.
- Test: 10 birim + 7 entegrasyon yeni; odakli 56/56. Tam suit
  471 birim + 69 mimari + 971/979 (8 bilinen Npgsql flake — izole
  26/26 yesil). CI 6/6.
- Siradaki: insan bulgusuyla kasa kurali duzeltmesi (beklenen fiziksel
  nakit ayrimi + acilis devri cift-sayim) ardindan TBP-146 beklenen kasa
  mutabakati.

## WORK_DONE — kasa beklenen-tutar kurali duzeltmesi (PR #109, squash b6a3f06; TBP-146/147 on-hazirlik)

- Insan bulgusu (spec+kod inceleme, canli degil): VardiyaKapat beklenen'i
  tum Giris-Cikis uzerinden hesaplayip kart/banka tahsilati fiziksel
  kasaya katiyor; spec §2.6 formulu acilis devrini ayri terimle cift
  sayiyordu.
- `kasa_hareket.odeme_turu` (nullable, KasaOdemeTuruSurumu
  20261226120000): SatisTahsilat/MusteriTahsilat ve tersleri
  Nakit/Kart/Banka tasir; diger turler NULL (fiziksel akis).
  ck_kasahareket_odeme kapali kume; geriye donuk doldurma tahsilat
  makbuzu + satis_odeme (to_regclass guard — modul sirasindan bagimsiz)
  + ters satirlar orijinalden kopya. Tum statement'lar idempotent.
- Beklenen fiziksel kasa: `turu <> 'SayimFarki' AND (odeme_turu IS NULL
  OR odeme_turu = 'Nakit')` — KasaServisi.VardiyaKapat + spec §2.6.
  AcilisDevir zaten Giris satiri; ayri terim kaldirildi.
- IKasaHareketSozlesmesi: Satis/Musteri yazimi odemeTuru alir;
  TersKayitOlustur odeme_turu kopyalar; replay karsilastirmasi
  odeme_turu'yu da icerir (IDEMPOTENCY_CONFLICT). NakitEtkili domain
  bayragi.
- Kabul senaryosu (spec §2.6 + entegrasyon testi): 100 acilis + 30
  nakit - 20 gider = 110 beklenen; 70 kart + 50 banka ayri kirilim;
  sayim 110 -> fark 0.
- Codex 2 tur: P1 SatisTahsilat backfill eklendi (to_regclass guard);
  tur-2 bulgusu yanlis pozitif (tahsilat.odeme_turu mevcut — migration
  testi gercek Postgres'te kanitli).
- Test: 4 birim + 3 entegrasyon yeni; odakli 28/28 birim + 60/60
  entegrasyon. Tam suit 477 birim + 69 mimari + 977/982 (5 bilinen
  Npgsql flake — izole 5/5 yesil). CI 6/6.
- Siradaki: TBP-146 beklenen kasa mutabakati (duzeltilmis beklenen
  kurali uzerine gun sonu akisi).

## WORK_DONE — TBP-146 beklenen kasa mutabakati (PR #110, squash fec6244)

- Sozlesme §2.5 + §6: satis->kasa koprusu + BeklenenKasa read-model.
- IKasaHareketSozlesmesi +KasaBaglamCozAsync(isletmeId, kasaId, subeId):
  kasa FOR UPDATE, KASA_YOK / KASA_UYGUNSUZ (pasif|sube-uyumsuz); acik
  vardiya id'si doner, vardiya yoksa null — §2.5 vardiya-opsiyonel
  istisnasi, satis bloklanmaz. +TersKayitAnahtarlaYazAsync: orijinal
  idempotency anahtariyla ters (Sales kasa_hareket id bilmez); orijinal
  yoksa null.
- SatisServisi: ctor += IKasaHareketSozlesmesi; Tamamla/TaslagiTamamla
  kasaId+subeId alir. Orkestrasyonda Cari-disi her satis_odeme icin
  SatisTahsilat kopru satiri ayni tx'te 'kasa-satis:{satisId}:{sira}'
  anahtariyla; iptal/ters yolunda 'kasa-satis-ters:{id}:{sira}' ile
  terslenir — replay ikinci etki uretmez. Cari-disi odeme varsa kasa
  context'i zorunlu (SATIS_KASA), tamamen Cari satista opsiyonel.
- IGunSonuSozlesmesi (yeni) + GunSonuSozlesmeUyarlayici:
  BeklenenKasaAsync(isletmeId, kasaId, isGunu) -> BeklenenNakit +
  KartToplami + BankaToplami; defterden turetilir (odeme_turu IS NULL
  OR 'Nakit', SayimFarki haric — PR #109'un duzeltilmis filtresi).
- API: SatisTamamlamaIstegi/SatisTaslakTamamlamaIstegi'ne kasaId+subeId;
  Cari-disi odeme + eksik context 400 VALIDATION_FAILED, servis katmani
  SATIS_KASA 422; uretilen admin-web + flutter istemcileri yeniden
  uretilip commitlendi (deterministik kapi).
- Codex 2 tur: P1 kasaId/subeId istek ozeti kimligine eklendi (farkli
  kasa baglamiyla retry sessiz replay degil SATIS_IDEMPOTENCY_CONFLICT
  + regresyon testi); P2 400-vs-422 katman ayrimi korundu (request
  validation vs domain ret konvansiyonu). ChangeTracker.Clear()
  orkestrasyon catch'lerinde (TBP-143 tur-4 dersi).
- Test: Satis+Accounting 117/117, API+Teslimat 76/76, son haliyle
  odakli 194/194. Tam suit 477 birim + 69 mimari + 978/996 (18 bilinen
  Npgsql timeout flake — izole 18/18 yesil). CI 6/6.
- Siradaki: TBP-147 gun sonu akisi (sayim farki + vardiya kapanis
  mutabakati, BeklenenKasa uzerine).

## WORK_DONE — Flutter SDK 3.41.6 -> 3.50.1 (Dart 3.14) yukseltmesi (PR #111, squash 4a95dc7)

TBP-146'nin uretilen-istemci determinizm kapisi yerelde dusmustu: yerel SDK
3.50.1, repo pin'i 3.41.6 ve --enforce-lockfile SDK kisitini bozuyordu.
Karar: geriye pinli SDK kurmak yerine repo one yukseltildi.

- .github/workflows/quality.yml flutter pin'i 3.41.6 -> 3.50.1; CLAUDE.md
  teknoloji tablosu guncellendi; flutter/pubspec.lock yeniden cozuldu
  (Dart kisiti ^3.11.4 zaten 3.14'u karsiliyor, pubspec degismedi).
- Kirik degisiklik: material.dart deprecated -> package:material_ui
  ^1.14.0 (4 pubspec), 14 dosyada import degisimi. ink_sparkle.frag
  shader'i test/build bundle'i icin kok flutter/pubspec.yaml ve iki app
  pubspec'ine deklare edildi.
- Android toolchain: Gradle 8.14 -> 9.5.0, AGP 8.11.1 -> 9.3.1, Kotlin
  2.2.20 -> 2.4.20 (3.50.1 sablon degerleri; min Gradle 9.3.1 sarti).
  kotlinOptions -> kotlin { compilerOptions } DSL'i; migrator flag'leri
  (builtInKotlin=false/newDsl=false) korundu.
- Uretilen flutter istemcisi 3.50.1 altinda sifir diff — kod degisimi yok.
- Kapilar: dart format temiz, flutter analyze temiz, tup_api/tup_auth/
  tup_mobile/tup_desktop testleri yesil; yerel flutter build apk --debug
  basarili; CI 6/6 (Flutter job 5m34s ilk 3.50.1 kosusunda gecti).
- Not: yerel makinede PATH SDK'si artik repo pin'iyle ayni (3.50.1);
  C:\Flutter\flutter-3.41.6 pin'li kopya artik gerekli degil.

## WORK_DONE — TBP-147 gun sonu akisi (2026-12-20)

- PR: #112 (squash `b18b7fb`), branch `feature/tbp-147-gun-sonu-sayim-fark-onay`, worktree `.worktrees/tbp-147` temizlendi.
- Kapsam (sozlesme §2.6/§2.7): `GunSonu` aggregate (Acik→FarkOnayiBekliyor→Kapali),
  `IGunSonuSozlesmesi` SayimYaz/GunKapat/FarkOnayla + GunSonuSonucu
  (kart/banka ayri kirilim), `GunSonuSozlesmeUyarlayici` (unique claim +
  FOR UPDATE kilit sirasi + fail-closed `gun_sonu_fark_onayi_zorunlu`),
  `GunSonuSurumu` migration (`tup.gun_sonu` + isletme-scoped
  `ux_gunsonu_kasa_gun` + `gunsonu_kilit_engelle` trigger).
- Codex turleri: tur-1 P2 (kapanan gunle ilgisiz acik vardiya kapanabilir
  → `acilis_zamani` Istanbul-tarihi gun kisiti eklendi + regresyon testi);
  tur-2 P1 (unique index isletme_id kapsamli yapildi); tur-3 P1
  (write metodlarinda islem zorunlulugu — ThrowIfNull); tur-4 temiz.
- Kapilar: 6 birim + 75/75 Accounting entegrasyon; tam suit 483+69+990/1007
  (17 bilinen Npgsql timeout flake — izole yesil); format temiz; CI 6/6.
- Siradaki: TBP-148 kapali donem kilidi (§2.6 adim 4 GUN_KAPALI
  DB trigger'i) ve §3 correction policy.

## WORK_DONE — TBP-148 kapali donem kilidi + duzeltme kaydi (2026-12-20)

- PR: #113 (squash `c474cee`), branch `feature/tbp-148-kapali-donem-kilidi`, worktree `.worktrees/tbp-148` temizlendi.
- Kapsam (sozlesme §2.6 adim 4 + §3): `KapaliDonemKilidiSurumu` migration —
  `kasa_hareket` ve `vardiya` INSERT trigger'lari `(isletme, kasa, is_gunu)`
  `gun_sonu` satirini FOR UPDATE kilitler; `Kapali` → `GUN_KAPALI`. Vardiya
  gunu = `acilis_zamani` Istanbul tarihi (IsGunuTuret ile ayni dilim).
  `IKasaHareketSozlesmesi.DuzeltmeKaydiYazAsync` — ters kaydi **acik gune** +
  kasanin acik vardiyasina (yoksa NULL) yazar; orijinal degismez,
  `belge_no`=DUZ-* (`SonrakiDuzeltmeNumarasiAsync`, BelgeTuru.Duzeltme).
  Kapali gunu yeniden acma yok — §5 defer.
- Codex turleri: tur-1 P1 (farkli anahtar+icerikle ikinci duzeltme sessizce
  basarili sayiliyordu → `DuzeltmeUyumluMu` belge/aciklama/gun karsilastirmasi
  + regresyon testleri); tur-2 P2 (by-key replay'de `Aciklama` eksikti);
  tur-3 temiz.
- Ic hatalar: yaris testi tek tx'teydi — FOR UPDATE commit'siz satiri
  goremez; sayim ayri commit'e tasindi. GiderSahnesi devir=0 → AcilisDevir
  senaryosu devirli ikinci kasaya alindi.
- Kapilar: 81/81 odakli Accounting entegrasyon; tam suit 989/1013 (24
  Npgsql connect-timeout flake — izole 24/24 yesil); format temiz; CI 6/6.
- Siradaki: TBP-149 cash/cari/day-close audit ve rapor projection.
## WORK_DONE — TBP-149 denetim izi + rapor projection (2026-12-20)

- PR: #114 (squash `f8acb47`), branch `feature/tbp-149-audit-rapor-projection`,
  worktree `.worktrees/tbp-149` temizlendi.
- Kapsam (sozlesme §2.8 yeni + §5 defer cozumu + §6): `RaporProjectionSurumu`
  (20261229080000) migration — `tup.denetim_iz` append-only audit hedefi
  (tenant DB — INV-TEN kalibi) 5 kaynak tabloda `denetim_iz_yaz()` ile;
  `tup.rapor_kasa_gun` ((isletme,kasa,gun): nakit/kart/banka/sayim_farki +
  gun_sonu snapshot) kasa_hareket INSERT + gun_sonu INSERT/UPDATE trigger'li;
  `tup.rapor_cari_bakiye` ((isletme,musteri): borc/alacak); TBP-115 kalibi
  deger-denetimli direct-write guard'lar (`pg_trigger_depth()=0`);
  deterministik rebuild fonksiyonlari; `tup.rapor_uyum` audit tablosu.
  Migration sonunda rebuild'ler her isletme icin kosar — tarihsel ledger
  backfill'i. `KasaCariRaporUyumlastirici` — SHARE ROW EXCLUSIVE kilit +
  bagimsiz ledger hesabi vs projection + rapor_uyum kaydi + onar=rebuild.
  event-contracts: CashMovementPosted/AccountMovementPosted/DayCloseCompleted
  registry+schema+example (metadata-only; runtime emission defer kaliyor).
- Codex turleri: tur-1 P1 x2 (rebuild iki-INSERT yapisi gun_sonu-only
  satirlari dusuruyordu → tek FULL OUTER JOIN union INSERT; `kaynak` tx
  oncesi dogrulanmiyordu → erken ArgumentException) + regresyon testi;
  tur-2 P2 (uyum timestamp drift'ini kaciriyordu → guncelleme/son_kayit
  zamani karsilastirmaya eklendi); tur-3 P1 (mevcut tenant'larda
  backfill yoktu → migration sonuna per-isletme rebuild cagrisi +
  kademeli-migration regresyon testi); tur-4 temiz.
- Ic hatalar: `denetim_iz.islem varchar(10)` < 'Guncellendi' → 16;
  LOCK TABLE/rebuild isimleri bind parametresine kaciyordu → literal SQL;
  defter sorgusu isletme_id secmiyordu; trigger'lar guncelleme_zamani'ni
  duz atamayla yaziyordu (rebuild determinizmiyle celiski) → GREATEST.
- Kapilar: 92/92 odakli Accounting suite; tam suit 998/1025 (27 Npgsql
  connect-timeout flake — izole 37/37 yesil); event-contracts npm test
  20/20; format temiz; CI 6/6.
- Siradaki: TBP-150 duplicate collection, concurrent close ve
  reconciliation testleri.
## WORK_DONE — TBP-150 GS test paketi (2026-12-20)

- PR: #115 (squash `625db50`), branch `feature/tbp-150-golden-senaryolar`,
  worktree `.worktrees/tbp-150` temizlendi.
- Kapsam: `docs/mimari/Kasa-GunSonu-Golden-Senaryolari.md` — §10 sablonuyla
  GS-TBP-150-01..05 (duplicate collection, concurrent close, kapanis
  yarisi + gun kilidi, sayim-onay durum bariyeri, reconciliation
  drift/onarim/backfill); spec §6 TBP-150 satiri belgeye baglandi.
  Yeni test `GunKapatAsync_EszamanliIkiKapanis_TekKazananDigeriReplay` —
  §4 bariyer 2 oracle'i: kaybeden tx kasa/gun_sonu kilidinde bekler,
  commit sonrasi Kapali kaydi replay eder.
- Oracle eslemesi: mevcut testler §4'un dort bariyerini zaten kapsiyordu;
  tek eksik eszamanli iki GunKapat'ti — eklendi. Reconciliation testleri
  KasaRaporUyumTests'te (TBP-149) mevcut.
- Codex: tek tur temiz (no actionable defect).
- Kapilar: GS kanit kosusu 23/23; odakli 93/93; tam suit 997/1026 (29
  Npgsql connect-timeout flake — izole 37/37 yesil); format temiz; CI 6/6.
- Siradaki: TBP-151 P11-GATE kasa/tahsilat/gun-sonu cekirdek dogrulamasi.
## QUESTION — P11-GATE insan onayi (TBP-151 / TBP-141 epic)

P11 Kasa, Tahsilat ve Gun Sonu dikey dilimi tamamlandi. Onay istenen
kapsam:

- **SOT sozlesmesi**: `docs/mimari/Kasa-Tahsilat-Gider-GunSonu-Sahiplik-
  ve-Durum-Sozlesmesi.md` (TBP-142, PR #105) — SOT-ACC-002: kasa+vardiya
  (tek acik vardiya claim), kasa_hareket append-only ledger, musteri
  tahsilati (cari Alacak + kasa Giris + TAH-* ayni tx), gider (kapali
  GiderTuru + yetki), gun sonu (unique kasa+gun claim, sayim write-once,
  fark onayi ayri yetki, FOR UPDATE gun kilidi), correction (DUZ-*),
  denetim_iz + rapor projection'lari, §4 concurrency bariyerleri.
- **Kasa/vardiya**: KasaTanimla, KasaAcis (tek acik vardiya partial
  unique + intent-key replay/conflict), AcilisDevir satiri, VardiyaKapat
  beklenen snapshot'i (PR #106).
- **Tahsilat**: musteri tahsilati tek-tx cari+kasa, TAH-* belge no,
  reversal (ters:{id} + ux tek-ters), intent-key replay/conflict (PR
  #107).
- **Gider**: kapali GiderTuru + IsletmeOperasyonAyarlari fail-closed
  yetki, gider+kasa cikisi tek-tx (PR #108).
- **Beklenen kasa**: SatisTahsilat kopru satirlari (kasa-satis:{id}:{s})
  + vardiyali/vardiyasiz beklenen turetimi; satis replay'i ikinci etki
  uretmez (PR #110 + beklenen-kasaya-kart/banka-kirilmamis duzeltme PR
  #109).
- **Gun sonu**: SayimYaz (unique kasa+gun claim, write-once,
  replay/conflict), fark=sayilan-beklenen, fark-onay politikasi
  fail-closed, FARK_ONAY_YETKI (onaylayan != sayimci), Acik->
  FarkOnayiBekliyor->Kapali tek yonlu + kilit trigger'i (PR #112).
- **Kapali donem**: GUN_KAPALI INSERT trigger'lari (kasa_hareket +
  vardiya, FOR UPDATE bekleme); correction ters acik gune DUZ-* belgeli
  (PR #113).
- **Audit/rapor**: denetim_iz append-only (tenant DB), rapor_kasa_gun +
  rapor_cari_bakiye trigger-beslemeli + deger-denetimli guard +
  deterministik rebuild + backfill, KasaCariRaporUyumlastirici drift
  tespit/onarim + rapor_uyum iz; 3 event contract'i (metadata-only,
  emission defer) (PR #114).
- **Oracle paketi**: GS-TBP-150-01..05 normatif senaryolari
  (docs/mimari/Kasa-GunSonu-Golden-Senaryolari.md) + concurrent close
  testi (PR #115).
- **Defer'ler** (sozlesme §5'te kayitli): kurye nakit zimmet, kart
  provizyon, coklu saat dilimi, kapali gun re-open, offline komutlar,
  gider belge no, event emission, cari mahsup, banka hesap ledger'i.
- **Kanit**: 11 PR (#105-115 + #109), her birinde CI 6/6 + codex
  review; son tam suit 483 Birim + 69 Mimari + ~1000 Entegrasyon
  (bilinen Npgsql havuz flake'leri izole yesil).

Soru: P11-GATE onaylaniyor mu? Onayla P12 (Offline, Senkronizasyon ve
Conflict Review) acilir.
WORK_DONE TBP-151 (2026-12-20, insan onayi)
- P11-GATE politika 5.2'nin 6 kriteri saglandi: 9/9 is Done (TBP-142..150,
  PR #105-115 + ara isler #109/#111), cikis kaniti SOT sozlesmesi +
  GS-TBP-150-01..05 + per-ticket acceptance testleri, acik karar yok,
  risk kapilari gecmis (her PR CI 6/6 + codex), kanit kayitli,
  cycle/bypass yok.
- Defer kayitlari sozlesme §5'te belgeli olarak ileri tasindi.
- Kayit: review.md ACCEPTED(insan onayi); todo.md P11 DONE / P12 acik.
- Siradaki: TBP-153 domain bazli offline yetenek ve conflict matrisi.

WORK_DONE TBP-153 (2026-12-20)
- Yeni P12 normatif sozlesmesi docs/mimari/Offline-Senkronizasyon-ve-Conflict-Sahiplik-Sozlesmesi.md
  (SOT-SYN-001 rafinesi): sahiplik modeli, envelope alan sozlugu (komutId/
  idempotencyKey/cihazSirasi/oncekiKomutId/zarfRevizyonu + kapali durum kumesi),
  domain bazli offline yetenek matrisi, conflict cozum matrisi, sira/gap-recovery,
  stale/refresh ve discard semantigi; §7 P12 ticket dogrulama matrisi.
- Pilot karari: satis-tamamla/teslim-et Pending-etkili acik (oncekiKomutId zinciri +
  BAGIMLI_REDDEDILDI cascade); Accounting/ters-satis/Inventory/Orders kapali —
  P11 §5 "offline komutlar" defer'i bu kararla kapanir.
- Codex 4 tur: fiyat uyumsuzlugu FIYAT_UYUMSUZ, kapali komut zarfa girmez, terminal
  zarf immutable/discard retry'den cikarir, ADR-010 Onerildi oldugundan lisans
  gate'i TBP-172'ye defer, sonIslenenSira/eksikSira gap-recovery + KAYIP_KOMUT.
- Kanit: PR #116 (squash 86e109b), CI 6/6, codex temiz; doc-only, test yok.
- Siradaki: TBP-154 Drift/SQLite local projection + metadata.

WORK_DONE TBP-154 (2026-12-20)
- flutter/packages/tup_database Drift/SQLite temeli: YerelProjeksiyonlar
  (anahtar pk, kaynak, veriJson, sonGuncelleme, kaynakRevizyon) +
  SyncDurum (pk {tenantId, cihazId}, sonIslenenSira, sonSyncZamani) —
  sozlesme §5/§6 metadata temeli; TupYerelVeritabani schemaVersion=1.
- CI'a paket-dizinli `dart test` adimi eklendi — `flutter test` sqlite3
  native-assets hook'unu calistirmiyor.
- Codex 3 tur: singleton SyncDurum -> CHECK -> (tenant,cihaz) pk revizyonu.
- Kanit: PR #117 (squash 78ea704), CI 6/6, dart test 6/6, analyze temiz.
- Siradaki: TBP-155 durable outbox / pending command (tup_sync).

WORK_DONE TBP-155 (2026-12-20)
- Durable offline outbox (ADR-008 + sozlesme §2): tup_sync'te ZarfDurumu
  kapali kume, OutboxZarf record, OutboxDeposu port, ZarfDurumGecisi
  (terminal immutable); tup_database'te OutboxZarflari tablosu (durum CHECK,
  UNIQUE(tenantBeyani,cihazId,cihazSirasi)), schemaVersion 2, DriftOutboxDeposu
  — terminal+BAGIMLI_REDDEDILDI transitif cascade tek tx, optimistic guard.
- Kayipsizlik: dosya-DB kapat-ac kaniti; staleGonderimleriSifirla(esik)
  ucusta gonderimi geri almaz. Discard: Rejected/Conflicted'de kayit korunur.
- Codex 2 tur: P1 stale-recovery esik+guard, P2 tenant-scope unique.
- Kanit: PR #118 (squash c9adba5), CI 6/6, dart test 22/22 + 7/7.
- Siradaki: TBP-156 envelope modeli (kapali alan kumesi + revizyon + tip kumesi).

WORK_DONE TBP-156 (2026-12-20)
- Envelope modeli (sozlesme §2): KomutTipiKumesi (§3 Acik 7 tip +
  pendingEtkili alt kume) ve ZarfDogrulayici — uuidv7 komutId/oncekiKomutId,
  uuid tenant/actor/cihaz, self-bag ve bos alan ret, KOMUT_TIPI_BILINMIYOR,
  ZARF_REVIZYON (bilinen {1}), payloadJson JSON-nesne, Pending-only yeni
  zarf; uret() uuidv7 fabrika. DriftOutboxDeposu.ekle dogrulamayi kalici
  sinirda zorlar.
- OutboxDeposu.sonrakiCihazSirasi: (tenant,cihaz) MAX-scope'lu sayac.
- Codex 3 tur: oncekiKomutId uuidv7 zorunlugu, sira-scope regresyon testi.
- Kanit: PR #119 (squash 8720215), CI 6/6, test 21/21 + 24/24.
- Siradaki: TBP-157 sync coordinator (bounded retry/backoff + connectivity).

WORK_DONE TBP-157 (2026-12-20)
- SyncKoordinator (tup_sync): cihazSirasi sirali kuyruk, staleGonderimleriSifirla
  (esik) kapanis-kalintisi kurtarma, bounded retry (maksDeneme=5) + UstelBackoff
  (baz 2s, ust 5dk), BaglantiKontrolu portu. SyncGonderici portu + SyncSonuc
  sealed (Kabul/Ret/Conflict/GeciciHata).
- SyncRapor saydam — is kalirsa kismi/cevrimdisi, basarisiz sync basarili
  gosterilemez (sozlesme §7). oncekiKomutId bekci: oncul KabulEdildi degilse
  bagimli gonderilmez (codex P1). zatenCalisiyor reentrancy bekci (codex P1).
- Codex 3 tur: bagimli-oncul bekci + eszamanli-run bekci eklendi; tur-3 temiz.
- Kanit: PR #120 (squash 2a1f9fa), CI 6/6, dart test 36/36 + 25/25.
- Siradaki: TBP-158 server-side sync endpoint/idempotency (sozlesme §5).

WORK_DONE TBP-158 (2026-12-20)
- Yeni Moduller/Sync (SOT-SYN-001): Domain + Sozlesmeler + Altyapi; Sunum yok
  (HTTP sozlesmesi akis ticket'larina ait; tenant DbContext DI'da degil,
  endpoint helper'i request basina kurar — SatisBaglami emsali).
- SenkronKomutAlimi pipeline: actor-ownership pre-check -> komutId dedupe
  (replay/ZARF_UYUMSUZ) -> idempotencyKey dedupe (replay/IDEMPOTENCY_CONFLICT)
  -> kapali alan dogrulamasi -> SIRA_DEDUPE -> persist -> FOR UPDATE sira
  kilidi + senkron_sira_boslugu gap audit + son_islenen_sira ilerlemesi.
- IkinciGecisAsync: eszamanli unique-violation kaybedenleri deterministik
  replay/conflict. payload_hash = kanonik JSON (sirali anahtar, normalize
  sayi — keyfi mantissa/ussu) SHA256; jsonb yeniden yazimina bagisik.
- Rejected zarflar sayaci ilerletmez/gap yazmaz (§5). Sozlesme §4 matrisi
  dedupe-binding + sira-dedupe satirlariyla guncellendi.
- Codex 10 tur: tum mesru P1/P2 duzeltildi (replay binding, eszamanli claim,
  sira dedupe, ret-sayac, actor pre-check, kanonik hash vb.); tur-10 temiz.
- Kanit: PR #121 (squash 78fee66), CI 6/6, SenkronVeritabaniTests 20/20;
  tam suit 1017/1046 (29 Npgsql connect-timeout flake'i — izolede 29/29).
- Siradaki: TBP-159 stale data ve refresh/invalidation kurallari.

WORK_DONE TBP-159 (2026-12-20)
- tup_sync (karar sahibi): TazelikDurumu kapali kume (Taze/Stale/
  HicYenilenmedi/YerelYazimBekliyor — rozetGerekli), TazelikPolitikasi
  kaynak->TTL kumesi (kumede olmayan kaynak TTLsiz → stale, §6 birebir;
  varsayilan uretilmez), RevizyonluYenileme saf karar fonksiyonu,
  ProjeksiyonDeposu portu, PROJEKSIYON_BULUNAMADI kararli kod.
- tup_database: bekleyen_yerel_etki kolonu (schema v3 additive),
  DriftProjeksiyonDeposu — karar+yazim tek tx'te (codex P1 check-then-act),
  yerelYazimUygula optimistic yazim (flag set; kaynakRevizyon/
  sonGuncelleme authoritative kalir), yerelEtkiKaldir fail-closed.
- §6 kurallari kanitli: TTLsiz/eski → stale rozet; bekleyen etki yeni
  server revizyonunu bile engeller; yerel yazim authoritative olmaz.
- Codex 2 tur: P1x2 atomiklik → tx serilestirme + eszamanli regresyon
  testleri; tur-2 temiz.
- Kanit: PR #122 (squash da87333), CI 6/6, db 35/35 + sync 46/46.
- Siradaki: TBP-160 domain conflict resolver framework (sozlesme §4).

WORK_DONE TBP-160 (2026-12-20)
- KomutCozumSonuc kapali hiyerarsi (Sozlesmeler): Islendi / Ret(kod) /
  Conflict(kod) — merge varyanti bilerek yok; finans/stok sessiz merge
  sozlesme §4 yasagi yapisal olarak engellenir.
- ISenkronKomutCozumleyici + ISenkronKomutCozumleyiciKutugu portlari;
  SenkronKomutCozumKutugu yalniz §3 Acik tipleri kaydeder (matris disi /
  cift kayit kurulum hatasi).
- SenkronKomutAlimi seam'i: sira slot'u tuketilmis zarfta kayitli
  cozumleyici cagrilir; Conflict → Conflicted + terminalKod (Conflict
  Review kaynagi), Ret → Rejected(kod). Kayitsiz tip KabulEdildi
  kalici kuyrukta kalir (dispatch sonraki akis ticket'i).
- Tek-tuketim genisletildi: uq_senkom_cihaz_sira → IN
  ('KabulEdildi','Conflicted') — yeni adim 20261230090000_SenkronCozumSlot.
- Codex tek tur temiz. Kanit: PR #123 (squash 6e10e9c), CI 6/6,
  SenkronVeritabaniTests 25/25.
- P12 kapsamindaki son is. GATE adimi todo.md'ye gore P12-GATE'e gider.

WORK_DONE TBP-161 (2026-12-20)
- ConflictReviewEkrani (apps/tup_mobile): sozlesme §4/§6 — terminal
  Rejected/Conflicted zarflar aksiyonBekleyenler uzerinden rozetle;
  Tekrar dene yeni komutId + yeni idempotencyKey'li YENI zarf uretir
  (orijinal immutable), Kaldir discard (kayit korunur); kart-basi
  islem kilidi + OutboxTekrarCakismasi catch (cross-screen yarista
  kontrollu yenileme).
- KuryeGorevlerEkrani'ne opsiyonel SenkronBaglami (depo+tenant+cihaz);
  Figma Senkron tile'i ekrani acar — gercek depo baglantisi akis
  ticket'larinin kapsami.
- tup_sync: tekrarDenenenKomutId alani + tekrarBul portu + koordinator
  terminal-oncul retry-zincir cozumu (yerine-gecen KabulEdildi → bagimli
  gonderilebilir); TEKRAR_DEDUPE kararli kod.
- tup_database: schema v5 — kolon + UNIQUE(tekrar_denenen_komut_id)
  tek yerine-gecen invarianti; v4->v5 additive migration.
- Codex 5 tur: oncul-zincir cozumu, migration duplicate-column bug'i
  (from>=2 guard), double-tap yarisi (UNIQUE + UI kilidi + catch);
  tur-5 temiz.
- Kanit: PR #124 (squash 5fbedea), CI 6/6, sync 49/49 + db 38/38 +
  mobile 16/16 (widget testleri), analyze/format temiz.
- Siradaki: TBP-162 kontrollu offline POS/Delivery/Collection akislari.

WORK_DONE TBP-162 (2026-12-20)
- OfflineKomutUretici (tup_sync): §3 Acik tipler ZarfDogrulayici.uret +
  depo.ekle ile Pending zarf olarak kuyruga; kapali tipler KomutKapali
  doner (zarf uretilmez — kontrollu kapi). sira-cakisma tek-tekrar;
  SenkronBaglami tup_sync'e tasindi (depo+uretici+koordinator?+tenant+
  cihaz); EndpointYokSyncGonderici durust SyncGeciciHata (endpoint yok,
  zarf Pending kalir — basarili gosterilmez).
- tup_mobile kurye: yolaCik→gorev-yola-cik, teslimEt→teslim-et,
  basarisizBildir→teslimat-basarisiz-bildir; deterministik intent key
  (gorevId+denemeNo); sonKomutId→oncekiKomutId cascade; teslim-et
  pending-etkili SENKRON rozeti (INV-OFF-004); senkronDurumunuYenile
  KabulEdildi→rozet kalkar, terminal→hata rozeti. Durum gecisi yalniz
  basarili enqueue sonrasi; UI cagiranlar await + SnackBar hata yolu.
- tup_desktop POS: response'suz DioException'da (§9 bilinmeyen commit)
  satis-tamamla/satis-taslak-olustur zarfi _satisAnahtari intent key'i
  ile kuyruga; basarili online yol dokunulmadi; TupUyariTuru.bilgi.
- Kapsam disi (bilincli): HTTP sync endpoint'i (sozlesmesiz yasak),
  resolver dispatch, path_provider/cihaz kaydi — akis ticket'lari.
- Codex 4 tur: yolaCik durum-once-enqueue (P2), UI await eksigi (P2),
  mounted guard (P2); tur-4 temiz.
- Kanit: PR #125 (squash dfe0003), CI 6/6, sync 55/55 + db 38/38 +
  mobile 20/20 + desktop 7/7, analyze/format temiz.
- Siradaki: TBP-163 reconnect reconciliation + negatif offline
  testleri; sonra TBP-164 P12-GATE.

WORK_DONE TBP-163 (2026-12-21)
- SyncKabul{sonIslenenSira, eksikSiralar}: §5 gap-recovery cevap kanali
  istemci tarafina baglandi; OutboxDeposu.siraIleZarfBul portu + Drift
  implementasyonu (tenant+cihaz+sira where).
- SyncKoordinator._eksikleriDegerlendir: her SyncKabul sonrasi eksik
  sira reconciliation — zarf Pending/Gonderiliyor ise kuyruk yeniden
  gonderir (ek is yok); terminal/discard/yok ise kalici bosluk ->
  SyncRapor.kayipSiralar (sirali, dedup). KAYIP_KOMUT sessiz kalmaz.
- tup_mobile: KuryeAkisModeli kayipSiralar/kayipKomutVar — bildirim
  sticky (sonraki bos rapor silmez, Conflict Review acilinca
  kayipBildirimiTuketildi tuketir); gorevler_ekrani _KayipKomutBandi
  hero altinda uyari + tap -> Conflict Review; akis.senkron tek
  kaynak (widget.senkron getter delegasyonu); senkronDurumunuYenile
  once bir sync turu calistirir.
- tup_desktop POS: _offlineKuyrugaAl rapor kayipSiralar tasirsa
  TupUyariTuru.hata 'KAYIP_KOMUT' uyari.
- Negatif testler: terminal-gap -> kayip, kayip-zarf(yok) -> kayip,
  pending-gap kayip sayilmaz + sonraki turda yeniden gonderilir,
  backoff penceresi icin test saati mutable.
- Codex 4 tur: rapor tuketim yolu (P2), band senkron kaynagi (P2),
  kayipSiralar sticky (P2); tur-4 temiz.
- Kanit: PR #126 (squash 6051ef1), CI 6/6, sync 59/59 + db 39/39 +
  mobile 21/21 + desktop 7/7, analyze/format temiz.
- Siradaki: TBP-164 P12-GATE (insan onayi).

WORK_DONE TBP-164 (2026-12-21, insan onayi)
- P12-GATE politika 5.2'nin 6 kriteri saglandi: 9/9 is Done
  (TBP-153..163, PR #116-126), cikis kaniti Offline-Senkronizasyon
  sozlesmesi §7 matrisi + per-ticket acceptance testleri, acik karar
  yok (defer'ler §8'de belgeli), risk kapilari gecmis (her PR CI 6/6 +
  codex tur-sonu temiz), kanit kayitli, cycle/bypass yok.
- Fazin bilinen siniri: HTTP sync endpoint'i yok —
  EndpointYokSyncGonderici SyncGeciciHata doner (zarf Pending kalir);
  resolver dispatch akis ticket'larina ait. §8 "Conflict Review UI"
  defer'i TBP-161 ile kapandi.
- Kayit: review.md ACCEPTED(insan onayi); todo.md P12 DONE / P13 acik.
- Siradaki: TBP-165 P13 Epic (claim edilmez) -> TBP-166 abonelik/
  lisans state machine tanimi.

WORK_DONE TBP-166 (2026-12-21)
- P13 normatif sozlesmesi docs/mimari/Lisanslama-Abonelik-Odeme-ve-Cihaz-Sahiplik-Sozlesmesi.md:
  SM-SUB-001 Abonelik (Trial/Aktif/Grace/Askida/Iptal/SuresiDoldu),
  SM-LIC-001 Lisans (Beklemede/Aktif/Askida/GeriAlindi — abonelikle
  ayni Master DB transaction'inda, ara durum yasak), SM-DEV-001 Cihaz
  (Kayitli/Aktif/Askida/GeriAlindi + CIHAZ_LIMIT_ASIMI guard'u),
  SM-PAY-001 OdemeNiyeti (Beklemede/Islemede/Basarili/Basarisiz/Iptal/
  Iade; Basarisiz yeni denemeyle Islemede'ye doner).
- Billing->Licensing siniri: SubscriptionPaid contract event'i tek kanal
  (INV-PAY-003); Licensing provider webhook'unu yorumlayamaz, Billing
  lisans state'ine yazamaz; event idempotent tuketim.
- §4 enforcement matrisi: Trial/Aktif/Grace tam; Askida read-only
  (LIC_SUSPENDED); Iptal/SuresiDoldu read-only (LIC_EXPIRED); lisans
  yoksa LIC_YOK; bekleyen outbox zarflari korunur.
- §5 webhook: imza (INV-PAY-001) + providerOlayId UNIQUE dedup +
  monoton sira (INV-PAY-002); SirasiBelirsiz karantina — sessiz
  uygulanmaz; atomik dedup claim (check-then-act yok).
- §6 ADR-010: imza/rotasyon/sure/clock-tamper Human Gate -> TBP-172;
  ara-donemde istemci offline lisans kapisi yok, server sync-kabul
  enforcement fail-closed — §8'e kayitli.
- Codex 2 tur: lisans atomikligi (P2), §4/§6 artefact celiskisi (P2);
  tur-2 temiz.
- Kanit: PR #127 (squash efe3269), CI 6/6.
- Siradaki: TBP-167 Master DB subscription/license/payment/device
  modelleri (sozlesme §2 + Master-DB whitelist'i).

WORK_DONE TBP-167 (2026-12-21)
- Master DB modelleri (SOT-LIC-001/DEV-001/BIL-001 whitelist kayitli):
  Licensing — Abonelik (SM-SUB-001, son_odeme_niyeti_id iz kolonu),
  Lisans (tenant_id + ak_lisans_tenant_id AK, composite-FK hedefi),
  Cihaz ((tenant_id, lisans_id) composite FK — cross-tenant cihaz
  yapisal engelli); LicensingMasterVeritabaniBaglami +
  __LicensingEFMigrationsHistory.
  Billing — OdemeNiyeti (SM-PAY-001, idempotency_key UNIQUE atomik
  claim), OdemeDenemesi (tek-kez-kapanir), OdemeSaglayiciOlayi
  (saglayici_olay_id UNIQUE dedup, sonuc+isleme_durumu CHECK);
  BillingMasterVeritabaniBaglami + __BillingEFMigrationsHistory.
- Olay-kanit zinciri (codex P1 serisi): Kaydet yalniz Bekliyor,
  KarantinayaAl yalniz SirasiBelirsiz uretir; Islendi yalniz basarili
  niyet gecisinin internal tuketim isaretidir (KanitliGecisYap:
  dogrula -> GecisYap -> IslendiIsaretle) — tuketilmis olay replay
  edilemez, Bilinmiyor hicbir gecisi tetikleyemez, gecis-sonuc
  eslesmesi zorunlu. Artefakt uretimi yalniz Billing.Altyapi
  (csproj InternalsVisibleTo, DogrulanmisTenantBaglami emsali —
  AssemblyInfo.cs DepoMimarisi katman-kuralina takildigindan csproj);
  sinif-duzeyi cagri-noktasi kisiti TBP-168 review'inda dogrulanacak
  (C#'ta assembly alti kisit yok — AssemblyInfo yorumuna islendi).
- AskidanIade duzeltmesi: Trial->Aktif yolu SUB-T01 (odeme) ile
  paylasiliyordu; AskidanIade artik yalniz Askida'dan ateslenir —
  Trial odeme yapmadan Aktif'lemesin.
- Codex 7 tur: kanitsiz gecis, cross-tenant cihaz, olay-sonuc
  baglama, artefakt uretim sinirlari; tur-7 TEMIZ.
- Kanit: PR #128 (squash 16f1a23), CI 6/6 (ikinci kosu — ilk kosu
  DepoMimarisi AssemblyInfo ihlali; csproj tasinmasiyla duzeltildi).
- Siradaki: TBP-168 IPaymentGateway abstraction + provider adapter.

### WORK_DONE | TBP-171 | 2026-12-21
- SUB-T10 spec gap kapatildi: bayi aboneligi aktifken sonraki donemi
  oderse SM-SUB-001'de yol yoktu; OdemeIleAktiflestir Aktif'te reddediyordu.
- Abonelik: GecisGrafigi[Aktif]'e Aktif self-loop + yeni
  OdemeIleYenile(odemeNiyetiId, yeniDonemBitis, simdi) — yalniz Aktif'ten,
  DonemBitisZamani null ise SUB_DONEM_BITIS_YOK fail-closed (dedup'tan once),
  monotonik bitis guard'i (replay/stale no-op), SonOdemeNiyetiId dedup,
  tum state yazimlari GecisYap hunisinden.
- OdemeIleAktiflestir Aktif'te acikca reddeder (agy tur-1 P1 regresyonu:
  self-loop yalniz yenileme kolunundur — dedup/monotonik guard bypass'i
  kapatildi). SUB_DONEM_BITIS_YOK public const (HataKoduDonemBitisYok).
- Sozlesme: SM-SUB-001 tablosuna SUB-T10 (Billing SubscriptionPaid,
  Aktif->Aktif) satiri, §5 siralama notu, §7 TBP-171 eslemesi.
- Kabul: 31 Oca bitis + 29 Oca Subat odemesi -> kesintisiz Aktif, bitis
  28 Subat; ayni niyet tekrari ve geciken bildirim tarihi degistirmez.
- Reviewer: agy (Codex kullanim limiti — kullanici talimati). Tur-1:
  1 P1 (regresyon) + 2 P2 (guard sirasi, dedup maskesi/terminal kapsami);
  tur-2 TEMIZ + 2 P2 polish (const, test yorumu) uygulandi.
- Kanit: PR #129 (squash f9b470b), CI 6/6, Licensing Birim 30/30,
  Mimari 77/77, format temiz.

### WORK_DONE | TBP-168 | 2026-12-22
- IOdemeSaglayicisi portu (Billing Domain): DenemeBaslatAsync,
  DenemeIptalAsync, IadeBaslatAsync, WebhookDogrulaAsync — SM-PAY-001'in
  provider yuzu; vendor secimi §8 defer, port sekil ve sinirlari sabitler.
- Kapali sonuc kumeleri: abstract class + private ctor + sealed varyantlar,
  internal ctor ile yalniz Billing.Altyapi adapter'i ve friend testler mint
  edebilir (record copy-ctor turetme deligi yapasal kapali — agy P2).
- SaglayiciOlayZarfi: ham govde + OrdinalIgnoreCase AsReadOnly basliklar
  (case-dup smuggling + mutasyon kapali); baslik secimi adapter'a ait.
- Artefakt seam'leri (OdemeSaglayiciOlayi): DogrulanmisSonuctanUret —
  Dogrulanmis -> Bekliyor (niyet: veri ?? eslenenNiyetId, celiskide
  fail-closed), Karantina -> SirasiBelirsiz, ImzaGecersiz/YukGecersiz ->
  artefakt yok; SonuctanKarantinayaAl — TBP-169/170 inbox seam'i, yalniz
  DB-dogrulanmis niyet baglanir (yetim niyet FK tuzakli: agy tur-3/4 P1).
- DogrulanmisSaglayiciOlayVerisi: SaglayiciDenemeId (inbox eslemesi),
  Enum.IsDefined + uzunluk sinirlari mint'te Dogrula ile hizali.
- Mimari guven-sinir testi: friend listesi tam esitlik, family-ctor
  kapanmasi, dinamik nested-varyant kesfi, assembly-geneli public-uretici
  taramasi (DogrulanmisTenantBaglamiSozlesmesiTests emsali).
- Reviewer: agy. 5 tur: artefakt-bypass, seam eksikligi, yetim-FK,
  record-turetme deligi; tur-5 TEMIZ (2 blokersuz P2 sonrasi uygulandi).
- Kanit: PR #130 (squash 3efd6f7), CI 6/6, Billing Birim 49/49,
  Mimari 83/83, Entegrasyon 4/4 odakli, format temiz.
- Siradaki: TBP-169 webhook inbox + niyet gecis tuketimi.

### WORK_DONE | TBP-169 | 2026-12-22
- Billing/Sozlesmeler (yeni csproj): IOdemeSaglayiciOlayAlimi portu —
  OlayAlAsync(hamGovde, basliklar); Sozlesmeler -> yalniz Ortak kurali
  geregi Domain tipi tasimaz, zarf iceride kurulur. OdemeOlayAlimSonucu
  kapali durum: Islendi/Karantina/Tekrar/Ret; Ret olayId:null (§5).
- OdemeSaglayiciOlayAlimi (Altyapi, SenkronKomutAlimi kalibi):
  WebhookDogrulaAsync -> ImzaGecersiz/YukGecersiz Ret (artefakt yok);
  dedup saglayici_olay_id, binding degismez payload'a bagli (olayTipi +
  saglayiciOlayZamani + sonuc + saglayiciDenemeId + niyet_beyani) — DB
  cozumunun zamana bagli degismesi replay'i bozamaz (codex tur-4 P1).
- Niyet cozumu: saglayiciDenemeId verilmisse tam-1 OdemeDenemesi eslesmesi
  sart (0 veya 2+ -> beyana ragmen niyetsiz karantina); beyan/dogrulama
  celiskisi fail-closed; yetim niyet FK tuzagi kapali.
- §5.3 sira kontrolu: son Islendi olay zamanindan <= ise karantina.
  Kapali-deneme kurali: yalniz Iade mesru ve yalniz deneme Basari ile
  kapanmissa; diger her olay (ayni sonuc tekrari dahil) karantina.
- Tek tx: BasariliYap/BasarisizYap/IadeEt + Islendi + deneme.Sonuclandir;
  unique/concurrency ihlali bounded retry (MAX_DENEME=3) -> IkinciGecis
  -> Tekrar; fail-closed PAY_TUTARSIZ_* kodlari.
- Domain: saglayici_deneme_id (persisted, 256) + niyet_beyani (FK'siz,
  dedup degismezi). Migrationlar: BillingSaglayiciDenemeIndeksi,
  BillingOlayDenemeReferansi, BillingOlayNiyetBeyani.
- Kapsam disi: HTTP endpoint (openapi'siz yasak), DI kaydi (adapter yok).
- Reviewer: codex (agy tur-1 takildi, kullanici karari). 6 tur: concurrent
  retry, belirsiz deneme ref, kapali-deneme celiskili/ayni-sonuc, iade
  kaniti, dedup-binding DB-cozumu bagimliligi; tur-6 TEMIZ.
- Kanit: PR #131 (squash f389240), CI 6/6, Entegrasyon odakli 25/25
  (21 alim senaryosu), Mimari 83/83, Birim 562/562, format temiz.
- Siradaki: TBP-170 webhook signature/replay/out-of-order dogrulama.

### WORK_DONE | TBP-170 | 2026-12-22
- Test-only ticket: §5.4 atomik dedup claim'i runtime kanitina baglandi.
  OdemeSaglayiciOlayAlimiTests'e iki gercek-eszamanli yarış testi
  (iki ayri DbContext, Task.WhenAll, fake adapter) eklendi.
- EszamanliAyniOlay_TamBiriIslendiDigeriTekrar: ayni payload'la iki alim
  -> sonuc kumesi {Islendi, Tekrar}; DedupOkumaSayisi >= 3 ile
  unique/xmin sonrasi bounded-retry + IkinciGecis yolu kanitli.
- EszamanliFarkliIcerik_TamBiriIslendiDigeriUyumsuz: farkli niyetlere
  isaret eden farkli iceriklerle yaris — paylasilan satir guncellemesi
  yok; kaybedenin tek hatasi deterministik 23505 -> {Islendi, Ret
  PAY_OLAY_UYUMSUZ}; BenzersizIhlalSayisi >= 1 gozlendi.
- DedupOkumaBariyeri: DbCommandInterceptor + ISaveChangesInterceptor.
  Dedup SELECT filtresi LinqQuery + SELECT-prefix + saglayici_olay_id;
  kapı iki dedup SELECT'i DB'de calistiktan sonra (ReaderExecutedAsync)
  acilir. 23505 gozlemi EF10'da komut hook'larindan gecmez; yalniz
  ISaveChangesInterceptor.SaveChangesFailed yakalar. Ortak 30s CTS
  hem OlayAlAsync hem bariyer bekleyisine bagli (unbounded wait yok).
- Kalan risk (codex notu): 30s bariyer timeout'u cok yavas CI'da flake
  uretebilir; statik-only review.
- Reviewer: codex, 3 tur -> TEMIZ (tur-1 yanlis bariyer yaklasimi ->
  interceptor; tur-2 rendezvous timing + sayac false-positive +
  timeout eksikligi; tur-3 temiz).
- Kanit: PR #132 (squash 0d9d822), CI 6/6, Entegrasyon tam 39/39,
  format temiz.
- Siradaki: TBP-172 signed offline license ve clock-tamper korumasi.

### WORK_DONE | TBP-172 | 2026-12-22
- Signed offline license: ECDSA P-256 / SHA-256 / IEEE P1363, 7 gun
  gecerlilik, monoton sonGorulen + 5 dk skew, kid ile coklu aktif public
  key (rotasyon). Human Gate kararlari ADR-010 ve sozlesmeye islendi;
  ADR-010 durumu Onerildi kaldi.
- Domain: OfflineLisansArtefakti (kanonik bayt), OfflineLisansDogrulayici
  (fail-closed, kararli OFFLINE_* kodlari). Altyapi: OfflineLisansUretici
  (yalniz Aktif cihaz+lisans; private key IOfflineLisansImzalayici arkasinda).
- Reviewer: codex 3 tur -> TEMIZ (sure dolunca saat geri alma, 7 gun ust
  siniri, P-256 egri zorunlulugu uretici+dogrulayici, tolerans icinde
  geri alma).
- Kanit: PR #133 (squash 5c86aac), CI 6/6, Licensing birim 61/61,
  uretici entegrasyon 9/9, Mimari 83/83, format temiz. Tam entegrasyon
  suite'i calistirilmadi (kullanici kapsami: yalniz degisenler).
- Kapsam disi/kalan risk: Flutter dogrulayici, dagitim endpoint'i, private
  key saklama/rotasyon operasyonu ve sonGorulen kalici saklama ayri ticket;
  offline revoke gecikmesi en fazla 7 gun, sunucu sync kabulu bagimsiz.
- Siradaki: TBP-173 cihaz aktivasyon, limit ve revoke yasam dongusu.

### WORK_DONE | TBP-173 | 2026-12-22
- SM-DEV-001 DEV-T01..T04: CihazYasamDongusuServisi — kaydet/aktiflestir/
  askiya al/geri al + lisans askisi ve revoke'unda cihazlara toplu yayilim,
  hepsi tek Master DB transaction'inda.
- Limit yarisi: lisans satirini tenant_id ile sinirli SELECT ... FOR UPDATE
  ile kilitleyip Aktif cihaz sayimi kilit altinda (CIHAZ_LIMIT_ASIMI).
- Gecis gecerliligi guard'lardan once (standardi §4); kirli Lisans/Cihaz
  context'i DEV_BEKLEYEN_DEGISIKLIK ile fail-closed; abonelik gecisi +
  lisans komutu ayni context'te tek SaveChanges (LIC-T02 atomikligi).
- Reviewer: codex tur-1 (3 P1, 2 P2), agy tur-2 TEMIZ. Codex kotasi
  dolunca kullanici karariyla agy'ye gecildi.
- Kanit: PR #134 (squash e5f0aa4), CI 6/6 (ilk backend run'inda
  DockerWrappedSecretTeslimTests runner imaji eksikligiyle dustu, rerun
  gecti — diff disi), odakli entegrasyon 29/29, Mimari 83/83, Licensing
  birim 61/61, format temiz. Yaris testleri kilit kaldirilarak duser
  (mutasyonla dogrulandi).
- Acik risk: cihaz gecislerinin control-plane audit'i yazilmiyor —
  Audit modulu Sunum kompozisyon kokunde baglaniyor, aktor/correlation
  endpoint olmadan yok; sozlesme notunda belgelendi.
- Siradaki: TBP-174 lisans enforcement ve read-only politikasi.

### WORK_DONE | TBP-174 | 2026-12-22
- §4 lisans enforcement: tek karar noktasi Licensing
  (ILisansDenetimiSozlesmesi + LisansDenetimi; yeni Sozlesmeler projesi).
  Karar cihazdan lisansId'ye iner — GeriAlindi + yeni lisans birlikte
  kalabilir. Matris: Aktif->Acik, Askida->LIC_SUSPENDED,
  Beklemede/GeriAlindi->LIC_EXPIRED, lisans yok->LIC_YOK, cihaz Aktif
  degil/kayitsiz->DEV_REVOKED.
- Sync intake: dedupe sonrasi non-recorded enforcement ret'i — askidaki
  zarf istemci outbox'inda bekler (§4 'kuyrukta kalir'); replay-dedupe
  askida bile replay kazanir. Kodsuz ret LIC_DENETIM_GECERSIZ fail-closed.
- Istemci SyncLisansBeklet: LIC_SUSPENDED/LIC_YOK Pending + deneme butcesi
  korunur (OutboxDeposu.lisansBeklet + Drift impl + SyncRapor sayaci);
  LIC_EXPIRED/DEV_REVOKED terminal SyncRet. HTTP gonderici endpoint
  ticket'inda eslemeyi yapacak.
- DI: Program.cs ILisansDenetimiSozlesmesi->LisansDenetimi. Intake'in
  endpoint tuketici hala yok — bilinen ara-donem sinir (sozlesme §4 notu).
- Reviewer: codex, 5 tur -> TEMIZ (coklu-lisans, kuyruk-hayatta-kalma,
  kod-maskesi, kodsuz-ret, doc uyumsuzlugu hepsi kapali).
- Kanit: PR #135 (squash ea3a72f), CI 6/6; Entegrasyon 41/41, Mimari
  83/83, Licensing birim 61/61, tup_sync 60/60, tup_database 40/40,
  dart+dotnet format temiz.
- Siradaki: TBP-175 odeme eszamanlilik/advisory-lock dogrulamasi.

### WORK_DONE | TBP-175 | 2026-12-22
- §5.4 eszamanlilik kaniti: ayni niyete iki FARKLI provider olayi
  eszamanli — sonuc kumesi deterministik {Islendi, SirasiBelirsiz},
  iki artefakt kalici, niyet tek terminal state.
- DedupOkumaBariyeri: dedup + niyet-resolve (LIMIT 2) SELECT'lerinde
  rendezvous — iki tx ayni stale xmin ile yazar; kaybeden xmin/
  bounded-retry ile TAM ikinci gecis yapar. Yol ayirt edici kanit:
  DedupOkumaSayisi>=3 && SonIslenenOkumaSayisi>=3 — sonIslenen
  MaxAsync hem uygulanan hem karantinaya dusen olayda ortaktir,
  IkinciGecis (unique-ihlali yolu) bu sorguya hic ulasmaz.
- Karar: advisory lock benimsenmiyor — §4.4 onkosulu ("dogal row lock
  yoksa") saglanmiyor; dedup unique claim + xmin + bounded retry dogal
  satir korumasi yeterli. Spec §5.4'e gerekce + yeniden-degerlendirme
  tetikleyicisi yazildi; §7 izlenebilirlik satiri guncellendi.
- Reviewer: codex, 2 tur -> TEMIZ (tur-1: niyet sayaci yalanci-kirmizi
  + spec satiri uyumsuzlugu — sonIslenen sayacina gecildi).
- Kanit: PR #136 (squash 209f290), CI 6/6; odakli Entegrasyon 24/24
  (yaris testi 5x deterministik), Mimari 83/83, format temiz, Release
  build 0 hata.
- Calistirilmayan: tam Entegrasyon suite (1122) — 44 hata, tamami
  Npgsql baglanti timeout'u (konteyner kaynak tukenmesi, diff disi);
  tam Birim suite kosulmadi (degisiklik test-only).
- Acik risk: xmin istisnasi EF interceptor hook'larina dusmuyor —
  retry kaniti yapisal sayaclarla saglaniyor, istisna tipi dogrudan
  gozlenemiyor.
- Siradaki: TBP-176 negatif senaryolar (GS-TBP-176-*).

- WORK_DONE TBP-176 (PR #137, squash 0efe6e0): AbonelikYasamDongusuServisi —
  SUB-T02 (Trial->SuresiDoldu + LIC-T04 revoke cascade), SUB-T03 (Aktif->Grace),
  SUB-T05 (Grace->Askida + LIC-T02 suspend cascade); her abonelik tek Master DB
  tx'i, abonelik->lisans FOR UPDATE kilit sirasi, kilit sonrasi ReloadAsync,
  kirli baglam fail-closed (SUB_BEKLEYEN_DEGISIKLIK).
  Kanit: GS-TBP-176-01..11 (trial expiry cascade, grace, aski cascade, sinir
  no-op, idempotens, tenant izolasyonu, Beklemede edge, lisans-kilidi
  serilestirmesi, commit-veto rollback + calisan UPDATE sayaci, kilit-
  beklerken-degisim no-op, bayat izlenen entity regresyonu, kirli baglam reddi).
  Kapilar: odakli Entegrasyon 40/40, Mimari 83/83, format temiz, CI 6/6.
- Calistirilmayan: tam Entegrasyon suite (onceki kosularda Npgsql baglanti
  timeout'u — konteyner kaynak tukenmesi); tam Birim suite kosulmadi.
- Acik risk: servis henuz bir zamanlayici/hosting tarafindan cagrilmiyor —
  wiring ayri is; cagirmayan ortamda zaman gecisleri uygulanmaz.
- Siradaki: TBP-177 P13-GATE.

WORK_DONE TBP-177 (2026-12-22, insan onayi)
- P13-GATE politika 5.2'nin 6 kriteri saglandi: 11/11 is Done
  (TBP-166..176, PR #127-137, TBP-165 Epic claim edilmez), cikis kaniti
  Lisanslama sozlesmesi §7 matrisi + per-ticket GS kanitlari, acik karar
  yok (defer'ler §8'de belgeli), risk kapilari gecmis (her PR CI 6/6 +
  codex/agy tur-sonu temiz), kanit kayitli, cycle/bypass yok.
- Fazin bilinen sinirlari (§8 belgeli): worker hosting wiring yok,
  sync intake canli endpoint tuketicisi yok, Flutter offline dogrulayici
  + artefact dagitimi + private key isletimi ayri, provider vendor
  secimi ayri; tam Entegrasyon suite'inde Npgsql konteyner timeout'u
  (degisikliklerle ilgisiz, odakli suite'ler yesil).
- Kayit: review.md ACCEPTED(insan onayi); todo.md P13 DONE / P14 acik.
- Siradaki: TBP-178 P14 Epic (claim edilmez) -> TBP-179 rapor
  source'lari + aggregation ownership + notification kurallari.

WORK_DONE TBP-179 (2026-12-22)
- Spec-only ticket: kod degisikligi yok; test/harness kapsami yok
  (calistirilmadi — calistirilacak test bulunmuyor).
- PR: #138 (squash 5cc0956), branch feature/tbp-179-rapor-bildirim-sozlesmesi,
  worktree .worktrees/tbp-179 (temizlendi).
- Teslim: docs/mimari/Rapor-ve-Bildirim-Sahiplik-ve-Durum-Sozlesmesi.md (yeni);
  SOT-REP-001/SOT-NOT-001 satirlari daraltilip sozlesmeye baglandi.
- Kararlar: hibrit aggregation (domain-ici rapor sahip domain'de — Accounting
  RaporKasaGun/RaporCariBakiye/RaporUyum emsali; Reporting yalniz cross-domain
  kompozisyon); eventual + uyum damgasi (uretilmeZamani her cikti,
  kaynakVersiyon yalniz projection-tabanli). Kalici projection vs anlik query
  response kompozisyonu ayrimi; damgasiz bilesen kalici projection girdisi
  olamaz.
- Rapor envanteri: TBP-180..187 satirlari SOT-bazli authoritative kaynak +
  aggregation sahibi + tazelik ile sabitlendi; SOT-OBS-001 fiziksel kaynagi
  Telemetry store (Master'a kopya yok).
- Notification: SOT-NOT-001 state makinesi (Planlandi/Gonderiliyor/Iletildi/
  Susturuldu/Karantina); dedup (kaynakOlayId, aliciKimligi, kanal) atomik
  unique claim; durable claim + lease recovery (process-local yasak); dis
  kanal at-least-once, dedup anahtari kanala idempotency-key.
- Tenant siniri: raporlar DogrulanmisTenantBaglami Tenant DB veya
  INV-TEN-001-pariteli tenant-scoped report store; merkezi gorunum yalniz
  control-plane + maskelenmis health/telemetry.
- Dogrulama: codex bagimsiz review 7 tur -> TEMIZ (tur-1: 2xP1 + 3xP2 —
  INV kayit paritesi ihlali (Global_Invariantlar eklentisi geri alindi,
  INV-GOV-002 yetkisi deferred), operator bildirimi Master DB vaadi
  kaldirildi, SOT-INV-003 authoritative sutundan cikti, crash recovery +
  Susturuldu ayrimi; tur-2..6: telemetry kaynagi, cok-kaynakli damga,
  at-least-once, damga kurali celiskileri, report store fiziksel izolasyonu —
  hepsi giderildi). CI 6/6.
- Deferred (sozlesme §8): Reporting/Notifications modul iskeletleri
  (TBP-180+/185), kanal listesi + retry butcesi (TBP-185), operator authz
  QUESTION cozulmeden endpoint yok, INV-REP/INV-NOT kaydi ayri Change
  Request, operator bildirim SOT/whitelist karari.
- Siradaki: TBP-180 yonetici dashboard'u.

### WORK_DONE | TBP-180 | 2026-12-22
- GET /api/v1/yonetici-dashboard: TenantOturumu + DogrulanmisTenantBaglami
  + tek tenant baglantisi; Reporting.Altyapi YoneticiDashboardUretici 4
  sahip domain query contract'indan anlik kompozisyon (kalici projection
  yok — sozlesme 3.2-b). Kartlar: satis (tamamlananAdet/tutar/iptalAdet),
  stok (dolu/bos), finans (son RaporKasaGun + RaporCariBakiye neti +
  nullable kaynakVersiyon), teslimat (acik anlik + kapali gun-araligi).
- 4 domain Sozlesmeler/Altyapi: ISatisGunOzetSozlesmesi (yeni
  Sales.Sozlesmeler projesi), IStokOzetSozlesmesi, IFinansOzetSozlesmesi,
  ITeslimatGunOzetSozlesmesi + uyarlayicilar (caller DbConnection,
  AsNoTracking, isletmeId filtreli).
- openapi.json + regen: flutter tup_api + admin-web uretilen client
  (CI deterministik kapi). Para alanlari ParaTutari konvansiyonu.
- Kanit: PR #139, CI 6/6; Entegrasyon 4/4+fikstur, Birim 2/2, Mimari
  83/83, format temiz, Release 0 hata. Tam suite'ler kosulmadi
  (odakli kapsam; onceki konteyner timeout'lari). Review: bagimsiz
  subagent 3 tur -> TEMIZ.
- Acik/deferred: UI ekrani yok; gun sunucu UTC (tenant-timezone
  deferred); detay raporlar TBP-181/182/184; fixture migration hedefi
  TumAdimlar max SurumId (hedef-secimi kapani diff'i disinda).
- Siradaki: TBP-181 satis raporlari.

### WORK_DONE | TBP-180 duzeltme: OpenAPI 3.1 null yazimi | 2026-12-24
- Dal: claude/cranky-taussig-f1a71b; PR: #142.
- Hata: contracts/openapi.json 3.1.0 belgesi, 21 property 3.0 yazimi
  `nullable: true` kullaniyordu; 3.1 bu anahtari yok sayar, generator
  non-null uretti. required olan 5 alan (YoneticiDashboardFinans.sonIsGunu,
  KrediSarti ve KrediSartiIstegi krediLimiti/vadeGunu) null yanitta
  Flutter'da CheckedFromJsonException verdi. PR #139 Codex P2 bulgusu.
- Degisiklik: 17 skaler `type: [..., "null"]`, 4 $ref `oneOf` + null
  (emsal GunlukKasaOzeti.sayimFarki). dogrula.mjs boolean `nullable`
  anahtarini paths/components altinda her konumda reddeder. Flutter tup_api
  ve admin-web client'lari generator komutlariyla yeniden uretildi. Backend
  degismedi (null'i zaten kabul edip donduruyor); cagiran kod degismedi.
- Test-first kanit: null_alan_test.dart 3 kirmizi -> yesil; dogrula.test.mjs
  nullable reddi 1 kirmizi -> yesil.
- Kanit (odakli kapsam, yerel): contracts validate PASS, npm test 54/54;
  flutter analyze 0 sorun, dart format temiz, tup_api 9/9, pos_ekrani 5/5,
  kurye_akisi 12/12; admin-web typecheck, lint, format:check temiz.
- Kosulmadi: backend testleri, admin-web vitest ve build, diger Flutter
  paketleri, npm audit. admin-web null davranisi uretilen kod okunarak
  dogrulandi, testi yok.
- API breaking etkisi: oasdiff kirici=true (listCustomerCariHareketler,
  postCustomerCariHareket, reverseCustomerCariHareket, getCustomerCariOzet,
  setCustomerKrediSarti). Tel uzerindeki JSON degismez; uretilen client
  tipleri nullable olur. PR'da etki + gecis plani ve yazar disi onay gerekir.
- Gecis: sunucu degismedigi icin deploy sirasi onemsiz; client'lar ayni
  PR'da yeniden uretildi. Rollback: commit revert.
- TBP-183 ayni dosyalari degistirir: sonra merge edilen dal main'i alip iki
  client'i yeniden uretmeli.

### WORK_DONE | TBP-181 | 2026-12-22
- GET /api/v1/satis-raporlari/gunluk?baslangic&bitis (<=92 gun, TenantOturumu
  + DogrulanmisTenantBaglami): Sales domain projection'i rapor_satis_gun —
  Taslak->Tamamlandi brut + satis_odeme kirilimi (Nakit/Kart/Banka/Cari),
  ->Iptal ve ->Ters duzeltme gunleri ayri kolonlar; reversal 'satis-ters:%'
  brut haric (prefix client anahtarina rezerve — SATIS_ANAHTAR_REZERVE).
- rapor_satis_gun_beklenen tek kaynak kural: deterministik rebuild
  (SHARE ROW EXCLUSIVE, now() yok) ve deger-denetimli direct-write
  guard'i ayni fonksiyonu kullanir; gun atfi Europe/Istanbul sabitli.
- rapor_satis_uyum append-only drift kaydi (Accounting rapor_uyum kalibi,
  Sales-e ozel tablo — tur-1 P1 tablo cakismasi giderildi); sessiz onarim
  yok — onarim yalniz rebuild; SatisRaporUyumlastirici kilit+fark+iz.
- Response: uretilmeZamani + kaynakVersiyon (max guncelleme_zamani);
  tenant'ta projection hic uretmediyse 404 RAPOR_KAYNAK_YOK; ParaTutari
  konvansiyonu; openapi + regen flutter tup_api + admin-web client.
- Kanit: PR #140 (squash 924557b), CI 6/6; odakli Entegrasyon 62/62
  (rapor 7 + prefix-guard + migration gecmisi 36 + Accounting uyum
  regresyonu), Mimari 83/83, format temiz, Release 0 hata, contracts
  validate PASS. Tam suite CI'da 1144/1145 -> teslimat gecmis sayaci
  36->37 duzeltildi, ikinci CI 6/6. Review: bagimsiz subagent 2 tur
  -> TEMIZ.
- Acik/deferred: SatisRaporUyumlastirici'nin cagirani yok (schedule ayrı
  is, emsal de ayni); IptalVeTers_Eszamanli bir kez flaky (tek basina
  yesil, diff disi); detay satis raporlari ve zaman serisi TBP-181
  disinda.
- Siradaki: TBP-182 tup ve arac envanter raporlari.

### WORK_DONE | TBP-182 | 2026-12-22
- GET /api/v1/envanter-raporlari/tup-arac (TenantOturumu +
  DogrulanmisTenantBaglami): Reporting TupAracStokRaporuUretici, iki sahip
  domain query contract'indan anlik kompozisyon (SOT-REP-001; sozlesme
  3.2-b — kalici projection ve migration yok).
- Inventory IStokLokasyonDetaySozlesmesi: lokasyon x tup turu dolu/bos
  bakiye; hareketsiz lokasyon da listelenir (tupTuruId null, 0/0).
  Cylinders IMusteriEmanetOzetSozlesmesi: yalniz Aktif emanet; emanet adedi
  musteri lokasyon bakiyesinden, depozito toplami birim x adet
  (SOT-CYL-003).
- Response: uretilmeZamani + kaynakVersiyon (max stok_bakiye
  guncelleme_zamani); stok izi yoksa 404 RAPOR_KAYNAK_YOK; deterministik
  siralama; ParaTutari konvansiyonu; openapi + regen flutter tup_api +
  admin-web client.
- Kanit: PR #141 (squash 8b58102), CI 6/6. Main CI (8b58102) 6/6:
  Entegrasyon 1149/1149, Birim 595/595, Mimari 83/83. Odakli
  EnvanterRaporApiEntegrasyonTests 4/4 (veri + damga + bakiyesiz lokasyon,
  RAPOR_KAYNAK_YOK, 401/403, cross-tenant).
- Rollback: PR revert yeterli; sema veya veri degisikligi yok.
- Acik/deferred: UI ekrani yok; etiket/ad cozumu endpoint'te yapilmaz;
  Cylinders contract'i surum damgasi sunmaz, emanet bileseni yalniz
  uretilmeZamani ile temsil edilir (sozlesme 4).
- Kayit notu: bu kayit merge sonrasi, 2026-12-24'te PR #141 ve CI
  kanitindan yazildi.
- Siradaki: TBP-183 cari ve finans raporlari.

### WORK_DONE | TBP-183 | 2026-12-24
- Kart/banka toplami yonune gore net (SOT-ACC-002): migration
  20261231080000_RaporKasaNetKirilim — trigger, guard ve rebuild
  tup.rapor_kasa_gun_beklenen fonksiyonunu ortak kullanir; uyumlastirici
  ayni kurala gecti. Onceki surum ters kaydi dusmek yerine topluyordu
  (70 kart + tersi = 140; gun sonu 0). Mevcut satirlar ledger'dan yeniden
  uretilir; degisen her deger once rapor_uyum'a yazilir (sozlesme 3.3).
- GET /api/v1/finans-raporlari/kasa-gunluk: kasa x is gunu, en fazla 92
  gun, gun sonu durumu ve sayim farkiyla.
- GET /api/v1/finans-raporlari/cari-bakiye: musteri basina borc, alacak,
  net ve acik borc kirilimi (vadesiz + 5 dilim); sayfali. Mahsup yalniz
  rapor hesabidir, ledger'a eslestirme yazilmaz: satis/teslimat aninda
  alinan odeme once kendi borcunu, kalan alacak en eski borcu kapatir
  (urun karari 2026-12-24). Vadesiz borc siraya kayit gunuyle girer.
- Iki uc: TenantOturumu, uretilmeZamani + kaynakVersiyon, tek snapshot
  okuma, no-store; kaynak yoksa 404 RAPOR_KAYNAK_YOK.
- Davranis degisikligi: cari hareket ve ters kayit POST uclari satis-cari:,
  satis-ters: ve tahsilat: onekli Idempotency-Key'i 400 ile reddeder;
  rapor belge kimligini bu oneklerden tanir. Dashboard kartToplam ve
  bankaToplam da net oldu, negatif olabilir.
- openapi + regen flutter tup_api + admin-web client; mimari
  sozlesmelerde net kurali ve mahsup satiri.
- Kanit (yerel, odakli; kullanici onayli kapsam): Entegrasyon 171/171
  (AccountingVeritabani, KasaRaporUyum, FinansRaporApi, MusteriCariApi,
  Dashboard, SatisRapor, EnvanterRapor, SatisApi), Birim 595/595, Mimari
  83/83, Release build 0 hata, dotnet format temiz; contracts validate
  PASS + 52/52; flutter analyze/format temiz, tup_api 5/5; admin-web
  format/lint/typecheck temiz. Tam suite CI'da (e52ee26) 6/6 yesil:
  Entegrasyon 1180/1180, Birim 595/595, Mimari 83/83. Merge: 562aed5.
- Rollback: uclar PR revert ile kalkar. Migration forward-only; geri
  donus yeni bir adimla yapilir, ledger'a dokunulmadigi icin projection
  her zaman yeniden uretilebilir.
- Acik/deferred: UI ekrani, gider turu kirilimi ve uyum denetiminin
  zamanlanmasi kapsam disi. Rapor uclari onarilmamis rapor_uyum
  drift'ine bakmaz (diger domain raporlariyla ayni). ParaCoz iki ondalik
  siniri uygulamiyor (onceden var); ayri is.
- PR: #143, dal feature/tbp-183-cari-finans-raporlari (is commit'i 3864b86);
  #142 sonrasi main alindi, client uretimi farksiz.

### WORK_DONE | TBP-184 | 2026-12-25
- Kapsam: Rapor-ve-Bildirim sozlesmesi satir 31 (SOT-DEL-001/002,
  SOT-ORD-001/002, SOT-FLT-002). todo.md'de ayri Acceptance yok; olcut
  sozlesme satiri, TBP-181/182/183 emsali ve proje sahibinin 2026-12-25
  kararlari. PR #152'nin ilk hali (df7a65c) incelemede REQUEST_CHANGES
  aldi; bu kayit duzeltilmis halidir.
- Kararlar (proje sahibi, 2026-12-25): is gunu Europe/Istanbul, dashboard
  satis ve teslimat gunu dahil; teslimat performansi Delivery
  projection'indan; kurye raporu en fazla 31 gun, basarisiz deneme kuryeye
  yazilir; arac icin "uygun" karari yok; kanitli teslimat alani yok.
- Migration 20261231090000_RaporTeslimat (Delivery):
  tup.rapor_teslimat_gun, besleme trigger'lari, dogrudan yazim ve
  TRUNCATE engeli,
  rapor_teslimat_gun_beklenen/_rebuild, append-only rapor_teslimat_uyum,
  iki kapanis indeksi ve mevcut kapanislardan doldurma.
  20261231091000_GorevKapanisIndeksi (Orders): ix_gorev_kapanis.
- GET /api/v1/teslimat-raporlari/performans: is gunu basina teslim edilen,
  basarisiz ve alinan bos toplami ile basarisiz deneme nedenleri; en fazla
  92 gun; kaynakVersiyon son teslimat/deneme kapanisi.
- GET /api/v1/teslimat-raporlari/kurye-dispatch: baslangic/bitis zorunlu,
  en fazla 31 gun. Kapanan gorev ve basarisiz denemeler araliga gore;
  atanmis/bekleyen gorev ve arac satirlari anlik. Damgalar ayri (dispatch,
  filo, teslimat); uc kaynak tek snapshot'tan okunur.
- Iki uc: TenantOturumu, no-store; kaynak yoksa 404 RAPOR_KAYNAK_YOK.
- Davranis degisikligi: dashboard satis ve teslimat karti gunu UTC yerine
  Istanbul; TSI 00:00-03:00 kapanislari yeni gune yazilir. Kapanan teslimat
  sayilari performans raporuyla ayni projection'dan gelir (sozlesme 3.4).
- openapi + regen flutter tup_api + admin-web client; Rapor-ve-Bildirim
  sozlesmesi dashboard ve TBP-184 satirlari.
- Test-first: odakli 40 testin 22'si duzeltmeden once kirmizi (UTC gunu,
  eksik tablo ve alanlar, 9999-12-31'de 500), sonra 40/40. Snapshot, uyum
  kilidi ve cift sayim korumasi tek tek bozulunca ilgili test kirmizi.
  Inceleme bulgulari: TRUNCATE satiri once kirmizi, trigger'dan sonra
  yesil; kurye raporunun izolasyonu bozulunca
  KuryeDispatch_AradaCommit_UcKaynakAyniKesitten kirmizi.
- Kanit (yerel, odakli; kullanici onayli kapsam): Entegrasyon 150/150
  (TeslimatRaporApi 34, YoneticiDashboardApi 7, TeslimatVeritabani 62,
  DispatchVeritabani 14, FinansRaporApi 22, SatisRaporApi 7,
  EnvanterRaporApi 4), Birim 600/600, Mimari 83/83, Release build 0 uyari
  0 hata, dotnet format temiz; contracts validate PASS + 54/54, kirici
  degisiklik yok; flutter analyze/format temiz, tup_api 10/10; admin-web
  format/lint/typecheck temiz, test 4/4. Tam suite CI'da: 2e1b39a 6/6,
  Entegrasyon 1279/1279, Birim 601/601, Mimari 83/83.
- Yayin sirasi: once tenant migration'lari, sonra uygulama. Mevcut
  dashboard ucu da artik tup.rapor_teslimat_gun'u okur; migration'i
  uygulanmamis tenant'ta sorgu 42P01 verir (reviewer olcumu).
- Rollback: uclar ve dashboard gunu PR revert ile kalkar. Migration'lar
  forward-only; geri donus yeni bir adimla yapilir. Teslimat kaydina
  dokunulmadigi icin projection her zaman yeniden uretilebilir. Geri donus
  kosularak denenmedi.
- Acik/deferred: UI ekrani, kurye adi cozumu, ortalama teslim suresi ve
  iade kapanisi kirilimi yok; TeslimatRaporUyumlastirici'nin cagirani yok
  (satis/kasa emsaliyle ayni). Uc gecikmesi olculmuyor; proje sahibi
  2026-12-25'te TBP-203'e erteledi. Tenant runtime rolunun yeni tabloya yazma yetkisi
  dogrulanmadi: depoda tenant tablolari icin GRANT yok, yetkisiz rolde
  teslimat kapanisi trigger'da hata verir (reviewer olcumu). Yayindan
  once ortamda kontrol edilmeli.
- PR: #152, dal feature/tbp-184-teslimat-kurye-raporlari.

### WORK_DONE | TBP-126 duzeltme: Satis yaniti zaman alani adlari | 2026-12-24
- Dal: claude/vigorous-cray-295724; duzeltme commit'i 4461dc4; PR #145.
- Hata: SatisUclari.SatisYanit uc zaman alanini ad vermeden yaziyordu; JSON'da
  tamamlanmaZamani, iptalZamani, tersZamani cikiyordu. contracts/openapi.json
  Satis semasi ...ZamaniUtc bekler. Alanlar opsiyonel oldugu icin uretilen
  client'lar hata vermez, degeri bos okur. PR #93'ten (99d3a11) beri vardi;
  PR #142 incelemesinde bulundu.
- Degisiklik: SatisYanit'ta uc alan sozlesme adiyla yazilir. KalemYanit,
  OdemeYanit, ParaYanit ve Sayfalama adlari sozlesmeyle ayni, degismedi.
  contracts/openapi.json ve uretilen client'lar degismedi.
- Test-first kanit: SatisApiEntegrasyonTests'e 3 test (tamamlama, iptal, ters;
  saat adimlar arasinda ilerler) 3 kirmizi -> yesil. Kirmizi kosuda gercek
  yanit eski adlari ve dolu degerleri gosterdi.
- Inceleme sonrasi: TaslakKaydetTamamla_VeListeFiltresi artik saati ilerletip
  olusturma ve tamamlanma zamanini ayri dogrular. tamamlanmaZamaniUtc gecici
  olarak OlusturmaZamani'ndan beslenince kirmizi, geri alininca yesil.
- Kanit (odakli kapsam, yerel): SatisApiEntegrasyonTests 17/17, Mimari 83/83,
  dotnet format --verify-no-changes temiz, Release build 0 uyari 0 hata.
- Kanit (CI, 4461dc4): 6/6 is yesil; Entegrasyon 1152/1152, Birim 595/595,
  Mimari 83/83.
- Yerelde kosulmadi: Birim suite, Entegrasyon'un kalani, contracts/Flutter/
  admin-web kapilari. Uygulanan ayri harness yok.
- Uyumluluk: eski uc ad yanittan kalkar. backend, flutter ve admin-web'de
  okuyan kod bulunmadi; repo disi tuketici bu aramayla gorulmez. Satista
  olmayan zaman alanlari artik sozlesme adiyla null doner; iki client da
  null'i bos okur (uretilen kod okunarak dogrulandi, testi yok).
- Rollback: commit revert; migration ve veri etkisi yok.
- Deferred: Satis ve SatisKalemiSonucu'nda null donebilen opsiyonel alanlar
  sozlesmede non-null. Sozlesme degisikligi oldugu icin ayri is.

### WORK_DONE | TBP-102 duzeltme: para tutari istek bicimi | 2026-12-24
- Dal: claude/inspiring-hermann-c071d6 (main 8b58102 uzeri); PR: #144.
- Hata: ParaCoz istek tutarini yalniz decimal.TryParse(NumberStyles.Number)
  ile cozuyordu; sozlesmedeki ParaTutari.tutar deseni (tam iki ondalik)
  uygulanmiyordu. `10.005`, `10`, `1,000.00` 201/200 aliyordu; kurus alti
  tutar numeric(19,4) deftere girip iki haneli rapor toplamlarini
  saptirabiliyordu. TBP-183 bagimsiz incelemesinde bulundu, TBP-102'den beri
  var. Ilgili invariant: INV-FIN-001.
- Degisiklik: TenantUcYardimcilari.ParaCoz once sozlesme desenini dogrular
  (`\z` ile; .NET'te `$` sondaki satir sonunu da esler). Para alan dort ucun
  hepsi buradan gecer: completeSale, completeDraftSale,
  postCustomerCariHareket, setCustomerKrediSarti. openCashDay ve
  submitDayEndCount backend'de henuz yok; yazilinca ayni cozucuyu kullanmali.
- Sozlesme ve uretilen client'lar degismedi. Istemci kontrolu: para gonderen
  tek istemci POS masaustu, paraMetni = toStringAsFixed(2) ile uyumlu.
- Test-first kanit: ParaTutariBicimTests 10 kirmizi, API testleri 4 kirmizi
  (satista bes para alaninin besi de 201 aliyordu) -> hepsi yesil.
- CariHareket_SifirTutarVeGecersizTuru_400 satirlari 0.00 / -5.00 / 10.00
  yapildi: her satir yine kendi sebebiyle (domain tutar kurali, turu, para
  birimi) 400 alir; ParaCoz'un 0.00 ve -5.00'i kabul ettigi ayrica testli.
- Kanit (odakli kapsam, insan secimi, yerel): MusteriCariApi 20/20, bicim
  17/17 (sozlesme desenini openapi.json'dan karsilastiran test dahil),
  SatisApi 16/16, Birim 595/595, Mimari 83/83, dotnet format temiz, Release
  build 0 hata 0 uyari.
- CI (PR #144, aacc889): 6/6; tam Entegrasyon 1170/1170. Yerelde yalniz
  yukaridaki odakli kapsam kosuldu.
- Acik: deftere onceden girmis kurus alti kayitlar taranmadi; duzeltme
  gerekirse INV-FIN-002 geregi reversal/correction ile yapilir.
- Kapsam disi, onceden var (kod okunarak bulundu, kosulmadi): satista
  negatif birimFiyat veya sifir odeme tutari, ayrica 10^15 ve uzeri
  tutar (numeric(19,4) tasmasi) 400/422 yerine 500 uretir; POS paraCoz
  `1.000` girisini 1,00 TL okur. Ayri is olarak onerildi.
- Rollback: commit revert; migration ve veri degisikligi yok.
- #143 ve #145 sonrasi main alindi; cakisma yalniz docs/status
  kayitlarindaydi, iki tarafin kaydi da korundu.
- Siradaki is secilmedi.

### WORK_DONE | TBP-126 duzeltme: Satis yaniti null beyanlari | 2026-12-24
- Dal: claude/competent-albattani-bc710f; PR #149 (squash 2156771).
- Hata: SatisYanit ve KalemYanit 13 alani null yazabiliyor; contracts/
  openapi.json bunlari opsiyonel ama non-null beyan ediyordu. PR #142
  incelemesinde bulundu, PR #145'te ertelendi.
- Karar (kullanici, 2026-12-24): sozlesmede nullable beyan. Backend'in null
  alani hic yazmamasi secenegi elendi: API davranisini degistirir ve satisi
  null yazan diger uclardan ayirir.
- Degisiklik: Satis (belgeNo, musteriId, indirimGerekcesi,
  fiyatOnayKullaniciId, tersSatisId, tamamlanmaZamaniUtc, iptalZamaniUtc,
  tersZamaniUtc) ve SatisKalemiSonucu (iadeTupTuruId, listeBirimFiyati,
  iadeMarka, iadeKapasiteKg, degisimSonucu): 11 alan type: [..., "null"], 2
  $ref alani oneOf + null. Flutter tup_api ve admin-web client'lari generator
  ile yeniden uretildi. backend/src degismedi.
- Test-first kanit: SozlesmeSemasi gercek HTTP yanitini openapi.json bilesen
  semasiyla karsilastirir. PerakendeTaslak testi 13 alanin tumunu null
  dondurur; IadeliIndirimliSatis testi dolu hallerini dogrular; satis detay
  okuyan 3 zaman testi de ayni kontrolden gecer. Sozlesme degismeden 5
  kirmizi, ihlaller yalniz bu 13 alan; degisiklikten sonra yesil.
- Kirmizi gorulmeyen test: null_alan_test.dart'taki satis testi eski client'ta
  da gecerdi (Dart alanlari zaten nullable'di); yalniz regresyon kilididir.
- Inceleme sonrasi: SozlesmeSemasi beyan edilmemis alani da ihlal sayar.
  tersZamaniUtc gecici olarak sozlesmeden silinince kirmizi, geri alininca
  yesil.
- Kanit (odakli kapsam, yerel): SatisApiEntegrasyonTests 21/21, Mimari 83/83,
  dotnet format temiz, Release build 0 uyari 0 hata; contracts validate PASS,
  test 54/54; tup_api 10/10, flutter analyze ve dart format temiz; admin-web
  format, lint, typecheck, build temiz, test 4/4.
- Yerelde kosulmadi: Birim suite, Entegrasyon'un kalani, tup_mobile ve
  tup_desktop testleri, npm audit. Uygulanan ayri harness yok.
- Uyumluluk: tel uzerindeki JSON degismez. oasdiff 6 satis operasyonunda
  breaking bildirir (alanlar nullable oldu). admin-web tipleri T | null olur;
  Flutter alanlari zaten nullable'di, yalniz hashCode uretimi degisti.
- Risk: HIGH (dis API contract degisir). Rollback: commit revert; migration ve
  veri etkisi yok.
- Ayni PR'da kayit duzeltmesi: PR #145 review kaydinin riski HIGH yazildi
  (kullanici karari, diger oturumdan iletildi).
- Kanit (CI, 9f2afd7): 5/6 is yesil; Entegrasyon 1206/1206, Birim 595/595,
  Mimari 83/83. Kirmizi is OpenAPI contract: yalniz yazar disi onay adimi
  dustu; ayni isteki validate ve testler gecti. Atlanan npm audit yerelde
  kosuldu, 0 acik.
- Merge karari (kullanici, 2026-12-24): PR, onay kapisi kirmiziyken merge
  edildi; yazar disi GitHub onayi alinmadi.
- Acik (onceden var, ayri is): POST /api/v1/satislar, iadeTupTuruId satilan
  turle ayni verilince (tamamlama) veya katalogda yokken (taslak) 4xx yerine
  500 INTERNAL_ERROR doner.

### WORK_DONE | TBP-126 duzeltme: POS Turkce tutar girisi | 2026-12-24
- Dal: claude/exciting-leavitt-6aae40; PR: #146.
- Hata: POS masaustunde `1.000` girisi 1,00 TL okunuyordu; ekran ise bin
  lirayi `₺1.000` gosteriyor. `1.000,50` ve diger okunamayan girislerde birim
  fiyat/depozito eski degerinde, indirim/parcali odeme 0'da sessizce
  kaliyordu. API yakalayamaz: gonderilen `1.00` gecerli bicimdir. Kok neden:
  tek `paraCoz` hem kullanici girisini hem sunucu metnini cozuyordu.
- Insan karari (2026-12-24): uc haneli nokta gruplari binliktir (`1.000` =
  1000); `300.50` ondalik kalir; `0.500` ve `1,000` belirsiz sayilip
  reddedilir. Gecersiz giris alanda hata gosterir, Tamamla ve Taslak istegi
  gondermez. Bos birim fiyat gecersiz; bos depozito/indirim/odeme 0.
  Bastaki sifir yok sayilir (`01.000` = 1000): fiyat alani "0" ile acilir.
- Degisiklik (yalniz flutter/apps/tup_desktop): `paraCoz` kullanici girisi,
  `sunucuTutariCoz` ParaTutari metni icin ayrildi; PosEkrani alan hatasi ve
  gonderim kapisi. API sozlesmesi, backend ve uretilen client degismedi.
- Ayni yolda duzelen uc davranis: negatif acik bakiye 0 yerine isaretiyle
  gosterilir, okunamayan bakiye "okunamadı" yazar; `paraGoster` negatif
  kuruslu tutarda bir lira fazla gosteriyordu (-250,50 -> -251,50); gonderim
  surerken satis alanlari kilitlenir ve istek bir kez derlenir, boylece
  ekrandaki tutar, gonderilen govde ve ayni idempotency anahtariyla kuyruga
  giren govde ayni kalir (transaction std §9; insan karari 2026-12-24).
- Test-first kanit: duzeltmeden once 24 test kirmizi (14 pos_model, 10
  pos_ekrani); inceleme bulgulari icin 3 test daha kirmizi -> yesil. Son durum
  tup_desktop 83/83, flutter analyze 0 sorun, dart format temiz (206 dosya).
- Kosulmadi: diger Flutter paketleri, backend, contracts, admin-web (odakli
  kapsam, kullanici secimi). Ayri harness yok. Gercek uygulamada elle
  denenmedi; ekran davranisi widget testleriyle dogrulandi.
- Acik/deferred: POS dar pencerede tasiyor (varsayilan pencere 1280x720,
  yerlesim ~1340 ister; alan hatasi dugmeleri biraz daha asagi iter);
  Parcali'da girilen Cari tutar yontem Nakit'e donunce de musteri istiyor;
  tutar ust siniri yok (17+ hane); hata bandi alan duzelince degil sonraki
  gonderimde silinir.
- Rollback: commit revert; veri veya sozlesme gecisi yok.

### WORK_DONE | TBP-238 (test bakimi) | 2026-12-24
- Dal: `claude/angry-chatterjee-8efc41`. Yalniz
  factory/test/teslimat-hatti.test.mjs; uretim kodu degismedi.
- Belirti: TEST-TBP-238-LOCK-01 ilgisiz PR'larda seyrek kirmizi (son
  ornek PR #144, CI run 51636931853).
- Neden: test ilk staging dagitimindan sonra yalniz bir setImmediate
  bekliyordu; #stagingDogrula kilidi asenkron artefaktDogrula'dan sonra
  alir. Okuma gecikince kilidi ikinci dagitim aliyordu. Ilk dagitimin
  snapshot okumasi geciktirilince (1 ms) CI'daki yigin (kilitAl <-
  #kilitliDagitimCalistir <- #stagingDogrula), daha uzun gecikmede
  "Missing expected rejection" uretildi; sinir makineye gore degisir.
- Duzeltme: setImmediate kalkti; iki hat ayni tikte baslatilir. Durum
  ilk await'ten once okundugu icin ikisi de ADAY_HAZIR gorur, kilidi
  hangisi alirsa alsin digeri kilitAl'da RELEASE_DEPLOYMENT_LOCKED alir;
  sonunda tam bir dagitim basarilidir. Mevcut ikinciHat assertion'i
  aynen durur (kilit tutulurken durum kontrolu yolu). Teste 30 sn zaman
  asimi verildi: iki koruma birden bozulursa asili kalmak yerine duser.
- Onerilen stagingBasladi sinyali tek basina kullanilmadi: ikinci
  dagitim hep STAGING_DAGITILIYOR durum kontrolunde reddediliyor,
  kilitAl hic sinanmiyordu (kilitAl reddi kaldirilan kopyada 20/20 yesil).
- Kanit: 6 snapshot okumasi x 1/2/5/100/1000 ms gecikme 30/30 yesil;
  LOCK-01 40/40 tekrar yesil. Gecici kopyada dort mutant da LOCK-01'i
  5/5 dusurur (kilitAl reddi yok; ayni release'e kilit acik; yalniz ayni
  sahip reddedilir; durum kontrolu yok — sonuncuyu eski test
  kaciriyordu). factory `npm run check` cikis 0,
  `npm test` 349/349, skip 0 (yerel Node 26.13; CI Node 24).
- Kosulmadi: backend, flutter, admin-web, contracts, event-contracts
  (degisiklik factory testiyle sinirli).
- Tarama: factory/test altinda baska setImmediate yok. Kalan setTimeout
  beklemeleri kilit sirasi varsaymiyor (is-sahiplenme:586 bariyer yoklar;
  RECOVERY-01 100 ms heartbeat'i 150 ms bekler).
- Acik: ortam kilidinin farkli release'ler arasinda da reddettigi hicbir
  testte dogrudan sinanmiyor (onceden de yoktu, kapsam disi birakildi).
- Acik (diff disi): is-sahiplenme "eszamanli claim" testi yerel Windows'ta
  bir kez EPERM ile dustu; afterEach, worker kapanmadan gecici dizini
  siliyor. Ardindan uc tam kosu 349/349.
- Rollback: test dosyasi revert edilir; veri/runtime etkisi yok.

### WORK_DONE | TBP-126 duzeltme: POS dar pencere yerlesimi | 2026-12-24
- Dal: claude/sweet-turing-5059b7 (taban: PR #146 dali, 3c71994); PR: #150,
  main'e merge edildi (0642670).
- Hata: iki kart sabit 470 px oldugundan kalan genislik musteri kartina
  dusuyordu (1280'de 164 px); kart icerigi alta tasip "Satışı Tamamla"yi
  tiklama alaninin disina itiyordu. Segoe UI ile olcum: 1280x720'de dugme
  kartin 252-725 px altinda; 1366x768'de musteri seciliyken 118 px;
  1600x900'de depozito+indirim+uyari birlikteyken 35 px. Windows penceresi
  1280x720 dis olculudur, icerik alani yaklasik 1264x681.
- Insan karari (2026-12-24): kartlar daralir ve icerik kayar; en kucuk
  pencere boyutu eklenmez. Odakli test kapsami.
- Degisiklik (yalniz flutter/apps/tup_desktop): uc kart, 470 px sigmadiginda
  genisligi esit paylasir; 1586 px ve ustunde Figma 7:609 olculeri
  korunur. Musteri ve odeme karti icerigi kayar; uyari bandi ile iki dugme
  altta sabit kalir. Tur dugmeleri en cok 184 px yer kaplar, fazlasi kayar
  (yarim satir gorunur). Indirim alani satisi engellerse kart o alana kayar.
- Ayni ekranda iki hata: parcali Cari tutari yalniz yontem Parcali iken
  musteri ister; musteri aday listesi saydam Material icine alindi, ListTile
  murekkep uyarisi ve testteki gecici izin kalkti.
- Test-first kanit: 15 yeni testin 14'u ve izin kalkinca kirmizi olan 2
  mevcut test once kirmizi, sonra yesil; 1600x900 parcali odeme testi bastan
  yesildi, koruma icin eklendi. Yuzeyler: 1264x681, 1280x720, 1366x768,
  1600x900. Son durum tup_desktop 98/98, flutter analyze 0 sorun, dart format
  temiz (218 dosya).
- Gecici olcum (commit edilmedi, inceleme duzeltmelerinden once): Segoe UI ve
  test fontuyla 5 yuzey x 7 durum, 70/70 tasma yok ve dugme tiklanir.
- Kosulmadi: diger Flutter paketleri, backend, contracts, admin-web (odakli
  kapsam, kullanici secimi). Ayri harness yok. Windows uygulamasi derlenip
  elle denenmedi.
- Acik/deferred: 1280x720'de musteri seciliyken Genel Toplam gormek icin
  kart kaydirilir (tutar odeme kartinda da gorunur). Icerik alani yaklasik
  610 px'ten alcaksa yan menu tasar (satis dugmesi yine tiklanir); metin
  olcegi 2.0'da 13 px tasma var. Ikisi de bu degisiklikten once vardi.
- Rollback: commit revert; veri veya sozlesme gecisi yok.

### WORK_DONE | TBP-162 duzeltme: POS ag hatasinda satis kaybi | 2026-12-24
- Dal: claude/confident-pike-2ced78; PR: #151, #150'den sonra main'e merge
  edildi (38e6261). #150 olmadan uyari, musteri secili 1600x900
  pencerede tasar (tabanda 70, bu dalda 127 piksel); #150 ile tasma yok.
- Hata: ag hatasi alan satis iki yolda sessizce kayboluyordu. (1) Gonderim
  surerken "Cikis" acikti; ekran kapaninca `_gonder` `mounted` kontrolunde
  donuyor, kuyruga yazma ondan sonra geldigi icin zarf uretilmiyor, mesaj
  cikmiyordu. (2) `uretici.urete` firlatirsa hata yakalanmiyor, ekranda hicbir
  sey gorunmuyordu. Incelemede bulunan ucuncu yol: cikis baslayip sunucu
  yaniti beklenirken satis dugmeleri acikti, ayni kayip ters sirayla oluyordu.
- Kok neden: kuyruga yazma ekranin acik olmasina bagliydi ve gonderim ile
  cikis birbirini dislamiyordu.
- Insan karari (2026-12-24): gonderim surerken Cikis, cikis surerken satis
  dugmeleri kapali; ekran baska yolla kapanirsa zarf yine kuyruga yazilir.
  Yalniz arkada tamamlama secilmedi: `main.dart` PosEkrani'na `senkron`
  gecirmedigi icin bugunku masaustunde kuyruk devrede degil, tek koruma
  ekrandaki hata mesajidir.
- Degisiklik (yalniz flutter/apps/tup_desktop): `_mesgul` kilidi, `_cikisYap`,
  kuyruga yazmanin `mounted` kontrolunden once calismasi, yazim hatasinda
  "Satış kuyruğa alınamadı" / "Taslak kuyruğa alınamadı" uyarisi. Yazim
  hatasinda form ve idempotency anahtari korunur; zarf gonderilen anahtari ve
  govdeyi tasir, yeni anahtar uretilmez (§9). Ekran kapaliyken gosterilemeyen
  hata yutulmaz, yayilir. tup_auth, tup_sync, API sozlesmesi ve backend
  degismedi.
- Ayni yolda duzelen metin (insan karari 2026-12-24 ve 2026-12-25): sonucu
  bilinmeyen satista uyari "Satış tamamlanamadı: Sunucuya bağlanılamadı;
  yeniden deneyin." diyordu; satis islenmis olabilir ve bastan girilirse yeni
  anahtarla iki kez kaydolabilir. Artik yalniz 3xx/4xx yaniti ret sayilir;
  yanitsiz istek, cozumlenemeyen 2xx ve 5xx icin baslik "Satışın sonucu
  bilinmiyor" / "Taslağın sonucu bilinmiyor". Kuyruga alinamayan satis dahil
  bu uyarilar "Kayıt sunucuya işlenmiş olabilir; değiştirmeden ve ekrandan
  çıkmadan yeniden deneyin." der. SATIS_IDEMPOTENCY_CONFLICT (409) onceki
  gonderimin sunucuda kayitli oldugunu kanitlar; baslik "Önceki gönderim
  sunucuda kayıtlı" olur ve yeniden deneme onerilmez.
- Test-first kanit: yeni pos_satis_kaybi_test.dart, cikis gercek GirisKabugu +
  OturumYoneticisi uzerinden. Ilk 9 testin 8'i duzeltmeden once kirmizi;
  inceleme bulgulari icin 13 test daha kirmizi -> yesil. Kalan testler kilidin
  acilmasini, ayni karedeki cift dokunusu ve kesin reddi korur. Son durum
  26/26; tup_desktop 109/109, flutter analyze 0 sorun, dart format temiz (219
  dosya). #150 (aa13983) ile deneme birlesiminde kod cakismasi yok, 124/124;
  docs/status kayitlari cakisir.
- Kosulmadi: diger Flutter paketleri, backend, contracts, admin-web (odakli
  kapsam, kullanici secimi). Ayri harness yok. Gercek uygulamada elle
  denenmedi.
- Acik/deferred: masaustunde `senkron` baglantisi yok, ag hatasi kuyruga degil
  hata mesajina duser; istek surerken pencere veya uygulama kapatilirsa satis
  ne kuyrukta ne ekranda kalir (gonderimden once kalici kayit gerekir);
  uygulamada genel hata isleyicisi yok, kapali ekranda yayilan hata yalniz
  konsola duser (isleyici eklenirse SqliteException metni ve DioException
  nesnesi ham loglanmaz: govde, anahtar ve token tasiyabilir); ekran
  kapaliyken yazilan zarfin gonderimi bir sonraki senkrona kalir; sonucu
  bilinmeyen satis yeniden denenirken 401/403 gelirse uyari kesin ret der, ilk
  deneme islenmis olabilir; 409 uyarisi "kayıtları kontrol edin" der ama
  masaustunde satis listesi ekrani henuz yok; Cikis zaman asimina kadar (baglanti 5 sn + yanit
  3 sn) kapali kalabilir.
- Rollback: commit revert; veri veya sozlesme gecisi yok.

### WORK_DONE | TBP-126 / TBP-102 duzeltme: gecersiz tutar degeri 500 yerine 400 | 2026-12-24
- Dal: claude/interesting-bardeen-385bb0; PR #148 (squash a6ce0d4). Uzerine kuruldugu
  tutar bicimi duzeltmesi (PR #144) main'e girdi; #143, #144 ve #145
  sonrasi main bu dala alindi.
- Hata: sozlesme desenine uyan ama degeri gecersiz tutarlar 500 uretiyordu.
  (1) Satista negatif birimFiyat / listeBirimFiyati / depozitoBirimTutari,
  sifir veya negatif odeme ve gerekcesiz pozitif indirim domain'de kodsuz
  ArgumentException atiyor, SatisHatasi yalniz "KOD: mesaj" on ekini
  esliyordu. (2) 10^15 ve uzeri tutar numeric(19,4) sutununda PostgreSQL
  22003 uretiyor, hicbir uc yakalamiyordu. (3) Tek tek sinir icindeki
  tutarlarin satir tutari veya cari toplami da ayni sekilde tasabiliyordu.
- Degisiklik: isaret ve indirim gerekcesi kurallari SatisUclari girisinde
  denetlenir; ParaCoz |tutar| < 10^15 ister (para alan dort uc);
  completeSale, completeDraftSale ve postCustomerCariHareket yalniz
  SqlState 22003'u yakalar. Hepsi 400 VALIDATION_FAILED: negatif indirim ve
  cari hareketin var olan davranisi. 22003 dali uyari logu yazar (uc adi +
  tenantId + traceId; tutar ve musteri kimligi yok).
- ArgumentException topluca 400'e cevrilmedi: stok, kasa ve belge no
  adaptorlerinin ic hatalarini gizlerdi. Beklenmeyen veritabani kisiti
  hatasinin 500 kaldigi testli.
- Insan kararlari (2026-12-24): yanit 400; ust sinir yalniz API'de,
  contracts/openapi.json ve client'lar degismez; test kapsami odakli.
- Invariant: INV-FIN-001, INV-FIN-003. Reddedilen istekte satis, cari ve
  kasa kaydi yok, stok degismemis; idempotency anahtari harcanmiyor.
- Test-first kanit: duzeltmeden once satista iki modda (taslak / dogrudan)
  testin ilk halindeki 12/12 girdi, cari ve kredi sartinda 2/2 girdi ve iki
  birikimli toplam testi 500; sonra gerekce girdileri 500 -> hepsi 400.
  Ilk halde buyuk-indirim girdisi gerekcesizdi; commit'teki gerekceli hali
  eski kodda 500 degil 422 SATIS_INDIRIM verir.
- Inceleme 2. turundan sonra: uyari logunda tenantId testi once kirmizi,
  sonra yesil. /tamamla'da gerekceli indirimin 200 aldigi test eski kodda da
  yesildir; uc her pozitif indirimi reddedecek sekilde bozulunca kirildigi
  gorulerek dogrulandi.
- Kanit (odakli kapsam, yerel): SatisApi 23/23, MusteriCariApi 23/23, bicim
  22/22, Birim 595/595, Mimari 83/83, dotnet format temiz, Release build
  0 hata 0 uyari. Main birlesiminden sonra ayni kapsam yeniden kosuldu:
  SatisApi 26/26, MusteriCariApi 26/26, digerleri ayni.
- Kanit (CI, 3b62142): 6/6 is yesil; Entegrasyon 1221/1221, Birim 595/595,
  Mimari 83/83. Yerelde yalniz odakli kapsam kosuldu.
- Davranis farki: zaten reddedilen bazi isteklerin kodu degisti. Gerekceli
  10^15 ve uzeri indirim 422 -> 400; limitli musteride 10^15 ve uzeri BORC
  409 -> 400. Tutar denetimi artik durum denetiminden once calisir: gecersiz
  indirim tamamlanmis satisin /tamamla'sinda 409 -> 400, olmayan satista
  404 -> 400; gecersiz tutar kullanilmis anahtarla satista 409 -> 400 (bu uc
  durum kod okunarak bulundu, ayrica testli degil).
- Acik risk (onceden var): birikimli rapor toplamlari yalniz buyur.
  10^15'e yakin tek hatali kayit, o musterinin sonraki BORC'larini veya o
  gunun satislarini reddettirir; ters kayit toplami dusurmez ve
  reverseCustomerCariHareket'in kendisi tasarsa 500 kalir. gun_sonu
  tutarlari numeric(14,2) oldugundan 10^12 ustu nakit gun sonunda tasabilir
  (kod okunarak bulundu). Kalici cozum daha dusuk bir is siniridir:
  SPEC_REQUIRED.
- Kapsam disi, onceden var (kod okunarak bulundu, kosulmadi): tutar disi
  gecersiz girdiler satista hala 500 uretir; bosIadeMiktari > miktar, iade
  adedi olmadan iadeTupTuruId, bos GUID kimlikler, ayni arac ve musteri
  lokasyonu, null kalem veya odeme satiri.
- Rollback: commit revert; migration ve veri degisikligi yok.
- Siradaki is secilmedi.

### WORK_DONE | TBP-126 duzeltme: POS satisinda kasa baglami | 2026-12-25
- Dal/taban: claude/jovial-raman-e9032e, main a6ce0d4 (#148 ve #151
  dahil); PR: #155, main'e merge edildi (9bdcfa8).
- Hata: masaustu POS'un completeSale govdesi kasaId, subeId ve (musteri
  secilse bile lokasyonu yoksa) musteriLokasyonId tasimiyordu; nakit, kart ve
  banka satisi sunucuda 400 VALIDATION_FAILED aliyordu. Gecici widget
  testiyle dogrulandi (6/6 senaryo eksik); sunucu yarisi
  SatisTamamlama_KasaContextYok_400Dogrulama ile kanitli. Eski POS testleri
  sahte sunucu kurali bilmedigi icin yakalamiyordu.
- Kullanici kararlari (2026-12-25): (1) kasa/sube yeni salt-okunur
  GET /api/v1/kasalar ucundan ogrenilir; (2) POS musterisiz satisi
  tamamlamaz, taslak serbest; stok modeli ve sozlesmenin zorunlu alanlari
  degismez; (3) ana veri olusturma akislari ayri is paketi (asagidaki
  QUESTION); (4) test kapsami odakli.
- Sozlesme: listKasalar + Kasa semasi (yalniz ekleme; kirici degisiklik
  kontrolu bos). Pilot matrise satis-kasalar davranisi; Flutter ve admin-web
  istemcileri betikle yeniden uretildi.
- Backend: PosUclari.KasalarAsync — aktif kasalar, sube adiyla, sayfali,
  no-store. Uc katmani yalniz okur (SOT-ACC-002, SOT-OPS); sahip dogrulamasi
  KasaBaglamCozAsync'te kalir.
- POS: tek kasa otomatik secilir, birden coksa secilir; basliktaki sabit
  "Merkez Şube • Kasa 01" yerine secili kasa gorunur. Cari disi odeme varsa
  kasaId+subeId gider, tamamen Cari satista gitmez. Musteri, musteri
  lokasyonu veya kasa eksikse istek gonderilmez. Lokasyonlarin tum sayfalari
  okunur (onceden ilk 100; fazlasi musteriyi lokasyonsuz gosterirdi).
- INV: INV-FIN-003 (kasa etkisi satisla ayni tx, degismedi), INV-STK-001/003
  (iki uclu teslim, degismedi), INV-TEN (tenant basina kasa listesi testi).
- Test-first kanit: PosLookup_Kasalar_* (3) ve
  PosLookup_KasalardanAlinanBaglamla_NakitSatisTamamlanir once 404 ile
  kirmizi; POS'ta 21 test once kirmizi. Sahte sunucu zorunlu alanlari
  contracts/openapi.json'dan okur, sozlesmede yalniz aciklama olan kasa
  kosulunu ayrica uygular. Mutasyon: Cari artiginin odemeye sizmasi ve yalniz
  ilk lokasyon sayfasi testleri dusuruyor.
- Dogrulama (odakli): flutter/ dizininden tup_desktop 139/139, tup_api 10/10,
  flutter analyze 0 sorun, dart format temiz; SatisApiEntegrasyonTests 25/25,
  MimariTests 83/83, dotnet format temiz, Release build 0/0; contracts
  validate PASS, 54/54; admin-web typecheck, lint, format temiz, 4/4.
- #148 main'e girince dal birlestirildi; cakisma yalniz docs/status
  kayitlarindaydi. Sonrasinda yeniden kosulan: SatisApiEntegrasyonTests
  32/32, MusteriCariApi ve ParaTutariBicim 48/48, MimariTests 83/83, dotnet
  format temiz, Release build 0/0. flutter, contracts ve admin-web dosyalari
  birlestirmede degismedi, yeniden kosulmadi.
- Kosulmadi: diger backend entegrasyon ve birim testleri, tup_mobile,
  tup_auth, tup_sync, event-contracts, factory, admin-web build. Ayri harness
  yok. Gercek uygulamada elle denenmedi.
- Test degisikligi: "parcali Cari tutari yalniz Parcali yonteminde musteri
  ister" kaldirildi (musteri artik her satista zorunlu); yerine musterisiz
  satis engeli ve Cari artiginin Nakit satisa karismamasi testleri geldi.
- Acik riskler: sube yetkisi uygulanmadigindan (TBP-78) kullanici isletmenin
  tum aktif kasalarini gorur; lokasyonlar acilista bir kez okunur, sonradan
  eklenen lokasyon ekran yeniden acilinca gorunur; cok musterili tenant'ta
  acilis 100'erlik ardisik istekler kadar uzar (olculmedi).
- Cakisma: claude/wizardly-ellis-f05d59 (TBP-162, commit edilmemis) ayni POS
  dosyasina dokunuyor ve yeni testleri musterisiz nakit satis tamamliyor;
  sonra giren dal bu testlere musteri secimi eklemeli.
- Rollback: commit revert; migration ve veri gecisi yok. Yeni POS eski
  sunucuyla calismaz (kasalar ucu 404, ekran yukleme hatasi gosterir); once
  backend yayimlanir.

### QUESTION (SPEC_REQUIRED) | Tenant ana verisi olusturma akislari | 2026-12-25
- Bulgu: uretim kodunda (backend/src) isletme, sube, kasa, arac ve stok
  lokasyonu (depo/arac/musteri) olusturan bir cagri veya HTTP ucu yok; bu
  kayitlari yalniz testler kuruyor. KasaServisi.KasaTanimlaAsync'i cagiran
  yok.
- Etki: POS duzeltmesinden sonra da satis yalniz bu kayitlari elle yuklenmis
  tenant'ta tamamlanir; yeni eklenen musterinin stok lokasyonu olmadigindan
  POS "Müşteri için stok lokasyonu tanımlı değil." der.
- Karar gereken: kayitlari kim, hangi yetkiyle, hangi yuzeyden olusturur;
  musteri stok lokasyonu musteriyle birlikte mi acilir (Customers ->
  Inventory sozlesmesi); musterisiz perakende satis ileride desteklenecek mi.
- Kabul maddesi onerisi: POS acikken eklenen musteri, ekran yeniden acilmadan
  satilabilir.
- Kullanici karari (2026-12-25): ayri is paketi. TBP numarasi atanmadi.
- YANIT (2026-12-25): kararlar kullanicidan alindi. Is paketi taslagi:
  docs/status/tasks/tenant-ana-verisi-plan.md (TBP-96 duzeltme, TBP-78 dar
  dilim, TBP-187 ilk dilim, TBP-192, TBP-193 ilk dilim). Paket onayi bekliyor,
  kod yazilmadi.

### WORK_DONE | TBP-126 duzeltme: gecersiz satis referanslari 500 yerine 4xx | 2026-12-24
- Dal: claude/gallant-wing-f77fb4; PR #156 (squash b9077da). PR #148 dalinin
  ucunda (ce92ef7) gelistirildi; #148 ve #155 merge edilince main 9bdcfa8
  uzerine alindi.
  Cakisma yalniz docs/status kayitlarindaydi, backend yamasi degismedi.
- Hata: istemcinin verdigi kimlikler 500 INTERNAL_ERROR uretiyordu.
  (1) Bos iadede iadeTupTuruId satilan tupTuruId ile ayni yazilinca
  SatisKalemi.DegisimKarariYaz kodsuz ArgumentException atiyordu; ayni
  turle kaydedilmis taslagin /tamamla'si da ayni hatayi veriyordu.
  (2) Kayitta olmayan iadeTupTuruId, tupTuruId ve musteriId PostgreSQL
  23503 uretiyor, SatisHatasi eslemiyordu. (3) Iade adedi olmadan gelen
  iadeTupTuruId ve bos GUID gelen iadeTupTuruId / tupTuruId / musteriId
  domain'de kodsuz istisnaya dusuyordu.
- Degisiklik: (1) ayni tur acikca yazilmissa ayni-tur iade sayilir ve karar
  yazilirken iade_tup_turu_id bosaltilir (ck_skalem_degisim bunu ister);
  istek ozeti degismez, replay korunur (kod okunarak dogrulandi, testi yok).
  (2) Yalniz uc FK 422'ye eslenir:
  fk_skalem_iade_tup_turu -> SATIS_DEGISIM, fk_skalem_tup_turu ->
  SATIS_KALEM, fk_satis_musteri -> SATIS_CARI. Baska FK ihlali 500 kalir.
  (3) SatisUclari girisinde 400 VALIDATION_FAILED.
- Insan kararlari (2026-12-24): ayni tur kabul edilir; kapsam uc referans +
  iade turu alani, incelemeden sonra bos GUID tupTuruId / musteriId de
  eklendi (400); kayitta olmayan referans mevcut 422 kodlari; test kapsami
  odakli; taban PR #148 dali.
- Sozlesme: degismedi. Uc kod completeSale'in x-error-codes 422 listesinde
  zaten vardi; ayni turun kabulu openapi'deki "verilmezse tupTuruId ile ayni
  sayilir" ifadesine dayanir. Client'lar yeniden uretilmedi.
- Kimlikler: INV-STK-005, INV-FIN-003, INV-FIN-004, SOT-SAL-001, SOT-CYL-002.
  Reddedilen istekte satis, cari, kasa ve stok hareketi kaydi yok, aractaki
  dolu bakiye degismemis (testli). Idempotency anahtarinin harcanmadigi
  yalniz bilinmeyen iade turunde testli.
- Test-first kanit: duzeltmeden once ayni tur (dogrudan / taslaktan), uc
  bilinmeyen referans ve bes alan hatasi (taslak / tamamlama) hep 500; birim
  testi de kirmizi. Sonra hepsi yesil. "Beklenmeyen FK 500 kalir" testi eski
  kodda da yesildir; esleme butun FK'lari kapsayacak sekilde bozulunca
  kirildigi gorulerek dogrulandi.
- Kanit (odakli kapsam, yerel, main 9bdcfa8 uzerinde): SatisApi 39/39 (PR
  #149'un sema dogrulamasi dahil), SatisVeritabani 55/55, Birim 596/596,
  Mimari 83/83, dotnet format temiz, Release build 0 hata 0 uyari.
- Ayni PR'da kayit duzeltmesi: PR #149 (kullanici karari, diger oturumdan
  iletildi) ve PR #148 (CI kapisi kapandi) kayitlari ACCEPTED yapildi.
- Kanit (CI, 53c0329): 6/6 is yesil; Entegrasyon 1232/1232, Birim 596/596,
  Mimari 83/83. Yerelde yalniz odakli kapsam kosuldu.
- Kapsam disi, onceden var (kod okunarak bulundu, kosulmadi): satista
  bosIadeMiktari > miktar, bos GUID lokasyon / fiyatOnayKullaniciId, ayni
  arac ve musteri lokasyonu, null kalem veya odeme satiri hala 500 uretir.
  STOK_LOKASYON ve STOK_YETERSIZ 422 doner ama iki ucun x-error-codes
  listesinde yoktur.
- Rollback: commit revert; migration ve veri degisikligi yok. Ayni turle
  tamamlanan satirlar iade_tup_turu_id'si bos ayni-tur iade olarak kalir,
  eski kodla da gecerlidir.
- Siradaki is secilmedi.

## QUESTION — TBP-162 masaustu POS'u cevrimdisi kuyruga baglama (2026-12-25) — SPEC_REQUIRED

Kapsam incelemesi; kod yazilmadi, test kosulmadi. Taban: PR #151 dali
(`12bac64`). `main.dart`'a `senkron` gecirmek tek basina satisi korumaz;
asagidaki sozlesme ve is kararlari eksik.

Eksik on kosullar (koddan dogrulandi):

1. Senkron ucu yok: `contracts/openapi.json`'daki 40 path'te senkron veya
   cihaz ucu yok; `SenkronKomutAlimi` host'ta kayitli degil (`Program.cs`
   yalniz Sync migration'larini baglar).
2. `satis-tamamla` / `satis-taslak-olustur` cozumleyicisi yok. Cozumleyici
   yokken alim zarfa `KabulEdildi` doner, satis olusmaz; uc cozumleyicisiz
   acilirsa istemci kaydedilmemis satisi kabul edilmis gorur.
3. Cihaz kimligi: `Cihaz.Id` Licensing'de sunucuda uretilir, kayit/aktivasyon
   ucu yok. Istemcide uretilen uuid lisans denetiminde `DEV_REVOKED` ile
   terminal ret alir. Kim aktive eder, limit asiminda ne olur: is karari.
4. Tenant beyani: istemciye tenant kimligi veren yanit yok;
   `OturumUclari.MevcutOturum` yorumu bunu bilincli karar olarak yaziyor.

Kuyruk acilmadan kapanmasi gereken davranislar:

5. `EndpointYokSyncGonderici` ile koordinator calisirsa her tur
   `denemeSayisi` artar; 5'te zarf bir daha denenmez ve sayaci sifirlayan
   yol yok. Uc gelene kadar `koordinator` null kalmali.
6. `gonderimKuyrugu` (tenant, cihaz) ile suzer, actor ile suzmez; sunucu
   actor != oturum sahibi zarfi `YETKI` ile reddeder. Vardiya degisince onceki
   kasiyerin satislari reddedilir.
7. Conflict Review "Tekrar dene" yeni idempotency anahtari uretir (sozlesme
   §6). Cevrimici denemesi islenmis olabilecek satista bu ikinci satis demektir.
8. Gonderim oncesi kalici kayit gerekli (istek surerken uygulama kapanirsa
   anahtar ve govde yalniz bellektedir), ama bu kayit zarf olamaz: her
   cevrimici satis cihaz sirasi tuketir, sunucu bosluk bildirir, koordinator
   terminal zarfi `KAYIP_KOMUT` sayar.
9. Masaustunde Senkron/Conflict Review ekrani yok (yalniz tup_mobile'da); POS
   metni kullaniciyi olmayan ekrana yonlendiriyor (INV-OFF-004).
10. Satis zamani sunucu saatidir; gec senkron olan satis senkron gununun
    kasasina ve raporuna duser. Is karari.

Ayri hata (kapsam disi, satis govdesini etkiler): `completeSale`, taslak
olmayan satista `musteriLokasyonId`'yi, Cari disi odemede `kasaId`+`subeId`'yi
zorunlu tutar (400). Masaustu POS `kasaId`/`subeId` gondermiyor, musterisiz
satista `musteriLokasyonId` bos kaliyor; nakit/kart/banka satisi cevrimici de
tamamlanamaz. Widget testleri sahte API kullandigi icin yakalamiyor.

Yon secenekleri (insan karari bekliyor):

- A (oneri): kuyruk kapali kalir; POS istegi gondermeden once anahtar ve
  govdeyi cihaza yazar, yeniden acilinca ayni istegi `completeSale` ile tekrar
  sunar. Sunucu ayni anahtari replay eder; yeni sozlesme, tenant veya cihaz
  kimligi gerekmez. INV-OFF-002 yorumu insan onayi ister: kayit, cevrimici
  komutun yeniden denemesi sayilir, offline komut degil.
- B: yalniz 1-4 ve 6-10 icin is paketleri acilir; bugun kod yok.
- C: kuyruk yerel uretilmis kimliklerle bugun acilir. Onerilmez: 3, 5, 6, 7.

Insan karari (2026-12-25): A secildi. Kuyruk kapali kalir; gonderim oncesi
kayit cevrimici komutun yeniden denemesidir, offline zarf degildir. 1-4 ve
6-10 acik kalir. Uygulama plani ayrica onaya sunuldu.

### WORK_DONE | TBP-162: POS gonderim oncesi kayit | 2026-12-25
- Dal: claude/wizardly-ellis-f05d59, taban main `9bdcfa8`; PR: #157, main'e
  merge edildi (59e19ec). Kapsam: yukaridaki QUESTION kaydinin A karari; plan
  ve odakli test kapsami insan onayli.
- Davranis: masaustu POS `completeSale` istegini gondermeden once idempotency
  anahtarini ve govdeyi cihaza yazar; yazamazsa istegi gondermez. 2xx ve ilk
  gonderimin reddi (3xx/4xx) kaydi siler. Ag hatasi, 5xx ve cozumlenemeyen 2xx
  sonrasi satis formdan "Sonucu bilinmeyen satış" kartina gecer ve uygulama
  yeniden acilinca da gorunur. "Yeniden gönder" ayni anahtar ve govdeyi yollar;
  bu denemenin reddi kaydi silmez. "Kaydı kapat" onay ister, satiri silmez,
  kapatma zamanini yazar. Kart acikken yeni satis ve taslak gonderilmez.
- Kayit kullaniciya baglidir; baska kasiyer yalniz boyle bir kaydin var
  oldugunu gorur. Oturum sahibi veya cihaz kaydi okunamazsa POS acilmaz,
  yeniden denenebilir.
- Yeniden gonderilen satis sunucuda IPTAL/TERS ise "Satış tamamlandı" yerine
  iptal edildigi yazilir (sunucu ayni anahtarda kaydin bugunku halini doner).
- Degisen yerler: `tup_database` (yeni `bekleyen_gonderimler` tablosu, kullanici
  basina tek acik kayit index'i, `BekleyenGonderimDeposu`, v5 -> v6 yalniz
  ekleyen migration; index'ler IF NOT EXISTS), `tup_desktop` (`main.dart`,
  `pos_ekrani.dart`, `path_provider` ve `tup_database` bagimliligi). Backend,
  contracts ve `tup_sync` degismedi; `senkron` bagli degil. `pubspec.lock`
  degismedi.
- INV: INV-OFF-002 (insan karari: kayit cevrimici istegin tekraridir, offline
  komut degildir), INV-OFF-004 (belirsiz sonuc gorunur kalir), §9 (ayni intent
  ayni anahtar).
- Test-first kanit: once kirmizi, sonra yesil. `tup_desktop` 164/164,
  `tup_database` 49/49, `flutter analyze` 0 sorun, `dart format` temiz (223
  dosya), `flutter pub get --enforce-lockfile` temiz.
- Gercek uygulama (Windows, debug, sahte yerel sunucu): istek surerken surec
  olduruldu, kayit SQLite'ta gonderilen anahtar ve govdeyle kaldi; yeniden
  acilista kart geldi, "Yeniden gönder" bayt duzeyinde ayni istegi yolladi,
  basari sonrasi kayit silindi ve ucuncu acilista kart yoktu. Deneme gecici
  surucuyle ve gecici veri dizininde yapildi; surucu depoda degildir.
- Kosulmadi: diger Flutter paketleri, `tup_mobile`, backend, contracts,
  admin-web (odakli kapsam, kullanici secimi). Ayri harness yok. Gercek backend
  ile uctan uca ve macOS'ta denenmedi.
- Acik riskler: (1) sunucuya hic ulasmamis satis sonradan gonderilirse satis
  zamani gonderim gunudur ve o gunun kasasina yazilir; sure siniri yok.
  (2) `tup_yerel.db` sifresizdir: musteri kimligi, tutar ve indirim gerekcesi
  tasir, token tasimaz. Kapatilan kayitlar icin temizleme suresi yok.
  (3) Uygulamada tek ornek korumasi yok; iki pencere ayni anda gonderirse ilk
  gonderimde 409 alan pencere POS yeniden acilana kadar satis gonderemez (cift
  satis uretmez). (4) Yazdigi halde hata donen yerel yazimda kart kapatilinca
  ayni kilit olusur; gercekci tetikleyici bulunamadi. (5) Tup turu, lokasyon
  veya kasa listesi yuklenemezse POS acilmaz ve bekleyen satis karti gorunmez;
  kayit cihazda durur, "Yeniden dene" basarili olunca kart gelir.
- PR #155 (kasa/sube/musteri lokasyonu) once merge edildi; bu dal onun uzerine
  tasindi ve cakismalar burada cozuldu. Cihazdaki kayit kasa, sube ve musteri
  lokasyonunu da tasir; satis testleri artik musteri secer. Kapat-ac denemesi
  bu tasimadan once yapildi, sonrasinda tekrarlanmadi.
- Gelistirme notu: bu worktree'nin yolu uzun oldugundan Windows derlemesi 260
  karakter sinirina takilir; kisa yoldan (`subst`) derlenir.
- Rollback: commit revert. v6 dosyasini eski surum acarsa Drift surum
  dususunu reddedebilir; masaustu bu dosyayi ilk kez kullandigi icin
  yayimlanmis eski surum yoktur.
- Kapanis duzeltmesi (merge sonrasi, dal claude/tbp-162-pos-kayit-kapanis):
  yeniden gonderimde `KASA_YOK`/`KASA_UYGUNSUZ` mesaji "başka bir kasa seçin"
  diyordu; kayittaki istek degismedigi icin ise yaramaz. Artik kayittaki
  kasanin kullanilamadigini, secimin kaydi degistirmeyecegini ve kayitlarda
  satis yoksa kaydin kapatilip bastan girilecegini yazar; ilk gonderimin
  mesaji ayni. Iki kasali yeni test, sonradan secilen kasa ve yeni
  sepetin kayittaki istegi degistirmedigini kanitlar: gecici mutasyonda (ekran
  kasasi govdeye yazildi) kirmizi, gercek kodda yesil. `tup_desktop` 166/166,
  `flutter analyze` 0 sorun, `dart format` temiz (227 dosya). `tup_database`
  degismedi, testleri yeniden kosulmadi.
- Siradaki is secilmedi.

### WORK_DONE | TBP-126 duzeltme: satista kalan gecersiz girdi 500'leri 400 | 2026-12-25
- Dal: claude/lucid-mcclintock-621715. PR #148 ve #156 main'e girince
  b9077da uzerinde yazildi, sonra 59e19ec uzerine alindi (PR #157 yalniz
  flutter ve docs/status degistirir). PR: #161, main'e merge edildi
  (0ff3cba).
- Hata: completeSale ve completeDraftSale su girdilerde 500 INTERNAL_ERROR
  uretiyordu: bos GUID aracLokasyonId, musteriLokasyonId,
  fiyatOnayKullaniciId; arac ve musteri lokasyonunun ayni olmasi. Yalniz
  completeSale'in tasidigi satirlarda ayrica bosIadeMiktari > miktar ve null
  kalem veya odeme satiri. Domain ve servis bunlari kodsuz
  ArgumentException ile, null satiri NullReferenceException ile reddediyordu.
- Degisiklik: denetim yalniz SatisUclari girisinde, hepsi 400
  VALIDATION_FAILED. SatisServisi, SatisKalemi ve SatisHatasi degismedi;
  kodsuz ic hata 500 kalir. Taslak olusturmada lokasyon zaten kullanilmaz,
  bozuk lokasyonlu taslak 201 almaya devam eder (testli).
- Sozlesme (x-error-codes, davranis degismedi): iki ucun 422 listesine
  STOK_LOKASYON, STOK_YON, STOK_YETERSIZ; completeSale 422 listesine
  SATIS_ANAHTAR_REZERVE eklendi. KREDI_LIMIT_ASIMI iki ucta 422'den 409'a
  tasindi; backend zaten 409 donuyordu. oasdiff bos rapor verdi: degisiklik
  breaking sayilmiyor. POS kodu HTTP durumundan degil hata kodundan okur.
  completeSale aciklamasindaki "Is kurali reddi 422 doner" cumlesi kredi
  limiti icin artik eksik; duzeltmek iki istemciyi yeniden uretmeyi ister,
  bu ise alinmadi.
- Insan kararlari (2026-12-25): hepsi 400; dort eksik kod eklenir; test
  kapsami odakli; iki on is main'e girince baslanir. KREDI_LIMIT_ASIMI
  tasimasi once kapsam disiydi, kullanici ayni gun baska oturumda ekledi.
- Kimlikler: INV-STK-005, INV-FIN-003, INV-FIN-004, SOT-SAL-001. Reddedilen
  istekte satis, cari, kasa ve stok hareketi kaydi yok, aractaki dolu bakiye
  ayni; /tamamla reddinde kayit Taslak kalir (testli).
- Test-first kanit: duzeltmeden once yeni 10 testin 8'i kirmizi; her girdi
  500 dondu, eksik ya da yanlis durumdaki kodlar sozlesme denetiminde
  goruldu. Bastan yesil olan ikisi mevcut davranisi korur: iade adedi satilan
  kadar ve bozuk lokasyonlu taslak.
- Kanit: odakli kapsam, yerel, b9077da uzerinde: SatisApi + SatisVeritabani
  104/104, Birim 596/596, Mimari 83/83, contracts validate PASS ve npm test
  54/54, dotnet format temiz, Release build 0 hata 0 uyari.
  59e19ec uzerinde tekrar: SatisApi 49/49, format ve Release build temiz.
- Yerelde kosulmadi: diger entegrasyon testleri, Flutter, admin-web; hepsi
  PR #161'in CI'inda gecti (Entegrasyon 1242/1242). CI istemcileri yeniden
  uretip fark bulmadi.
- Davranis farki: tamamlanmis satisin ayni Idempotency-Key ile, lokasyonu
  bozuk tekrari onceden kayitli satisi donduruyordu, artik 400 alir. Kod
  okumasi, testi yok.
- Kapsam disi, onceden var, hala 500 (gecici testle olculdu, test silindi):
  indirimGerekcesi icinde NUL karakteri (completeSale'de olculdu, /tamamla
  kod okumasina gore ayni) ve /ters ucunda bos GUID fiyatOnayKullaniciId.
- Kapsam disi, yalniz kod okumasi: SATIS_DURUM completeSale'in 422 listesinde
  yazili ama bu uc onu uretemez. GUN_KAPALI iki listede de yok; gun kapatma
  ucu bugun API'de olmadigi icin tetiklenemez. Taslak anahtari ayni govdeyle
  tamamlamada kullanilirsa (yalniz Cari odeme) yanit TASLAK donebilir.
- Rollback: commit revert; migration ve veri degisikligi yok.
- Siradaki is secilmedi.

### WORK_DONE | TBP-126 duzeltme: POS'ta gerekcesiz indirimli taslak | 2026-12-25
- Dal/taban: claude/tbp-126-taslak-indirim-gerekcesi, main 44e8ad9. PR: #163,
  main'e merge edildi (fe82243).
- Hata: "Taslağa Kaydet" indirim gerekcesini denetlemiyordu. Sunucu pozitif
  indirimde 1-200 karakter gerekce ister, taslak dahil (SatisUclari.IndirimCoz);
  kasiyer nedeni soylemeyen bir dogrulama hatasi goruyordu.
- Duzeltme: tamamlamadaki gerekce kapisi _indirimEngeli'ne ayrildi, taslak
  yolunda da calisir. Istek gitmez, "İndirim için gerekçe girin." gorunur ve
  gerekce alani gorunur alana kaydirilir. Yeni business rule yok; sunucu ve
  sozlesme degismedi. Tamamlamadaki kapi sirasi ayni.
- Dosyalar: flutter/apps/tup_desktop/lib/pos/pos_ekrani.dart,
  flutter/apps/tup_desktop/test/pos_ekrani_test.dart.
- Test-first kanit: "gerekcesiz indirimli taslak gonderilmez, gerekce istenir"
  once kirmizi (POST /api/v1/satislar gidiyordu), sonra yesil. Yalniz bosluk
  gerekce sayilmaz; gerekce yazilinca taslak 10.00 indirim ve gerekceyle gider.
  Dar pencerede alanin gorunur olmasi ayri testte; kaydirma kaldirilinca
  kirmizi oluyor.
- Kapsam karari (kullanici, 2026-12-25): odakli. tup_desktop 166/166, #161 ve
  #162 main'den alindiktan sonra 168/168; flutter analyze ve dart format temiz.
  Backend, contracts, admin-web, tup_api ve tup_mobile yerelde kosulmadi, PR
  #163'un CI'inda gecti; ilgili harness yok. Uygulamada elle denenmedi.
- Risk: LOW (yalniz istemci on denetimi; stok, finans ve idempotency yolu
  degismedi).
- Acik: gerekce alaninda 200 karakter siniri yok; daha uzun gerekce taslakta
  da tamamlamada da sunucuda reddedilir (onceden var, bu isin disinda).
- Rollback: commit revert; veri ve sozlesme etkisi yok.
- Siradaki is secilmedi.

### WORK_DONE | infra: backend CI kapanis hatasi | 2026-12-25
- Dal/taban: claude/lucid-meninsky-b4c16f, main 02a5570. PR: #166, main'e
  merge edildi (0fb7615).
- Belirti: butun testler gectigi halde `[Test Collection Cleanup Failure
  (PostgreSql)] TaskCanceledException`, exit 1. Ornekler: run 51640694215
  (562aed5), 51743607745 (b9077da), 51748239172 1. deneme (5eadeb3),
  51751415297 1. deneme (TBP-184 dali). Son uc ornekte toplam sure - test
  suresi 102-103 sn.
- Kok neden: Testcontainers konteyneri ve volume'u tek `rm -f -v` istegiyle
  siler; Docker istemcisi 100 sn'de vazgecer (Docker.DotNet.Enhanced 4.3.3
  `ClientOptions.Timeout`). Test veritabanlari kosu boyunca biriktigi icin bu
  istek uzar.
- Yerel olcum (fiksturun postgres ayarlariyla, 200 bos veritabani, 61 bin
  dosya, 2,3 GB): istegin 2,35 sn'sinin 1,7'si volume silme, 0,7'si durdurma.
  CI log'unda evre kirilimi yok; orada yalniz toplam fark goruluyor.
- Kapsam: `PostgreSqlKonteyneri.cs` her testten sonra o testin
  veritabanlarini siler (koleksiyon tanimindaki xUnit kancasi). Production
  kodu, test assertion'i ve CI workflow'u degismedi.
- Test-first kanit: `PostgreSqlKonteyneriTests` once kirmizi (beklenen 0,
  gelen 1), sonra yesil.
- Dogrulama (yerel, kullanici secimi: dar + CI'da tam): odakli Entegrasyon
  145/145, Mimari 83/83, format temiz, Release build 0 uyari/0 hata. Iki
  konteynerin kapanisi 0,35 ve 0,49 sn.
- Yukaridaki 145 test fe82243 tabaninda kosuldu. 02a5570 tabaninda yeniden:
  build, format, Mimari 83/83, yeni test ve TBP-184 ile gelen/degisen iki
  rapor sinifi. Ilk kosu 40/43: `YoneticiDashboardApiEntegrasyonTests`
  icinde 2 test PostgreSQL'e baglanirken zaman asimina ugradi, 1 test 500
  aldi. Ayni 41 rapor testi kancali ve kancasiz yan yana ikiser kez
  yinelendi: dordu de 41/41, sureler esit. Ilk kosu baska bir oturumun test
  konteyneriyle cakismisti; neden buyuk olasilikla makine yuku, hata yeniden
  uretilemedigi icin kanitli degil.
- Kirmizi kaniti (gecici dosya, silindi): `Assert.Fail` exit 1; bozulan silme
  adimi da exit 1 (NpgsqlException), hata yutulmuyor. Inceleme duzeltmelerinden
  once kosuldu; kancanin kodu sonrasinda degismedi.
- CI (PR 166, run 51815612979, 3aabbe8): 6/6 is yesil; Entegrasyon
  1281/1281, Birim 601/601, Mimari 83/83. Entegrasyonun basindan sonuc
  satirina kadar gecen sure ile test suresi arasindaki fark (acilis dahil)
  3,7 sn; merge sonrasi main'de (run 51818160061, 0fb7615, 6/6) 6,0 sn. Ayni
  olcu 25 Aralik'taki diger kosularda: yesillerde 39-69 sn (bir kosuda 12),
  kapanis hatasi verenlerde 105 sn.
- Test suresi: PR'da 440, main'de 614 sn. Runner hizi oynuyor (ilgisiz Birim
  ve Mimari de main'de yavasti); benzer yavasliktaki kancasiz kosular
  479-559 sn. Yerel yan yana olcumde fark yok; CI'da birkac puanlik yavaslama
  dislanamadi.
- Kosulmadi: yerelde tam suit. Ayri harness yok. Hata aralikliydi; kanit iki
  CI kosusu ve kapanis payinin dusmesidir.
- Olasi yan kazanc (kanitlanmadi): run 51751415297 2. denemede
  `EszamanliErisimde_HavuzUstSiniriZorlanir` 53300 (baglanti siniri) ile
  dustu; onceki testlerin acik havuzlari artik her testten sonra kapanir.
- Risk: DROP basarisiz olursa ilgili test kirmizi olur (bilincli, retry yok).
- Rollback: commit revert.
- Siradaki is secilmedi.

### QUESTION (SPEC_REQUIRED) | TBP-185: tenant bildirim audit hedefi | 2026-12-26
- Celiski: bildirim sozlesmesi 5.4 bildirimin audit'lenmesini ister;
  CLAUDE.md bolum 11 tenant business audit hedefinin karara baglanmadigini ve
  Master DB'ye yazilamayacagini soyler.
- Kullanici karari (2026-12-26): simdilik bildirimin durum gecmisi Tenant
  DB'de tutulur; ayri audit yuzeyi tanimlanmaz.
- Karar gereken: tenant business audit'inin kalici hedefi ve sahibi.
- Etki: bu dilimi (olay altyapisi) engellemez; bildirim motoru dilimi bu
  gecici kararla ilerler.

### WORK_DONE | TBP-185 (1/2): olay altyapisi | 2026-12-26
- Dal: `feature/tbp-185-olay-altyapisi`. Kapsam kullanici karari (A):
  uygulama ici kanal, iki olay; vade, lisans, stok sayim farki, tercihler ve
  istemci ekranlari sonraya. TBP-185 kapanmadi; 2/2 bildirim motoru sirada.
- Degisiklik: `tup.teslimat_olay` ve `tup.gun_sonu_olay` append-only
  outbox'lari; `DeliveryAttemptFailed` ve `DayCloseDifferenceDetected`
  sozlesmeleri. Olay, kaynak state ile ayni transaction'da yazilir; replay
  olay uretmez. Payload yalniz ADR-014 ortak metadata'si (tutar/PII yok).
- Is yorumu: teslimat olayi terminal kapanista degil, kuryenin her basarisiz
  denemesinde olusur (ofis tekrar dene/kapat kararini verebilsin).
- INV/SOT: INV-TEN (kayit cagiranin tenant DB'sinde), INV-FIN (atomiklik,
  idempotency), SOT-NOT-001, SOT-ACC-002.
- Kosulan (kullanici secimi: degisen ve etkilenen): once kirmizi goruldu.
  Muhasebe DB 85/85; Teslimat DB 65/65 (50 + 15); rapor/migration/POS/senkron
  kumesi 132/133, dusen test kurulumu duzeltilince teslimat raporu sinifi
  34/34 (kumenin kalani yeniden kosulmadi); Mimari 83/83; event-contracts
  22/22 ve validate 11 olay; build ve format temiz.
- Degisen mevcut testler: migration gecmisi sayisi 24 -> 26 (fikstur yeni
  surume kadar kurar); eski semadan yukseltme testi, veriyi bugunku kod
  urettigi icin yalniz olay tablosunu onceden kurar.
- Kosulmadi: backend tam suit (CI'da kosacak). Uygulanabilir harness yok.
- Yayin sirasi: tenant migration'lari bu koddan ONCE uygulanir; aksi halde
  basarisiz teslimat bildirimi ve farkli cikan sayim 42P01 ile reddedilir
  (state kaybi yok). Kodda sema surumu korumasi yok.
- 2/2 icin kisitlar: tuketici "son gorulen zaman/kimlik" ile okumaz (gec
  commit olan satir atlanir), `message_id` uzerinden durable tuketim kaydiyla
  eslestirir; claim/retry durumu ayri tabloda durur.
- Rollback: kod revert edilir; tablolar ek oldugundan yerinde kalabilir.
- Siradaki is secilmedi.

### WORK_DONE | TBP-185 (2/2): bildirim motoru | 2026-12-30
- Dal: `feature/tbp-185-bildirim-motoru` (worktree `.worktrees/tbp-185-2`,
  `origin/main` e8a9f77 uzerinden). Kapsam kullanici karari: uygulama ici
  kanal, iki olay (DeliveryAttemptFailed, DayCloseDifferenceDetected),
  isletme bazinda tek alici; push/e-posta, tercihler, Susturuldu uretimi,
  lisans/vade olaylari ve istemci ekranlari kapsam disi.
- Yeni modul `backend/src/Moduller/Notifications/` (Domain + Altyapi):
  `Bildirim` aggregate'i teslim (Planlandi/Gonderiliyor/Iletildi/
  Susturuldu/Karantina) ve kullanici (Okunmadi/Okundu/AksiyonAlindi) state
  makinelerini tasir; serbest string/public setter yok.
- Migration `NotificationsMigrationAdimlari.BildirimAltyapisiSurumu`:
  `tup.bildirim` (uuid v7, `ux_bildirim_dedup` UNIQUE
  (kaynak_olay_id, alici_kimligi, kanal) = atomik dedup claim),
  `tup.bildirim_tuketim` (message_id kaynak, durum/deneme/kilit_zamani,
  son_hata), `tup.bildirim_durum_gecmisi` (append-only trigger'li gecici
  iz — QUESTION kaydi 2026-12-26; Tenant DB'de, ayri audit yuzeyi yok).
- `BildirimIsleyici`: watermark yok — aday secimi iki outbox uzerinden
  message_id eslestirmeli LEFT JOIN; claim `bildirim_tuketim` upsert'idir
  (atomik, durable). Claim sonrasi cokme lease dolunca yeniden sahiplenir
  (deneme++), `deneme > AzamiDeneme` RETRY_TUKENDI ile Karantina.
  Sablonsuz olay retry edilmez, BILDIRIM_OLAY_BILINMIYOR ile Karantina.
  Bildirim insert'i + tuketim Islendi ayni transaction'da; uygulama ici
  kanalda insert teslimin kendisidir (Planlandi->Gonderiliyor->Iletildi).
  Dedup cakismasi unique ihlal olarak tek mantiksal sonuc — ikinci kayit
  olusmaz. `BildirimIsleyiciServisi` API'de hosted; tum aktif tenant'lari
  server-side resolver ile gezer.
- Uclar (`BildirimUclari`, TenantOturumu politikasi): GET
  `/api/v1/bildirimler` (sayfali, okunmadi filtresi, uretilmeZamani,
  no-store); POST `/{id}/okundu` ve `/{id}/aksiyon` — yalniz
  kullanici_durumu yazar, kaynak domain state degismez; gecersiz gecis
  409 BILDIRIM_DURUM_GECERSIZ, capraz/yok 404 NOT_FOUND.
- Contract: `contracts/openapi.json` 3 operasyon + `Bildirim` semasi
  (x-idempotency-required:false + x-retry-semantics kararlari);
  `npm run validate` PASS; flutter ve admin-web client'lari regen
  edildi (elle duzeltme yok).
- INV/SOT: INV-TEN (tum tablolar Tenant DB; alanlar isletme kapsaminda;
  capraz erisim testi negatif kanit), INV-FIN (append-only gecmis,
  atomik claim), SOT-NOT-001 5.2-5.4.
- Kosulan (kullanici secimi: degisen ve etkilenen): Birim Notifications
  15/15; Entegrasyon Bildirim 14/14 (migration 3 tablo + trigger reddi,
  outbox->bildirim, replay tek kayit, iki tablo siralamasi, bilinmeyen
  olay Karantina, lease devralma, retry tukenme; API liste/damga/filtre,
  okundu/aksiyon gecis + 409, 404, capraz tenant, 401); Mimari 83/83;
  Release build 0/0; `dotnet format --verify-no-changes` temiz;
  contracts validate PASS.
- Kosulmadi: backend tam suit (CI'da kosacak); istemci tarafi
  (flutter analyze/test, admin-web lint/typecheck) — regen edilen
  client kodu derlenmedi. Uygulanabilir harness yok.
- Yayin sirasi: tenant migration'lari bu koddan ONCE uygulanir; aksi
  halde uclar ve isleyici 42P01 ile reddeder (state kaybi yok).
- Rollback: kod revert; tablolar ek oldugundan yerinde kalabilir.
- Siradaki is secilmedi.

### WORK_DONE | TBP-96 duzeltme (Paket A): musteri stok lokasyonu | 2026-12-30
- Dal: feature/tbp-96-musteri-lokasyonu; plan:
  docs/status/tasks/tenant-ana-verisi-plan.md Paket A. DAG kurali
  change-request kaydiyla karsilandi (tupbayi-review.md INSAN KARARI,
  2026-12-30).
- Sozlesme: `IStokLokasyonYazmaSozlesmesi` (Inventory/Sozlesmeler) —
  cagiranin DbConnection+DbTransaction'iyla calisir, sahip yazim;
  `StokLokasyonYazmaUyarlayici` (Inventory/Altyapi) ayni tx'e enlist
  olur; ikinci aktif lokasyon ux_lokasyon_musteri_aktif ihlaliyle
  cagirana duser (check-then-act yok).
- Akis: `createCustomer` (MusteriCariUclari) musteri + lokasyonu tek
  transaction'da yazar; lokasyon hatasi -> musteri de yazilmaz.
  Istek/yanit semasi degismedi; openapi regen yok.
- Migration: `20261231130000_MusteriLokasyonBackfill`
  (InventoryMigrationAdimlari) — aktif+lokasyonsuz musterilere tek
  aktif lokasyon; pasif ve mevcut lokasyonlara dokunmaz; ikinci kosu
  no-op. Sema degismez. Uretimde uygulanmasi Paket C'deki arka plan
  isini bekler (plan §Paket A notu); yayin sirasi: eski uygulama
  ornekleri kapandiktan sonra.
- POS (tup_desktop): ekran acikken eklenen musteri icin lokasyon
  listesi _musteriSec'te bir kez tazelenir (kabul 5).
- INV/SOT: INV-TEN-001/004 (tenant DB, server-side baglam), INV-STK-001
  (hareket yazilmaz), INV-STK-003 (lokasyon kimligi tek kaynak),
  INV-AUD-004; SOT-CUS-001, SOT-INV-001.
- Kosulan (kullanici secimi: degisen ve etkilenen): Entegrasyon
  InventoryVeritabaniTests+MusteriCariApiEntegrasyonTests 37/37
  (uyarlayici ayni tx, ikinci aktif reddi, rollback atomikligi,
  backfill yalniz-aktif+idempotent; API 201+lokasyon, eszamanli
  201+409+tek lokasyon, capraz tenant lokasyon sizintisi yok);
  POS pos_ekrani_test 51/51 (yeni: secimde lokasyon tazeleme);
  Mimari 83/83; Release build 0/0; `dotnet format --verify-no-changes`
  temiz; dart format + flutter analyze temiz.
- Kosulmadi: backend tam suit ve Satis/Dispatch suitleri (CI'da);
  migration'in uretim uygulamasi (Paket C). Isletmesiz tenant davranisi
  degismedi (SingleAsync -> 500; Paket D kapsami).
- Rollback: uygulama revert; acilmis lokasyonlar zararsiz, silinmez
  (plan geri-alma notu).

### WORK_DONE | TBP-187 dilim 1 (Paket C): provisioning arka plan isi, runtime rol, OpenBao yazimi | 2026-12-30
- Dal: feature/tbp-187-provisioning; plan: docs/status/tasks/tenant-ana-verisi-plan.md Paket C, dilim 1/2. Kararlar: A1 bootstrap seed (K6), A2 gecici parola 24 saat (K7), A6 arka plan isi yazar (K8) — plan §3'e islendi.
- Yeni: TenantProvisioningIsleyici — master.tenant_provisioning_isi uzerinde SKIP LOCKED claim; fiziksel kurulum (Bootstrapper.FizikselKurulumAsync artik internal) -> TenantRuntimeRolKurucu (en az yetkili rol: NOSUPERUSER/NOCREATEDB/NOCREATEROLE/NOREPLICATION/NOBYPASSRLS; REVOKE CONNECT PUBLIC + rol-bazli CONNECT; tup semasi USAGE + tablo DML + ROUTINE EXECUTE + yonetim rolune default privileges) -> OpenBao YazAsync -> hedef surume tenant_migration_isi (WHERE NOT EXISTS, canli is varsa acmaz) -> Tamamla. Hata -> Hatali + sayac; tekrar kosum idempotent.
- Yeni: OpenBaoTenantSecretYazici (KV v2 POST, okuyucu simetrigi) ve saglayiciya YazAsync — ayni AppRole kimlik hatti, wrapped secret-id tek tuketim korunur.
- TenantMigrationSurumTarayici: provisioning'i bitmis ama registry'si hedefin gerisindeki tenant'lara yeni surum isi acar (Paket A backfill'i dahil olmak uzere rollout mekanizmasi).
- TenantProvisioningServisi.HazirMiAsync(tenantId, hedefSurumId): kabul 2'nin "hazir" hesabi — is Tamamlandi VE registry >= hedef.
- Api: TenantMigrationKatalogu (adimlar + EnSonSurumId tek kaynak), TenantProvisioningArkaPlanServisi (Provisioning:IsleyiciEnabled bayragi, TenantYonetim conn string, 15 sn tur, tur basina 5 is), Program.cs wiring.
- Kosulan: entegrasyon TenantProvisioningIsleyiciTests 7/7 (claim+tamam, rol login + komsu DB reddi, idempotent tek migration isi, metadata yok->Hatali, secret hatasi->Hatali+güvenli tekrar, HazirMi uc durumu, surum tarayici); Tenant* entegrasyon 499/499; Release build 0/0; dotnet format --verify temiz.
- Kosulmadi: backend tam suit (CI), gercek OpenBao ucu (sahte saglayici), canli AppRole policy'sinin yazma izni (ops notu).
- Dilim 2 kalan: 4 provisioning ucu + OperatorOturumu, ilk kullanici ucu + gecici parola (24 saat, K7), parola_degistirme_zorunlu Identity migration'i, parola yenileme ucu, denetim islem turleri, desktop parola-degistirme ekrani (Figma karari gerekir), bootstrap seed (K6).

WORK_DONE | TBP-187 (Paket C): tasarim araci karari — Google Stitch | 2026-12-30
Kullanici karari: tasarim kaynagi artik Google Stitch; Figma'dan alim yok.
Paket C dilim 2 desktop parola-degistirme ekrani ve Paket D sihirbaz ekrani
Stitch tasarimi bekleyecek; plan A3 sorusu buna gore guncellendi. Not:
CLAUDE.md §14 hala Figma kapisini normatif gosterir — ayri docs PR'i onerilir.
