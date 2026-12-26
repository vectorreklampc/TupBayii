# tupbayi-review.md — Bağımsız İnceleme Kaydı

> Review'lar `ACCEPTED` veya `BLOCKED` olarak kaydedilir. WORK_DONE teslimdir,
> kabul değildir. İnceleme kanıtı: yeniden koşulan doğrulama + bulgu listesi.

## Format

```
### REVIEW | TBP-<no> | <tarih> | ACCEPTED/BLOCKED
- Kanıt: <yeniden koşulan komutlar + sonuçlar>
- Bulgular: <varsa; BLOCKED için somut, düzeltilebilir madde>
- Karar gerekçesi: ...
```

---

### REVIEW | TBP-249 | 2026-12-10 | ACCEPTED
- Kanıt: build 0/0, format temiz, Birim 30/30, Mimari 61/61, Entegrasyon 127/127
- Bulgular: teslim öncesi düzeltildi — stale admin-web client regen,
  eksik pubspec.lock `listen` girdisi
- Not: `feature/tbp-60`'in bu dalın ucundan dallandığı doğrulandı (merge sırası
  doğru uygulandı)

### REVIEW | TBP-60 | 2026-12-10 | ACCEPTED
- Kanıt: build 0/0, format temiz, Birim 30/30, Mimari 66/66, Entegrasyon 523/523
- Bulgular: main ile merge çakışmasız

### REVIEW | repo-model | 2026-12-10 | ACCEPTED
- Kapsam: Jira-bağımlı döngü → dosya-bazlı VectorPos modeli geçişi
- Kanıt: main branch protection kaldırıldı, PR #34/35/36/37 sırayla merge,
  `docs/status/` yapısı kuruldu

### REVIEW | TBP-61 | 2026-12-10 | ACCEPTED
- Kanıt: build 0/0, format temiz, Birim 55/55, Mimari 67/67, Entegrasyon
  532/532 (yerel Testcontainers postgres'te tam kosuldu)
- Bulgular: teslim sirasinda duzeltildi — `xmin` sistem kolonu pg_catalog
  oracle'indan cikarildi; MetadataDown testleri yeni migration semantigine
  guncellendi (bos provisioning tablosu duser, dolu metadata yine redder);
  Denetim migration-listesi beklentisi guncellendi; container
  `max_connections=500` (53300 tukenme duzeltildi)
- Karar gerekcesi: durum makinesi kapali enum + acik gecis grafigi + kararli
  hata kodu + DB check kisitiyla standardin tum maddelerini karsiliyor;
  `tenant_id` unique claim idempotency standardina uygun

## ACCEPTED — TBP-62 (2026-12-11)

Kapsam sinirinda: resolver yalniz DogrulanmisTenantBaglami kabul eder; baglanti dizesi
secimi server-side'dir ve secret yanit/log'a cikmaz. Parola okuma Api kompozisyonunda
TenantSecretAuditKapisi uzerinden audit'lenir (INV-AUD uyumu). ADR-015 havuz matrisi
BaglantiDizesiKur'da zorlanir ve testle sabitlenmistir. Kapilar: build/format/birim/
mimari/entegrasyon tumu yesil.

## ACCEPTED — TBP-63 (2026-12-11)

Bounded cache'in davranisi TBP-60/62 kanitlarinda zaten sabitlenmisti; bu is ADR-015'in
eksik kalan parametre kararini olcum kanitiyla kapatti. MaxPoolSize'in connstring'de
acik zorlanmasi kapasite x havuz butcesini gercek yapar. Parametre belgesi ara
degerleri ve TBP-71 yeniden dogrulama kriterlerini acikca isaretler; nihai deger
iddiasi yoktur. Kapilar yesil.

## ACCEPTED — TBP-65 (2026-12-11)

Akis idempotent ve fail-closed; claim state makinesi uzerinden xmin concurrency ile
korunur, fiziksel taraf transaction disi oldugu icin varlik kontrolu + duplicate
toleransi dogru desen. `tup` sema adi ara karar olarak kaydedildi — TBP-69 API
sozlesmesinde kesinlesirse uyumlandirilir. Kapilar yesil.

## CODEX REVIEW — TBP-61/62/63/65 (2026-12-11)

`codex exec review --commit` ile dort feature commit bagimsiz incelendi; bulgular
PR #42 ile kapatildi:

- **TBP-61 P2 (duzeltildi)**: `hataKodu > 128` bellekte gecis birakip DB'de
  patliyordu; `MaxHataKoduUzunlugu` gecis-oncesi dogrulamasi + 2 birim testi.
- **TBP-62 P1 (aksiyonsuz)**: `MaxPoolSize` connstring'de eksikti — TBP-63
  (f46aa8c) ile zaten duzeltilmisti; review eski commit'e kostu.
- **TBP-63 P2 (duzeltildi)**: `SayacDinleyicisi` dispose edilmiyordu; using
  scope'a alindi. Sifir-sayac ve pg_stat_activity atif iddialari degerlendirildi:
  `Equal(tenantSayisi)` assertion'lar sayaclari zaten zorlar; `datname = ANY(adlar)`
  filtresi + koleksiyon serilestirmesi olcumu izole eder.
- **TBP-65 P1 (duzeltildi)**: worker crash'i isi kalici `Calisiyor`'da
  birakiyordu; resume yolu acik — fiziksel adimlar idempotent, Tamamla yazimi
  xmin ile korunur; sahiplik/lease semantigi TBP-67/68 worker katmanina ait.
  1 resume entegrasyon testi eklendi.

Sonuc: kapilar yesil (Birim 57/57, Mimari 67/67, Entegrasyon 548/548).

## ACCEPTED — TBP-66 (2026-12-11)

Codex review tur 1: P1 — keyfi surum kimligi ordinal karsilastirmayi bozuyordu;
duzeltme (kanonik `yyyyMMddHHmmss_Ad` formati domain + DB check'te) sonrasi
tur 2 temiz ("no actionable defect"). Kapilar yesil. PR #43.

## ACCEPTED — TBP-67 (2026-12-11)

Codex review tur 1: 2xP1 + 1xP2. Degerlendirme:
- **P1 claim (duzeltildi)**: SELECT+SaveChanges claim'i xmin'e yaslaniyordu;
  `UPDATE ... FOR UPDATE SKIP LOCKED RETURNING id AS "Value"` atomik claim'e
  cevrildi + eszamanli iki calistirici testi.
- **P1 secret (aksiyonsuz)**: `SecretReferansi` veri-yolu rolleri icindir
  (TenantBaglantiCozucusu); migration DDL'i yonetim hattinin yetkili kanal
  isidir — bootstrapper ile ayni kalip. Tenant rol secimi TBP-68+ kararidir.
- **P2 Basarisiz canli indeks (aksiyonsuz)**: Basarisiz'i live index'e almak
  tenant'i kalici kilitler; Basarisiz IS'in terminali, tenant'in degil —
  `(tenant, hedef)` unique yeni hedefli is acar. ADR-016 'kayitli state
  cozulur' karsilandi.
Tur 2: `RETURNING id AS "Value"` skaler alias duzeltmesi sonrasi temiz.
Kapilar yesil (Birim 104, Mimari 69, Entegrasyon 576). PR #44.

## ACCEPTED — TBP-68 (2026-12-11)

Codex review tur 1: P1 — isleyiciden yukselen istisna tum turu kesip sonraki
isleri islenmemis birakiyordu (is-basina izolasyon ihlali). Duzeltildi: is
basina catch + ChangeTracker.Clear + BeklenmeyenHata sayaci; tur butcesi
islenen+beklenmeyenHata ile sinirli.
Tur 2: P1 — genis catch DbUpdateConcurrencyException'i (xmin yarisi) de
yutup dokumante edilmis fail-closed davranisi bozuyordu. Duzeltildi: concurrency
istisnasi yeniden yukseltilir, tur kesilir.
Tur 3: temiz — regression yok.
Kapilar yesil (Birim 104, Mimari 69, Entegrasyon 584). PR #45.

## ACCEPTED — TBP-69 (2026-12-11)

Codex review tur 1: P1 — 4 yeni /api/v1/tenant-provisioning operasyonunun
HTTP handler'i yok, cagri 404 doner. Degerlendirme: **reddedildi** — repo'nun
contract-first modeli contract yayimini implementasyondan ayirir (18 pilot op
da henuz implementasyonsuz, acik soru #3). Runtime endpoint SaaS operator
authz modeline bagli; tenant oturumuyla acmak INV-TEN ihlali uretirdi, rol
icat etmek yasak. Contract'ta karar beklendigi notu var; QUESTION kaydi
handoff'a ve todo.md'ye yazildi.
Kapilar yesil (Birim 121, Mimari 69, Entegrasyon 594; contracts + admin-web +
pinli-SDK flutter hatlari dahil). PR #46.

## REVIEW — TBP-70 (2026-12-11) — ACCEPTED

codex exec review --commit e564884: "No actionable defects." Contract-first
modelle tutarli; olay uretici/yayici runtime tarafi ayri is kapsamidir
(outbox/yayin mekanizmasi henuz tanimli degil).

## REVIEW — TBP-71 (2026-12-11) — ACCEPTED

codex exec review 4 tur: P1 ardisik-faz butce iddiasi -> eszamanli saturasyon
testi eklendi; P2 sessiz bekleme -> assert'li bekleme; P2 doygunluk assert'siz
-> 8x10 sabit assert; P1 bariyer kilitlenme riski -> 30 sn zaman asimi.
Son tur temiz. Tam suite yuku altinda 596/596.

## REVIEW — TBP-36 PR #23 degerlendirmesi (2026-12-11) — HUMAN_REQUIRED

CI 6/6 yesil ama PR'in kendi normatif metni (spec son paragraf) merge'i
4 karar + 23 alanli Jira DoR insan onayina bagliyor. Sentetik runner kodu
zararsiz ve iyi testli (8 test, fail-closed); sorun teknik degil yonetisim.
PR acik birakildi; merge karari insana ait.

## REVIEW — TBP-269 (2026-12-11) — ACCEPTED

codex exec review --commit: "no definite, actionable bugs." Modul kendi
sinirlarini durust belgeliyor (kanit dogrulama iddiasi yok); AC-1/AC-7
kapanisi TBP-38 + Jira kararina bagli.

## REVIEW — TBP-79 (2026-12-11) — ACCEPTED

codex exec review 2 tur: P1 pasiflestirme–login yarisi -> kosullu UPDATE'e
`PasiflestirmeZamani == null` sarti + bariyerli deterministik yaris testi.
Son tur "no actionable defect". Tam suite: Birim 136, Mimari 69, Entegrasyon 626.

## REVIEW — TBP-80 (2026-12-11) — ACCEPTED

codex exec review 3 tur: P2 parola-degisim yarisi (eski parola ikinci kabul)
-> kosullu UPDATE'e ParolaOzeti eslesmesi; P2 login'de ayni yaris -> ayni
koruma GirisYapAsync'e + bariyerli deterministik test. Son tur
"no actionable defect". Tam suite: Birim 136, Mimari 69, Entegrasyon 630.

## REVIEW — TBP-81 (2026-12-11) — ACCEPTED

codex exec review 2 tur: P2 yeni metotlar icin eszamanlilik regresyon testi
eksik -> 'parolaDegistir beklerken baslayan oturumlariListele siraya girer'
testi eklendi (kuyruk beklemesi deterministik dogrulandi). Son tur
"no actionable defect". tup_auth 114/114, CI 6/6.

## REVIEW — TBP-82 (2026-12-11) — ACCEPTED

codex exec review 2 tur: P2 tum-uclar iddiasi GET/DELETE mevcut'u
kapsamiyordu -> genisletildi; P2 yan etki kontrolu fiziksel silinmeyi
dislamiyordu -> 'kayit duruyor ve iptal edilmemis' dogrulamasi.
Son tur "no actionable defect". Tam suite: Birim 136, Mimari 69, Entegrasyon 635.

## REVIEW — TBP-83 P05-GATE (2026-12-11) — ACCEPTED (insan onayı)

Kanıt paketi (TBP-74…82, PR #50-57, tum codex-temiz, suite yesil)
sunuldu; insan onayladi. P05 DONE, P06 acildi.

## REVIEW — TBP-85 (2026-12-11) — ACCEPTED

codex exec review: "no actionable defect" — her iddia SOT/INV/ADR +
koda karsi dogrulandi; defer listesi todo ile uyumlu. Doc-only, CI 6/6.

## REVIEW — TBP-86 (2026-12-12) — ACCEPTED

codex exec review 2 tur: (1) octet_length/char_length uyumsuzluğu — domain
karakter sayarken DB bayt sayıyordu, Türkçe karakterli geçerli adlar
reddedilebilirdi -> char_length; (2) gecmis tablosuna `now() at time zone
'utc'` timestamptz'ye yanlis yaziyordu -> `now()`. Son tur "bulgu yok".
Tam suite: Birim 152, Mimari 69, Entegrasyon 644. CI 6/6, PR #59 merged.

## REVIEW — TBP-87 (2026-12-12) — ACCEPTED

codex exec review 2 tur: (1) ayrı isletme_id/sube_id FK'leri tutarsız
işletme/şube eşleşmesine izin veriyordu -> bileşik FK + ux_sube_isletme_id
unique index (negatif senaryo ux_isletme_tek nedeniyle şema gereği
ulaşılamaz; savunma olarak kaldı); tur-2 "no actionable defect". Migration
adımı içi DDL sırası düzeltildi (unique index depo'dan önce). Tam süit:
Birim 163, Mimari 69, Entegrasyon 649. CI 6/6, PR #60 merged.

## REVIEW — TBP-88 (2026-12-12) — ACCEPTED

codex exec review: "no actionable defect". kullanici_id bilerek FK'siz
mantiksal referans (sözleşme §2.3 tenant-Master DB FK yasağı); bileşik FK
işletme/şube tutarlılığını koruyor; kısmi unique index aktif atama
tekliğini zorluyor. Tam süit: Birim 168, Mimari 69, Entegrasyon 654.
CI 6/6, PR #61 merged.

## REVIEW — TBP-89 (2026-12-12) — ACCEPTED

codex exec review 2 tur: (1) btrim boşluk dışı beyaz karakter kırpmadığı
için tab-only ad DB kısıtından geçiyordu -> tüm ad kısıtları btrim
charlist'li hale getirildi + regresyon testi; tur-2 "no actionable defect".
Tam süit: Birim 176, Mimari 69, Entegrasyon 659. CI 6/6, PR #62 merged.

## ACCEPTED — TBP-90 (PR #63, merge 580cfc7)

Kapsam `SOT-OPS-001` genişletmesiyle sınırlı; Figma kapalı politika
listesiyle bire bir eşleşen alanlar, EF/DDL tutarlı, idempotent migration
adımı sıra sonuna eklendi, unique/FK kısıtları DB testleriyle kanıtlı.

## ACCEPTED — TBP-91 (PR #64)

Belge numarası sözlüğü Tenant Operations'da tek ve kapalı; atomik sayaç
artışı eşzamanlılık testiyle kanıtlı (tekrar/atlama yok); format Figma
kalıbıyla uyumlu, tür/yıl izolasyonu ve DB kısıtları testli.

## ACCEPTED — TBP-92 (PR #65)

Her DB kısıtının reddeden yüzü testli; SQLSTATE'ler DDL ile eşleşiyor,
hiçbir test vacuous geçmiyor (codex). P06 kapsamındaki tüm tenant
sınırları kanıtlandı.

## ACCEPTED — TBP-93 P06-GATE (insan onayı, 2026-12-12)

P06 Tenant Operasyon çekirdeği insan onayıyla kapatıldı: SOT sahiplik
sözleşmesi + 6 tenant tablosu + migration kataloğu (forward-only,
idempotent) + sınır negatif kanıtları tamam. Defer listesi SOT
dokümanında kayıtlı; sonraki faz açıldı.

## ACCEPTED — TBP-95 (PR #66)

SOT kayıtlarıyla bire bir kapsam; INV-FIN ve tenant-sınır kurallarındoğru bağlanmış; defer tablosu Jira sırasıyla uyumlu.

## ACCEPTED — TBP-96 (PR #67)

SOT-CUS-001 kapsamı dar ve doğru; modül sınırı kuralı DDL-FK çözümüyle
korunmuş, migration kataloğu zincire uyumlu, kapalı tür/pasif kısıtları
DB testleriyle kanıtlı.

## ACCEPTED — TBP-97 (PR #68)

SOT-CUS-002 kapsamiyla birebir: coklu adres, teslimat notu ve musteri
basina tek aktif birincil. Bilesik FK ile adres-isletme/musteri tutarliligi
DDL ve EF tarafinda tutarli kurulmus; pasif adres birincil sayilmiyor.
Kapilar: 214+69+680, codex temiz, CI 6/6.

## ACCEPTED — TBP-98 (PR #69)

SOT-CUS-001 uzantisi kapsamiyla birebir: telefonla hizli arama icin kanonik
rakam bicimi ve duplicate policy DB'de zorunlu. Backfill, adim oncesi veriyi
kurallara uygun geciriyor; pasif/aktif ayrimi dogru. Kapilar: 222+69+685,
codex tur-2 temiz, CI 6/6.

## ACCEPTED — TBP-99 (PR #70)

SOT-PRI-001 kapsamiyla birebir: fiyat gecmisi, aktif fiyat ve musteri ozel
fiyati append-only kayit defterlerinde; cozumleme sirasi contract konusu
olarak dogru defer edildi. Append-only veri katmaninda trigger'la zorunlu —
UPDATE, DELETE ve TRUNCATE engelli. Kapilar: 230+69+694, codex tur-3 temiz,
CI 6/6.

## ACCEPTED — TBP-100 (PR #71)

SOT-ACC-001 ile birebir: borc/alacak sonucunun tek kaynagi append-only
cari_hareket defteri; bakiye turetilir, overwrite/hard-delete trigger'la
engelli, reversal bagli ve kayit basina tek. Idempotency anahtari tenant
icinde tekil. Kapilar: 242+69+701, codex tur-2 temiz, CI 6/6.

## ACCEPTED — TBP-101 (PR #72)

SOT-ACC-001 genisletmesi birebir: kredi limiti/vade sarti musteri basina tek
ayar kaydi; vade tarihi borc posting'ine yazilir ve yalniz borc tasinir
(domain + ck_cari_vade_borc); aging kapali dilim kumesinden turetilir; kredi
durumu bakiyeyi limitle karsilastiran saf kural — bakiye ledger'dan
turetilmeye devam eder (INV-FIN-001). Kapilar: 264+69+705, codex tur-2
temiz, CI 6/6.
## ACCEPTED — TBP-102 (PR #73)

SOT-CUS-001/002 + SOT-ACC-001 API yuzeyi ile birebir: 12 uç TenantOturumu
altinda, tenant DB DogrulanmisTenantBaglami'ndan cozulur (INV-TEN);
Idempotency-Key zorunlu ve atomik claim; posting'ler advisory lock ile
serilestirilmis bakiye+limit tek transaction'da (INV-FIN-003); version
optimistic concurrency; contract'a tam uyum (ParaTutari/enum/sayfalama).
Breaking-change human gate kuralina uygun islendi (etki+gecis plani +
farkli hesaptan onay). Kapilar: 265+69+722, codex tur-3 temiz, CI 6/6.

## ACCEPTED — TBP-103 (PR #74)

SOT-CUS/PRI/ACC invariant'ları DB seviyesinde zorlanıyor: negatif testler
gerçek kısıt ihlallerini doğruluyor (check-then-act yok; raw INSERT/UPDATE
ile domain bypass). ck_kredi_vade tutarsızlığı hem şema hem EF tanımında
giderildi; backfill ile mevcut pesin (0) verisi NULL'a güvenli taşınıyor.
Kapılar: 265+69+733, codex tur-2 temiz, CI 6/6.

## ACCEPTED — TBP-104 P07-GATE (insan onayı, 2026-12-11)

P07 Müşteri, fiyatlandırma ve cari çekirdeği insan onayıyla kapatıldı:
SOT sahiplik sözleşmesi + Customers/Pricing/Accounting üç modül +
append-only fiyat defterleri + reversal'lı cari ledger + kredi/vade/
aging + 12 uçluk API (idempotency, advisory-lock posting, optimistic
versiyon) + breaking-change human gate + sınır negatif kanıtları tamam.
Defer listesi SOT dokümanında kayıtlı; sonraki faz (P08 Tüp Hareket
Defteri ve Envanter) açıldı.

## ACCEPTED — TBP-106 (PR #75)

SOT kayıtları (SOT-CYL-001..003, SOT-INV-001..004) ve ADR-004/005 ile birebir
kapsam; INV-STK-001..005 doğru bağlanmış. İncelemede yakalanan üç bulanıklık
(ilişki vs fiziksel bakiye, atomiklik sınırı, drift işletimi) sözleşme
düzeyinde netleştirildi; defer tablosu TBP-107..115 ile uyumlu. Codex tur-3
temiz, CI 6/6.

## ACCEPTED — TBP-107 (PR #76)

SOT-CYL-001 kapsamı birebir: tüp türü kataloğu Cylinders sahipliğinde,
canonical movement sözlüğü `Cylinders.Sozlesmeler`'de kapalı enum —
Inventory'nin yerel tür üretmesi BLOCKED kuralıyla uyumlu. Kod tarafı
modül sınırı ve migration zincirine temiz oturuyor; codex'in yakaladığı
iki P2 (kapasite doğrulama boşluğu, Guncelle kısmi mutasyonu) giderildi.
Tam süit yeşil, CI 6/6.

## ACCEPTED — TBP-108 (PR #77)

SOT-INV-001 kapsami birebir: kapali lokasyon kumesi, hedef basina tek aktif
kayit, bilesik FK izolasyonu (depo/musteri) ve arac kimliginin Fleet'e
defer'i sozlesmeyle uyumlu. DepoBilesikAnahtar adimi sahip modul
katalogunda dogru konumda (UrunBilesikAnahtar emsali). Codex tur-1 temiz,
CI 6/6.

## ACCEPTED — TBP-109 (PR #78)

SOT-INV-002/003 kapsami birebir: defter append-only, projection yalniz
defterden ve ayni transaction'da uretilir; dogrudan bakiye yazimi her
yonden engelli. Taraf-basi durum modeli (musteri emaneti Dolu, iade Bos)
fiziksel semantigi dogru tasir. Migration adimi bu PR'da yeni — codex'in
tur-2 upgrade-path itirazi yerinde degildi ve reddedildi; kalan uc bulgu
kapatildi. Tam suit + CI 6/6.

## ACCEPTED — TBP-110 (PR #79)

SOT-INV-004 kapsami birebir: sayim farklari yalniz onayli akisla ve
SayimFarkDuzeltme hareketleri olarak deftere yazilir; tutanak terminal
durumlarda degisime kapali ve silinemez. Codex tur-1'in yarislama
bulgusu gercekti — kalem trigger'i kilitsiz okuyordu; FOR SHARE +
servis FOR UPDATE serilestirmesiyle kapatildi ve eszamanlilik testiyle
kanitlandi. Anahtar deterministik sira numarasi — cakisma sifir.
Tam suit + CI 6/6.

## ACCEPTED — TBP-111 (PR #80)

SOT-CYL-003 kapsami birebir: iliski + depozito sorumlulugu kaydi
Cylinders'ta, fiziksel adet Inventory ledger'inda — paralel bakiye
yok. Codex'in tek bulgusu (Aktif kayit da silinemiyor) kabul
olcutunun otesinde bir sertlestirme degil audit-disiplin
kararidir; depozito yukumlulugu tasiyan kaydin silinmesi sessiz
veri kaybi olurdu. Reddedildi. Tam suit + CI 6/6.

## ACCEPTED — TBP-112 (PR #81)

SOT-CYL-002 veri modeli kapsami karsilandi: kabul listesi
Cylinders sahipliginde tenant DB'de; harf-duyarsiz tekillik
degistirme belirsizligini DB'de kapatiyor; evaluation semantigi
(ayni tur implicit, marka+kapasite esleme) domain doc'unda izlenebilir.
Codex tur-2'nin "evaluation kodu yok" notu kabul olcutu disi — todo
acceptance "veri modeli" ile sinirli, contract implementasyonu
defer tablosunda kayitli. Tam suit + CI 6/6.

## ACCEPTED — TBP-113 (PR #82)

SOT-INV-002 yon disiplini tamamlandi: canonical turun lokasyon
yonu artik yazici + DB'de cift katman zorlaniyor; tek-tarafli
turlerde fazladan taraf yazimi (gizli transfer) iki katmanda da
reddediliyor. Tedarikci dis taraftir, lokasyon kumesine girmez —
SOT-INV-001 kapali kumesiyle tutarli. Codex temiz. Tam suit + CI 6/6.

## ACCEPTED — TBP-114 (PR #83)

INV-STK-005 veri-katmani kanitlari tamamlandi: oversell, duplicate
claim, lost-update ve ilk-cekim yarislari kisitlarla engelleniyor;
kutuplu transfer deadlock'u deterministik kilit sirasiyla tamamen
onlendi (sadece Postgres'in guvenli cozumune birakilmadi). Sinir:
cagiran tarafindan elle sirasiz FOR UPDATE alinmasi ordering'i
bozabilir — dogrudan yazim yasagi bu yuzeyi kapatiyor. Codex temiz.
Tam suit + CI 6/6.

## ACCEPTED — TBP-115 (PR #84)

SOT-INV-003/ADR-005 reconciliation contract'i kuruldu: stok_uyum
append-only gorunur kayit + deterministik stok_bakiye_rebuild. Dogrudan
yazim guard'i flag'den deger denetimine yukseltildi — ledger agregatiyla
birebir tutarli olmayan hicbir derinlik-0 yazimi gecemez (bypass kapisi
yok). Uyum calismasi SHARE ROW EXCLUSIVE ile dondurulmus ledger'da tek
tx'de calisir — rapor ve rebuild ayni ledger'i gorur. Bilinen flaky
(DenetimYaziciTests, yuk-alti BelirsizGuvenliHata) izole 20/20 yesil.
Codex 2 turda temiz. Tam suit + CI 6/6.

## ACCEPTED — TBP-116 P08-GATE (insan onayı, 2026-12-19)

P08 Tüp Hareket Defteri ve Envanter çekirdeği insan onayıyla kapatıldı:
SOT sahiplik sözleşmesi + Cylinders (tup_turu, musteri_tup_emaneti,
tup_degisim_kabul) + Inventory (stok_lokasyon, stok_hareket ledger,
stok_bakiye projection, stok_sayim, stok_uyum + deterministik rebuild)
+ deterministik kilit sirasi ve reconciliation sahiplik contract'i
tamam. Defer listesi SOT dokumaninda kayitli; P09 acildi.

## ACCEPTED — TBP-118 (PR #85, squash 47261ed)

P09 contract sozlesmesi normatif dayanaklarla (SOT-SAL-001/002,
Cylinder-Inventory SOT §3 atomik sahip-cagri kurali, ADR-015) ve Figma
VERIFIED ekranlarla tutarli. Codex 3 turda temiz; tur-1/2 bulgulari
sozlesmeye islendi (policy karar-ani kurali, cari borc/tahsilat brut
ayrimi, reversal tekilligi + idempotency, INV-STK-004/005 ve
INV-FIN-002/003/004 rol eslestirmesi, OdemeTuru kapali kumesi).
CI 6/6; factory LOCK-01 dusmesi bilinen setImmediate yarisi flake'i
(diff'le iliskisiz) — re-run ve lokal kanitlar yesil.

## ACCEPTED — TBP-119 (PR #86, squash 7f71be2)

SOT-SAL-001/002 sahipligi ve P09 sozlesmesi 2.3-2.6 owner-call modeliyle
uyumlu: sahip contract'lari conn+tx parametreli, Sales tek tenant-DB
transaction'ina sahip (distributed tx yok — EF context'ler modul
bazli). Atomiklik kanitlari: yetersiz stok rollback'inde satis/kalem/
odeme/hareket/belge-sayaci izi tamamen temiz; eszamanli ayni-anahtar
yarisi 23505->recovery->replay ile kanitli; trigger kanitlari DB
derinliginde. Codex 2 tur -> temiz (kultur-bagimli hash ve rollback-
recovery tx bulgusu giderildi). Tam suit yesil, CI 6/6.

## ACCEPTED — TBP-120 (PR #87, squash 1aa1342)

Sozlesme 2.3-2.4 ile birebir: brut borc + tahsilat ayrimi (Cari satiri
ayri tahsilat uretmez, net etki cari tutari), musteri advisory lock
serilestirmesi, in-tx limit kontrolu + politika flag'i in-tx okunarak
degerlendirme-ani kuralina uygun. Limit reddi tek-tx rollback'ini
kanitli (kismi commit izi yok). Musterisiz satis cari uretmez. Codex
temiz; tam suit yesil (tek flake izole dogrulandi); CI 6/6.

## ACCEPTED — TBP-121 (PR #88, squash b2c8226)

Sozlesme 2.3 adim 2 / 2.5 ile birebir: MusteridenBosAlim ters yonlu
hareket (musteri Dolu -> arac Bos) teslim ile ayni transaction'da;
bos-iade stok etkisi kanitli, parasal etki yok. Defer gate acilmasiyla
akisin tam kapanmasi saglandi; emanet yetersizligi full-rollback kanitli
(INV-STK-005). Capraz marka/tur policy'si defer tablosunda acikca
TBP-123'te; ayni-tur degisim implicit izinli. Codex temiz; tam suit
yesil; CI 6/6.

## ACCEPTED — TBP-122 (PR #89)

SOT-CYL-003 contract tuketimi sozlesme 2.3 adim 4'le birebir: emanet
upsert'i satisin tek commit'ine katilir, depozito sarti son anlasmaya
islenir; net-adet depozito hesabi (iade bosu depozito tasir) ve
bos_iade<=miktar fail-closed karari hem domain hem ck_skalem_bos_sinir/
satis_kilit_engelle ile iki katmanda zorlanir. Advisory-lock namespace'i
cari'yle cakismaz; upsert 23505 riski kilitle onlenir (tx-abort
yarisi yok). Depozito>0 musteri gerektirmesi trigger'da da kanitli.
Codex temiz; tam suit yesil; CI 6/6.

## ACCEPTED — TBP-123 (PR #90)

SOT-CYL-002 contract tuketimi sozlesme 2.5'le birebir: evaluation satis
tx'i icinde, karar (marka+kapasite+sonuc) satira snapshot; capraz-tur
iade MusteridenBosAlim'i iade turunde yazar. Ret tam rollback
(SATIS_DEGISIM). Snapshot-tutarlilik ve karar-zorunlulugu ck_skalem_*
kisitlari + trigger ile veri katmaninda da zorlanir; migration-oncesi
Taslak'lar icin fail-closed davranis sozlesmede belgeli. Codex sorulari
doc'a islendi; tam suit yesil; CI 6/6.

## ACCEPTED — TBP-124 (2026-12-19, PR #91)

Indirim satis basliginda skaler snapshot (Figma 7:609 tek 'Indirim'
ozet satiriyla uyumlu); liste_birim_fiyat override tespiti caller-
referansli ve caller yukumlulugu sozlesmede belgeli. Yetki kurali
servis + trigger'da cift katman; in-tx ayar okumasi degerlendirme-ani
kuralina uygun; onaylayan kimligin rol dogrulamasi TBP-78 defer'i —
kabul edilmis sinir, sozlesme 4'te kayitli.
FarkliMarkaDegisimiIzinli ana anahtari TBP-123 boslugunu kapatti.
Codex 2 tur: kalan bulgu defer-notlu; tam suit tek flake gruplu (izole
yesil); CI 6/6.

## ACCEPTED TBP-125 (2026-12-19)

SOT-SAL-002 reversal semantigi contract 3 TBP-125 kararlariyla net:
reversal satis durum=Tamamlandi + ters_satis_id=orijinal.Id ->
ux_satis_ters_tek orijinal-id tekligini birebir verir; orijinal
durum=Ters ile reversal'a isaret eder. Ters stok hareketi taraf-swap'li
TersKayit — ledger geri alma dogrulandi (bakiyeler satis oncesine
donuyor). Emanet yazimsiz karari ledger-turemsel modelle tutarli.
Olu-tx detach fix'i genel kalip olarak dogru. Codex temiz; eszamanli
yaris kanitlari mevcut; tam suit + CI yesil.

## ACCEPTED — TBP-128 P09-GATE (insan onayı, 2026-12-19)

P09 Satis ve POS dikey dilimi insan onayiyla kapatildi: contract
(SOT-SAL-001/002) + aggregate/atomik orchestration + 4 odeme turu ve
parcali kompozisyon + bos iade + depozito/emanet + cross-brand
degisim politikasi + fiyat override/indirim/yetki (cift katman
servis+trigger) + reversal/iptal/correction + Figma 7:609 desktop POS
+ GS-TBP-127-01..06 normatif senaryolari tamam. 10 PR (#85-94) merge,
her birinde CI 6/6. Atomiklik/idempotency/concurrency kanitlari gercek
paralel yarislarla (FOR UPDATE bariyerli) sabit. Defer listesi
sozlesme 5'te kayitli (kart provizyon, depozito iade/mahsup, offline
kuyruk, rol dogrulamasi TBP-78, tenant audit hedefi). P10 acildi.

## ACCEPTED — TBP-140 P10-GATE (insan onayı, 2026-12-19)

P10 Siparis, Teslimat ve Filo dikey dilimi insan onayiyla kapatildi:
SOT sozlesmesi (SOT-ORD-001/002, SOT-DEL-001/002, SOT-FLT-001/002,
TBP-130) + Siparis/TeslimatGorevi/Teslimat/TeslimatDenemesi/Arac
aggregate'leri + dispatch atomic claim (FILO_UYGUNSUZ) + Yukle/Bosalt/
YolaCik/TeslimEt/BasarisizBildir/DenemeTekrarla/TeslimatiKapat/
IadeKapat tek-tx adimlari + teslimat tahsilati (tahsilat:{deliveryId}
brut Borc/Alacak, kredi limiti fail-closed) + iade sayim tutanagi
(SOT-INV-004 duzeltme ayrimi) + kurye mobil akisi (Figma
32:37/32:92/70:526) + GS-TBP-139-01..05 normatif senaryolari tamam.
10 PR (#95-104) merge, her birinde CI 6/6 + codex review. Idempotency
replay ve concurrency kanitlari gercek paralel yarislarla (FOR UPDATE
+ unique claim + ck_bakiye_miktar bariyerli) sabit. Defer listesi
sozlesme 5'te kayitli (kurye HTTP yuzeyi, kismi teslimat adedi, rota
optimizasyonu, GPS, offline komut zarfi, e-Fatura, TES-* belge no,
kurye komisyonu, Basarisiz reaktivasyon, depozito iade/mahsup). P11
acildi.
## ACCEPTED — TBP-151 P11-GATE (insan onayi, 2026-12-20)

- Kapsam: kasa/vardiya acilis, musteri tahsilati, gider, beklenen kasa
  mutabakati, gun sonu sayim/fark/onay, kapali donem kilidi +
  correction, audit/rapor projection, GS-TBP-150-01..05.
- Kanit: 11 PR (#105-115 + #109), her biri CI 6/6 + codex review;
  SOT sozlesmesi + GS belgesi + per-ticket entegrasyon testleri.
- Politika 5.2'nin 6 kriteri saglandi; defer'ler sozlesme §5'te kayitli.
- Sonuc: P11 DONE, P12 acik.

### REVIEW | TBP-153 | 2026-12-20 | ACCEPTED
- Kapsam: P12 normatif sozlesmesi (offline yetenek + conflict matrisi).
- Kanit: PR #116, CI 6/6, codex 4 tur (P1x3+P2x2 duzeltildi, son tur temiz);
  ADR-008/009/010 ve INV-OFF-001..004 ile uyum dogrulandi.

### REVIEW | TBP-154 | 2026-12-20 | ACCEPTED
- Drift semasi sozlesme §5/§6 ile uyumlu; (tenant,cihaz) sequence scope'u
  semada composite pk olarak tasiyor.
- Test kapsami: schema, yaz-oku, refresh revizyon, sira izolasyonu, tx
  rollback. Codex 3 tur sonrasi temiz; CI 6/6.

### REVIEW | TBP-155 | 2026-12-20 | ACCEPTED
- Outbox port/adaptoru sozlesme §2 durum kumesi ve §6 discard/durability
  kurallariyla uyumlu; §4 cascade tek tx'te transitif.
- Kanit: 22/22 + 7/7 test, CI 6/6, codex 2 tur sonrasi temiz.

### REVIEW | TBP-156 | 2026-12-20 | ACCEPTED
- Envelope modeli §2 kapali alan/tip/revizyon kumesiyle uyumlu; dogrulama
  kalici sinirda zorlaniyor.
- Kanit: 21/21 + 24/24 test, CI 6/6, codex 3 tur sonrasi temiz.

### REVIEW | TBP-157 | 2026-12-20 | ACCEPTED
- Koordinator bounded retry/backoff, connectivity state ve bagimlilik siralamasi
  sozlesme §5/§7 ile uyumlu; rapor kalan isi acikca sayar.
- Kanit: 36/36 + 25/25 test, CI 6/6, codex 3 tur sonrasi temiz.

### REVIEW | TBP-158 | 2026-12-20 | ACCEPTED
- Server-side intake pipeline sozlesme §2/§4/§5 ile uyumlu: dedupe binding
  (komutId + idempotencyKey stored-envelope karsilastirmasi), SIRA_DEDUPE,
  FOR UPDATE sira kilidi, gap audit, ret'lerin sayac etkisizligi.
- payload_hash kanonik JSON: jsonb normalizasyonu ve sayisal esdegerlik
  (1 vs 1.0, 1e1000 vs 10e999) karsisinda deterministik replay.
- Kanit: 20/20 entegrasyon testi, CI 6/6, codex 10 tur sonrasi temiz;
  §4 matrisi belgede guncel.

### REVIEW | TBP-159 | 2026-12-20 | ACCEPTED
- Tazelik/refresh kararlari tup_sync'te saf fonksiyon; kalicilik
  tup_database'de — sahiplik sinirlari sozlesme §1/§6 ile uyumlu.
- bekleyen_yerel_etki kilidi §6'nin "yerel yazi kabul edilmeden cache
  authoritative ezilemez" kuralini semada tasiyor; refresh/veri yazimi
  tek tx'te atomik (check-then-act yok).
- Kanit: 35/35 + 46/46 test, CI 6/6, codex 2 tur sonrasi temiz;
  v2->v3 additive migration ve dosya-DB dayanikliligi dogrulandi.

### REVIEW | TBP-160 | 2026-12-20 | ACCEPTED
- Conflict resolver framework sozlesme §4 ile uyumlu: kapali
  KomutCozumSonuc (merge varyanti yok) sessiz-merge yasagini yapisal
  olarak zorlar; Conflicted → Conflict Review kaynagi (terminalKod +
  senkron_komut) korunur.
- Kutugu yalniz §3 Acik tiplerini kabul eder; slot tuketimi KabulEdildi +
  Conflicted'i kapsar (uq_senkom_cihaz_sira predicate'i guncellendi).
- Kanit: 25/25 entegrasyon testi (Conflict/Ret/replay/kayitsiz-tip
  senaryolari), CI 6/6, codex tek tur temiz.

### REVIEW | TBP-161 | 2026-12-20 | ACCEPTED
- Conflict Review sozlesme §4/§6 ile uyumlu: terminal zarflar immutable
  kalir, retry yeni komutId + yeni idempotencyKey'li yeni zarf; discard
  kaydi korur. §2 satir-41 "retry yeni key uretmez" transport retry'i
  kapsar — celiski yok, kodda belgeli.
- tekrarDenenenKomutId zinciri + UNIQUE kisit tek yerine-gecen invarianti;
  koordinator bagimli komutun onculunu zincir sonuna cozumler (§4
  bagimlilik retry sonrasi kopmaz). Cross-screen yarisi UNIQUE →
  OutboxTekrarCakismasi → UI'da kontrollu yenileme.
- Kanit: sync 49/49 + db 38/38 (v5 migration + TEKRAR_DEDUPE) + mobile
  16/16 widget testi, CI 6/6, codex 5 tur sonrasi temiz.

### REVIEW | TBP-162 | 2026-12-20 | ACCEPTED
- OfflineKomutUretici §3 yetenek matrisini istemci tarafinda uygular:
  Acik tip dogrulanmis Pending zarf; kapali tip uretim yok (tahsilat/
  kasa komutlari hep bu dali alir — kontrollu kapi). idempotencyKey
  cagirandan (intent); uretici yeni anahtar uretmez (§2/§9).
- teslim-et/satis-tamamla pending-etkili rozeti INV-OFF-004 ile uyumlu;
  oncekiKomutId cascade §4 BAGIMLI_REDDEDILDI zincirini kurar. Durum
  gecisi enqueue basarisi sonrasina bagli; UI hata SnackBar ile
  gorunur. Response'suz DioException'da kuyruk = §9 bilinmeyen-commit
  kuralinin dogru uygulanisi (kor tekrar yok).
- EndpointYokSyncGonderici durust SyncGeciciHata — basarisiz sync
  basarili gosterilemez (§7). HTTP yuzeyi kapsam disi (sozlesmesiz
  endpoint yasak).
- Kanit: PR #125 (squash dfe0003), CI 6/6, sync 55/55 + db 38/38 +
  mobile 20/20 + desktop 7/7 (uretici/rozet/offline-dal regresyonlari),
  codex 4 tur sonrasi temiz.
### REVIEW | TBP-163 | 2026-12-21 | ACCEPTED
- SyncKabul{sonIslenenSira, eksikSiralar} §5 gap-recovery kanalini
  istemciye tasidi; _eksikleriDegerlendir eksik sirayi terminal/discard/
  yok durumunda kalici bosluk sayip SyncRapor.kayipSiralar'a isler —
  Pending/Gonderiliyor kuyruga birakilir ve yeniden gonderilir. §5'in
  "sessiz kalmaz" kurali hem rapor hem UI bandi ile karsilanir.
- kayipSiralar sticky: bos sonraki rapor bildirimi silmez, kullanici
  Conflict Review'u acinca tuketilir; yeni bosluklar bandi tekrar acar.
  akis.senkron tek kaynak — ekran parametresi/model cift-kaynak yarisi
  kapatildi.
- Negatif senaryolar (terminal-gap, kayip-zarf, pending-gap, backoff)
  koordinator testlerinde; siraIleZarfBul Drift + bellek fake'lerde
  tutarli.
- Kanit: PR #126 (squash 6051ef1), CI 6/6, sync 59/59 + db 39/39 +
  mobile 21/21 + desktop 7/7, codex 4 tur sonrasi temiz.
### REVIEW | TBP-164 | 2026-12-21 | ACCEPTED (insan onayi)
- P12-GATE: faz cikisi insan onayi ile kapatildi. 9/9 is Done
  (TBP-153..163, PR #116-126, her biri CI 6/6 + codex temiz tur);
  sozlesme §7 dogrulama matrisi per-ticket kanitla karsilandi;
  §8 defer kayitlari acik ve belgeli.
- Bilinen sinir beyan edildi: HTTP sync endpoint'i henuz yok
  (EndpointYokSyncGonderici durust SyncGeciciHata; sozlesmesiz
  endpoint yasak) — akis ticket'larinin kapsami; resolver dispatch
  de ayni sekilde ertelendi.
- Siradaki: P13 giris GATE'leri karsili — TBP-166'dan devam.
### REVIEW | TBP-166 | 2026-12-21 | ACCEPTED
- Dort machine kaydi State Machine standardi §2 semasini tam tasir;
  transition'lar kaynak-acik, terminaller ve tek tanimli cikislar
  dogru (Iade yalniz Basarili'den; GeriAlindi her kaynaktan acikca
  listeli). SOT-LIC/DEV/BIL sahiplik sinirlari ve Master-DB whitelist
  ile uyumlu; hata namespace'leri SUB/LIC/DEV/PAY_STATE_*.
- Abonelik-lisans ayni Master DB transaction'inda — ara durum yapisal
  olarak engelli; SubscriptionPaid tek cross-domain kanal (INV-PAY-003).
- Offline artefact siniri: istemci kapisi yok ama server fail-closed
  enforcement §4'te sabit — ADR-010 ile celismez; §8 kayitli.
- Kanit: PR #127 (squash efe3269), CI 6/6, codex 2 tur sonrasi temiz.

### REVIEW | TBP-167 | 2026-12-21 | ACCEPTED
- Dort machine entity'si SM kayitlariyla birebir; cross-tenant cihaz
  composite FK ile yapisal engelli; odeme gecisleri dogrulanmis olay
  kaniti olmadan ateslenemez (Bekliyor tuketimi = state'e-uygulandi
  kaniti, replay korunur). Artefakt uretimi assembly sinirinda
  Billing.Altyapi'ye kapali — emsal DogrulanmisTenantBaglami ile
  ayni taban; sinif-duzeyi kisit C#'ta yok, TBP-168 review'ina
  devredildi.
- Kanit: PR #128 (squash 16f1a23), CI 6/6, codex 7 tur sonrasi temiz.

### REVIEW | TBP-171 | 2026-12-21 | ACCEPTED
- SUB-T10 ayrı metot (OdemeIleYenile): event-tasimali yeniDonemBitis +
  monotonik guard — INV-PAY-002 replay/last-write-wins korumasi dogru
  katmanda; dedup ayni niyet tekrarinda no-op, izole testle kanitli.
- Fail-closed siralama: DonemBitisZamani null kontrolu dedup oncesinde —
  bozuk Aktif kayitta ihlal her cagrida gorunur (agy P2).
- Gecis grafik butunlugu: Aktif->Aktif self-loop yalniz yenileme kolu
  tarafindan erisilebilir; OdemeIleAktiflestir Aktif'ten reddeder
  (regresyon testli) — Trial/Grace/Askida odeme kolu degismedi.
- Sozlesme SM-SUB-001/§5/§7 implementasyonla tutarli; TBP-171 jira
  kapsaminin geri kalan kismi (T01/T04/T07 event tuketici) sonraki is.
- Kanit: PR #129 (squash f9b470b), CI 6/6, agy tur-2 TEMIZ.

### REVIEW | TBP-168 | 2026-12-22 | ACCEPTED
- Port domain katmaninda (Sozlesmeler -> yalniz Ortak kurali) — adapter
  Billing.Altyapi'da; artefakt mint'i internal seam'ler uzerinden tek
  kanala kapali, friend listesi reflection ile sabit.
- Kapali sonuc kumeleri gercekten kapali: abstract class + private ctor
  dis-assembly turetmeyi (record copy-ctor deligi dahil) kapatir; varyant
  mint'i yalniz adapter. Bilinmeyen tip exhaustive switch'te fail-closed.
- Yetim-niyet korumasi iki seviyeli: Karantina artefakti yalniz
  DB-dogrulanmis bag tasir (fk ihlaliyle karantina kaydi imkansiz degil);
  beyan/dogrulama celiskisi kanit celiskisi olarak fail-closed.
- INV-PAY-001: imza/yuk gecersizligi artefakt ve state etkisi uretemez;
  ret audit'i cagiranda. Sira/dedup uygulamasi TBP-169 inbox'una ait.
- Kanit: PR #130 (squash 3efd6f7), CI 6/6, agy 5 tur sonrasi TEMIZ.

### REVIEW | TBP-169 | 2026-12-22 | ACCEPTED
- Append-only artefakt + degismez dedup-binding: ayni saglayiciOlayId
  yalniz birebir ayni payload icerigiyle Tekrar dondurur; niyet_beyani
  dahil herhangi bir alan farki PAY_OLAY_UYUMSUZ Ret (olayId:null).
  Karantina kaydi sonradan cozulen deneme replay'i bozmaz (tur-4 P1).
- Niyet cozumu uc-kollu fail-closed: deneme ref'i tam-1 eslesme, beyan
  var olmali ve cozumle celismemeli; aksi niyetsiz karantina — yetim
  niyet FK ihlaliyle kaydedilemez.
- INV-PAY-002 replay/sira: §5.3 monotonik karantina, kapali denemede
  yalniz Basari-kapanmis denemeye Iade; unique/xmin bounded retry +
  IkinciGecis deterministik sonuc uretir.
- Kalici risk: eszamanli ilk-kayit unique/xmin yarisi runtime'da
  dogrulanmadi (statik review; bounded retry + ikinci gecis mevcut).
  Ileride ayrik race testi dusunulebilir.
- Kanit: PR #131 (squash f389240), CI 6/6, codex 6 tur sonrasi TEMIZ.

### REVIEW | TBP-170 | 2026-12-22 | ACCEPTED
- §5.4 concurrency claim'i artik statik degil kanitli: gercek-eszamanli
  iki alimda tam-biri-kazanir semantigi {Islendi, Tekrar} ve {Islendi,
  Ret UYUMSUZ} kumeleriyle; kaybeden tarafin hata yolu (unique 23505
  veya bounded-retry + ikinci gecis) sayac kanitiyla dogrulandi.
- Gozlem araci dogru katmanda: EF10'da SaveChanges batch hatasi komut
  interceptor'una dusmez; ISaveChangesInterceptor.SaveChangesFailed
  zorunlu. Dedup SELECT rendezvous'u ReaderExecutedAsync'te — kapının
  erken acilip yarisi serbest birakmasi engelli.
- Deterministik ayrim dogru tasarlandi: ayni-niyet yarisi 23505/xmin
  arasinda non-deterministik oldugundan BenzersizIhlalSayisi yalniz
  farkli-niyet senaryosunda assert ediliyor; ayni-niyet yolu
  DedupOkumaSayisi >= 3 ile kanitlaniyor.
- Kanit: PR #132 (squash 0d9d822), CI 6/6, codex 3 tur sonrasi TEMIZ.

### REVIEW | TBP-172 | 2026-12-22 | ACCEPTED
- Offline lisans kaniti Licensing uretimli, cihaza/tenant'a bagli, imzali
  ve dogrulama fail-closed; istemci otorite degil. Imza, kid bilinmiyor,
  sure, cihaz/tenant uyumsuzlugu, saat geri ve askida/geri alindi negatif
  testleri mevcut.
- Sure karari ilerleyen zamanla (max(sonGorulen, simdi)) verildiginden
  bitis aninda tolerans icinde saat geri alma yeniden gecerlilik uretmez.
- Acik risk: sonGorulen kalici saklamasi ve Flutter dogrulayici kapsam disi.
- Kanit: PR #133 (squash 5c86aac), CI 6/6, codex 3 tur sonrasi TEMIZ.

### REVIEW | TBP-173 | 2026-12-22 | ACCEPTED
- Limit guard'i kilitsiz check-then-act degil: FOR UPDATE altinda sayim;
  deterministik yaris testi (pg_stat_activity ile tum komutlarin kilitte
  beklemesi kanitli; kilit kaldirilinca test duser).
- Tenant siniri: kilit ve tum transaction ici sorgular tenant_id ile sinirli;
  cross-tenant kayit DEV_BULUNAMADI.
- Atomiclik: abonelik+lisans+cihaz gecisleri tek SaveChanges; kirli context
  sessiz commit yerine fail-closed.
- Acik risk: control-plane audit kaydi henuz yazilmiyor (endpoint/aktor
  kompozisyonu gelince ayri is; handoff'ta kayitli).
- Kanit: PR #134 (squash e5f0aa4), CI 6/6, codex tur-1 bulgulari kapali,
  agy tur-2 TEMIZ.

### REVIEW | TBP-174 | 2026-12-22 | ACCEPTED
- Tek karar noktasi: matris Licensing'de uretilir, Sync yalniz port tasir;
  Sozlesmeler yalniz primitif — modul siniri korunur (Mimari 83/83).
- 'Kuyrukta kalir' kanitli: lisans ret'i kayitlanmaz; LIC_SUSPENDED
  istemcide Pending + deneme butcesi harcanmaz; aktiflesince ayni zarf
  kabul (server + istemci testleri).
- Acik risk: sync intake'in canli endpoint tuketici yok; denetim bagli
  degilse intake eski davranisi surdurur (secilen ara-donem tasarlama —
  sozlesme notu + handoff).
- Kanit: PR #135 (squash ea3a72f), CI 6/6, codex 5 tur -> TEMIZ.

### REVIEW | TBP-175 | 2026-12-22 | ACCEPTED
- Deterministik kanit: niyet-resolve rendezvous iki tx'i ayni stale
  xmin ile yazdiriyor — kaybedenin UPDATE'i 0 satir, retry sonucu tek
  {Islendi, SirasiBelirsiz} kumesi + 2 artefakt + tek terminal state.
- Yol ayirt edici sayac dogru: sonIslenen okumasi iki dalda da ortak,
  IkinciGecis'e ulasmaz — seri calismada sayac 2'de kalir.
- Karar kaydi: advisory lock benimsenmiyor (§4.4 onkosulu yok); spec
  §5.4 notu ve §7 satiri kodla uyumlu.
- Reviewer: codex, 2 tur -> TEMIZ. Kanit: PR #136 (squash 209f290),
  CI 6/6.

- ACCEPTED TBP-176 (PR #137). Reviewer: codex, 4 tur -> TEMIZ.
  Tur bulgulari (giderildi): cascade'de lisans FOR UPDATE eksikligi (eszamanli
  aktivasyon sizintisi), tam-cihaz-taramasi, eszamanli revoke catismasi
  (lisans komutu state kosullu oldu), izlenen entity'nin EF onbelleginden
  donmesi (kilit sonrasi ReloadAsync), kirli baglamda sessiz veri kaybi
  (fail-closed ret), zayif rollback kaniti (commit veto + calisan UPDATE
  sayaci). Kanit: GS-TBP-176-01..11, CI 6/6.

### REVIEW | TBP-177 | 2026-12-22 | ACCEPTED (insan onayi)
- P13-GATE: faz cikisi insan onayi ile kapatildi. 11/11 is Done
  (TBP-166..176, PR #127-137, her biri CI 6/6 + codex/agy temiz tur);
  sozlesme §7 dogrulama matrisi per-ticket kanitla karsilandi; §8 defer
  kayitlari acik ve belgeli.
- Bilinen sinirlar beyan edildi: worker hosting wiring, sync intake
  endpoint tuketicisi, Flutter offline dogrulayici, provider vendor
  secimi — sonraki fazlarin/ayri ticket'larin kapsami.
- Siradaki: P14 giris GATE'leri karsili — TBP-178'den devam.

### REVIEW | TBP-179 | 2026-12-22 | ACCEPTED
- Doc-only sozlesme ticket'i: rapor source'lari, aggregation ownership,
  notification kurallari. Reviewer: codex, 7 tur -> TEMIZ.
- Tur bulgulari (giderildi): INV-REP/INV-NOT ilani kayit-defteri paritesi +
  INV-GOV-002 yetkisi gerektiriyordu (Global_Invariantlar eklentisi geri
  alindi, kayit deferred); operator bildiriminin Master DB vaadi kapali
  whitelist'i ihlal ediyordu (ayri SOT kararina deferred); SOT-INV-003
  projection authoritative sutundan cikarildi; SOT-OBS-001 fiziksel kaynagi
  Telemetry store olarak ayrildi; damga kurallari kalici projection vs
  anlik kompozisyon icin tutarli hale getirildi; ayrı report store'a
  INV-TEN-001 paritesi eklendi; dis kanal at-least-once + idempotency-key
  kurali yazildi; Susturuldu terminal state'i Karantina'dan ayrildi.
- Kanit: PR #138 (squash 5cc0956), CI 6/6. Test/harness kapsami yok
  (doc-only; calistirilmadi).
- Siradaki: TBP-180 yonetici dashboard'u.

### REVIEW | TBP-180 | 2026-12-22 | ACCEPTED
- Yonetici dashboard'u: GET /api/v1/yonetici-dashboard — TenantOturumu +
  DogrulanmisTenantBaglami, tek tenant baglantisinda 4 sahip domain query
  contract'indan anlik kompozisyon (SOT-REP-001, kalici projection yok).
- Reviewer: bagimsiz subagent (kullanici talimatiyla codex yerine), 3 tur
  -> TEMIZ. Tur-1 bulgulari (giderildi): para alanlari ham decimal
  donuyordu — ParaTutari contract'iyla uyumsuz (ParaYanit kalibina
  gecildi); entegrasyon testleri buggy sekli kanitliyordu (ParaKontrol
  helper'i ile tutar+paraBirimi assert edildi); teslimat durum sorgusuna
  acik-durum filtresi eklendi.
- Kanit: PR #139 (squash 077c511), CI 6/6. Odakli kapsam: Entegrasyon
  dashboard 4/4 + fikstur, Birim Reporting 2/2, Mimari 83/83, format
  verify temiz, Release build 0 hata. Tam Entegrasyon/Birim suite'leri
  kosulmadi (onceki kosularda konteyner Npgsql timeout'lari).
- Deferred: UI ekrani, tenant-timezone gun tanimi, detay raporlar
  (TBP-181/182/184), kalici dashboard projection, bildirimler.
- Siradaki: TBP-181 satis raporlari.

### REVIEW | TBP-180 duzeltme: OpenAPI 3.1 null yazimi | 2026-12-24 | ACCEPTED
- Kapsam: 21 `nullable: true` -> 3.1 null yazimi, `nullable` yasagi
  (dogrula.mjs), yeniden uretilen Flutter ve admin-web client'lari.
- Reviewer: bagimsiz subagent, 1 tur -> P0/P1/P2 yok, 2 P3 ertelendi
  (kaynak: o isin oturum raporu). Codex kota siniri nedeniyle kosmadi.
- Merge: PR #142 (squash 989487a), CI 5/6. Kirmizi kalan sozlesme job'i
  oasdiff kirici=true oldugu icin yazar disi GitHub onayi arar; proje
  sahibi bu job kirmiziyken merge kararini 2026-12-24'te acikca verdi
  (Human Gate). Sunucunun dondurdugu JSON degismedi.
- Risk: HIGH (dis API contract'i); PR'a once MEDIUM yazilmis, merge
  sonrasi duzeltildi. HIGH kapilari merge sonrasi degerlendirildi
  (2026-12-24):
  - Build/lint, unit, integration: PR CI'i Birim 595/595, Mimari 83/83,
    Entegrasyon 1149/1149. Contract: validate PASS, 54/54.
  - Test Oracle: beklenen degeri sabit null_alan_test.dart ve
    dogrula.test.mjs, once kirmizi sonra yesil.
  - Rollback: migration yok. Revert merge-tree ile denendi (build/test
    kosulmadi): 562aed5 uzerinde yalniz iki docs/status dosyasi cakisiyor.
    PR #149 sonrasi (6a9f1c1, c4ed81e) null_alan_test.dart da cakisiyor;
    revert'te #149'un Satis testi korunur, #142'nin testleri cikarilir.
  - Security, concurrency, idempotency, audit, E2E: N/A; PR backend'e
    dokunmadi, degisiklik contract, contract dogrulayicisi, uretilen
    client'lar ve testleriyle sinirli.
  - Observability: ayri dogrulama yapilmadi; sunucu runtime'i degismedi.
- Kanit: tupbayi-handoff.md, ayni baslikli WORK_DONE kaydi.

### REVIEW | TBP-181 | 2026-12-22 | ACCEPTED
- Gunluk satis raporu: rapor_satis_gun trigger-beslemeli Sales domain
  projection'i + GET /api/v1/satis-raporlari/gunluk (sozlesme 2/4 —
  domain-ici rapor sahip domain'de, ledger-turetilmis, uyum damgali).
- Reviewer: bagimsiz subagent, 2 tur -> TEMIZ. Tur-1 bulgulari
  (giderildi): P1 tup.rapor_uyum tablo adi Accounting'inkiyle cakisip
  CHECK'leri catisiyordu -> rapor_satis_uyum olarak ayrildi; P2 is_gunu
  session TimeZone'a bagliydi -> AT TIME ZONE 'Europe/Istanbul' sabitli;
  P2 'satis-ters:' idempotency prefix'i client-spoofable'di ->
  SATIS_ANAHTAR_REZERVE guard'i + kanit testi; P3 UyumKalemi.Anahtar
  cift-kodlama. Tur-2 yalniz yorum-nit (giderildi).
- Kanit: PR #140 (squash 924557b), CI 6/6. Odakli kapsam: Entegrasyon
  62/62, Mimari 83/83, format verify temiz, Release build 0 hata,
  contracts validate PASS. Tam Entegrasyon suite'i CI'da kosuldu
  (1144/1145 -> sayac fix sonrasi 6/6); tam Birim suite CI'da 595/595.
- Siradaki: TBP-182 tup ve arac envanter raporlari.

### REVIEW | TBP-182 | 2026-12-22 | ACCEPTED
- Tup ve arac stok raporu: GET /api/v1/envanter-raporlari/tup-arac —
  Inventory lokasyon-detay ve Cylinders Aktif emanet query contract'larindan
  Reporting anlik kompozisyonu (sozlesme 2/3.2-b/4).
- Reviewer: bagimsiz subagent, 2 tur -> TEMIZ (kaynak: PR #141 aciklamasi).
  Tur-1 bulgulari (giderildi): lokasyon left join'i, deterministik
  siralama, kenar durum testi. Codex review'u kota siniri nedeniyle
  tamamlanmadi (PR #141 yorumu); inline bulgu yok.
- Kanit: PR #141 (squash 8b58102), CI 6/6; main CI 6/6 — Entegrasyon
  1149/1149, Birim 595/595, Mimari 83/83. Odakli kapsam: Entegrasyon 4/4,
  format verify temiz, Release build 0 hata, contracts validate PASS.
- Kayit notu: merge sonrasi, 2026-12-24'te PR ve CI kanitindan yazildi;
  yerel test kosusu tekrarlanmadi.
- Siradaki: TBP-183 cari ve finans raporlari.

### REVIEW | TBP-183 | 2026-12-24 | ACCEPTED
- Cari ve finans raporlari: kart/banka net kirilimi migration'i, GET
  /api/v1/finans-raporlari/kasa-gunluk ve /cari-bakiye, contract + iki
  client (SOT-ACC-001/002, INV-FIN-001/002/004, INV-TEN-001/004).
- Reviewer: bagimsiz subagent, 2 tur -> P1/P2 yok. Tur-1: P1 yok, 2 P2, 5
  P3. Giderilen P2: duvar saatine bagli test beklentisi; migration'in
  projection'i rapor_uyum kaydi birakmadan ezmesi (sozlesme 3.3).
  Giderilen P3: istemci anahtariyla vade dilimi kaydirma, kasa raporunda
  satir/damga snapshot'i, dashboard alan aciklamasi, yaniltici yorum.
  Ertelenen P3: ParaCoz iki ondalik siniri (onceden var, ayri is). Tur-2:
  iki metin bulgusu (arayuz yorumu, belge noktalamasi) giderildi. Codex
  review'u kota siniri nedeniyle tamamlanmadi (PR #143 yorumu).
- Reviewer'in kendi olcumu (gecici PostgreSQL): migration ve rebuild
  rastgele veride bagimsiz hesapla ayni; cari mahsup SQL'i 373 musteride 0
  fark; yukseltme sirasinda eszamanli yazimda deadlock yok.
- Kanit (yerel, odakli): Entegrasyon 171/171, Birim 595/595, Mimari 83/83,
  format temiz, Release build 0 hata. PR #143 CI'i 3864b86 icin 6/6.
  #142 sonrasi main alindi: client'lar yeniden uretildi (fark yok), ayni
  odakli kapsam yesil, contracts 54/54, tup_api 9/9.
- Kapanis: PR #143 CI'i son head e52ee26 icin 6/6 (Entegrasyon 1180/1180,
  Birim 595/595, Mimari 83/83); squash merge 562aed5, agaci e52ee26 ile
  ayni. Bagimsiz incelemenin Codex yerine alt ajanla yapilmasi proje
  sahibinin karari (2026-12-24).
- main CI: 562aed5 kosusu kirmizi bitti. Testler gecti (1180/1180), hata
  PostgreSql test container'inin kapatilmasinda (Test Collection Cleanup
  Failure, TaskCanceledException). Ayni agac PR'da 6/6 yesildi; TBP-183'u
  iceren sonraki main commit'i 7c6ec00 6/6 yesil (Entegrasyon 1183/1183).
  Kapatmanin neden zaman asimina ugradigi bulunmadi.
- Risk: HIGH (finansal projection migration'i, dis API contract'i).
  Kapilar kapanista degerlendirildi (2026-12-25):
  - Build/lint, unit, integration, contract: PASS; yukaridaki kanit ve
    e52ee26 CI'i.
  - Security: PASS; Rapor_BeltecsizVeOperator_KararliRet (401/403),
    Rapor_BaskaTenantVerisi_Sizmaz.
  - Concurrency: yukseltme sirasinda eszamanli yazim reviewer olcumuyle
    denendi, deadlock yok. Kasa raporu snapshot'inin yaris testi yok.
  - Idempotency: rapor uclari yalniz okur. Cari POST uclarinda ayrilmis
    onekli anahtarin 400 reddi MusteriCariApi testlerinde.
  - Rollback/recovery: yazili plan handoff kaydinda (uclar revert,
    migration forward-only, projection ledger'dan yeniden uretilir).
    Geri donus kosularak denenmedi.
  - Audit: migration'in degistirdigi degerler rapor_uyum'a yazilir, tablo
    append-only; UygulaAsync_RaporKasaNetSurumu_* testleri.
  - E2E: N/A; UI ekrani kapsam disi.
  - Test Oracle: beklenen tutarlar testlerde sabit.
  - Observability: karsilanmadi, istisna. Iki rapor ucu yalniz ortak
    TraceId header'ini tasir; rapor_uyum'u okumaz. Tabloya migration ve
    uyumlastirici yazar, uyumlastirici uretimde henuz cagrilmiyor. Uc
    gecikmesi olculmuyor, backend'de metric altyapisi yok. Proje sahibi
    olcumu 2026-12-25'te TBP-203'e erteledi (Human Gate).
- Acceptance (TBP-183 plani, proje sahibinin 2026-12-24 onayi):
  - Ters kayitta kart/banka toplami gun sonuyla ayni:
    RaporKasaGun_NakitDisiTahsilatTerslenince_GunSonuKirilimiylaAyniNetiTasir.
  - Vade dilimleri ve vadesiz borc acik borca esit: CariBakiye_* testleri,
    reviewer olcumu (373 musteri, 0 fark).
  - Damgalar ve RAPOR_KAYNAK_YOK:
    KasaGunluk_KapaliVeAcikGun_TutarlarGunSonuVeDamgalar,
    Rapor_KaynakYok_RaporKaynakYok.
  - 401/403 ve cross-tenant: Security satirindaki testler.
  - Migration sonrasi rebuild ayni sonuc:
    Rebuild_AyniLedgerdanAyniProjectionIkiKezUretir, reviewer olcumu.
- Kapanis kaydi incelemesi (PR #153): bagimsiz subagent, 1 tur, 61bc6ab ->
  REQUEST_CHANGES; P0/P1 yok, 3 P2, 4 P3. Metin bulgulari giderildi,
  observability yukaridaki istisna karariyla kapandi. Duzeltilen metin
  ikinci tur incelenmedi.
- Bilinen sinir: kasa raporunun snapshot duzeltmesi icin yaris testi yok
  (kod incelemesiyle dogrulandi); ayrilmis onekli anahtarla onceden kabul
  edilmis istegin tekrari artik 400 alir.
- Siradaki: TBP-184.

### REVIEW | TBP-184 | 2026-12-25 | ACCEPTED
- Teslimat ve kurye raporlari: Delivery projection'i ve migration'i, GET
  /api/v1/teslimat-raporlari/performans ve /kurye-dispatch, dashboard
  satis/teslimat gununun Istanbul'a gecisi, contract + iki client
  (SOT-DEL-001/002, SOT-ORD-001/002, SOT-FLT-001/002, SOT-REP-001).
- Kapanis: PR #152 CI'i 2e1b39a icin 6/6 (Entegrasyon 1279/1279, Birim
  601/601, Mimari 83/83, contracts 54/54). Sonraki commit yalniz bu kayitlari
  degistirir; merge onun CI'i 6/6 olunca yapilir. Kod incelemesinde acik
  bulgu yok.
- Onceki head 7223bda'nin CI'i kirmiziydi: test havuzlari kapatilmadigi icin
  PostgreSQL baglanti siniri doldu (53300). 2e1b39a test sinifina
  ClearAllPools ekledi; uretim kodu degismedi. Bu tek satir ayrica
  incelenmedi, kaniti 2e1b39a CI'i.
- Reviewer: bagimsiz subagent.
  - PR'in ilk hali (df7a65c): REQUEST_CHANGES. Teslimat gunu UTC'ye gore
    kesiliyordu; performans raporu projection yerine canli tablolardan
    okuyordu; kurye raporunda tarih araligi yoktu. Ucu de giderildi.
  - Duzeltilmis hal: ACCEPTED, P1/P2 yok, 3 P3. Giderilen: TRUNCATE
    projection'i sessizce bosaltabiliyordu (trg_rtg_truncate); kurye
    raporunun tek snapshot'ini koruyan test yoktu. Belgeye yazilan: once
    migration, sonra uygulama yayin sirasi (handoff).
  - Bu iki duzeltmenin farki ayrica incelendi: ACCEPTED, yeni bulgu yok.
    Migration adimi iki kez hatasiz kostu, TRUNCATE reddedildi, sonraki
    kapanis ve rebuild etkilenmedi (gecici PostgreSQL 18.0).
- Reviewer'in kendi olcumu (gecici PostgreSQL 18.0): trigger sayimi ile
  beklenen satirlar arasinda fark 0; 200 kapanis ve 450 rebuild birlikte
  kostu, hata ve fark 0; backfill gece yarisinin iki yanini dogru gune
  yazdi, ikinci kosuda sonuc degismedi.
- Kanit (yerel, odakli): Entegrasyon 150/150, Birim 600/600, Mimari 83/83,
  format temiz, Release build 0 uyari 0 hata; contracts 54/54, kirici
  degisiklik yok; tup_api 10/10; admin-web 4/4. Tam entegrasyon suite'i
  yerelde kosulmadi, CI'da kostu (Kapanis).
- Risk: HIGH (rapor projection migration'i, dis API contract'i).
  - Build/lint, unit, integration, contract: yerelde PASS (yukarida).
  - Security: Rapor_YetkisizVeOperator_KararliRet (401/403),
    Rapor_IkiTenantDolu_HerBiriYalnizKendiVerisiniGorur.
  - Concurrency: Projection_EszamanliKapanisVeUyum_ToplamKorunur,
    Performans_EszamanliYazim_SatirVeDamgaAyniKesitten,
    KuryeDispatch_AradaCommit_UcKaynakAyniKesitten.
  - Idempotency: rapor uclari yalniz okur; terminal teslimatin yeniden
    guncellenmesi Projection_IadeKapanisi_TeslimatiIkinciKezSaymaz.
  - Rollback/recovery: Uyum_RebuildDeterministik_DriftKaydaYazilipOnarilir,
    Migration_OncekiSurumdenYukseltme_GecmisTeslimatlariToplar. Geri donus
    kosularak denenmedi.
  - Audit: uyum sonucu append-only rapor_teslimat_uyum'a yazilir;
    uyumlastirici uretimde henuz cagrilmiyor.
  - E2E: N/A; UI ekrani kapsam disi.
  - Test Oracle: beklenen sayilar testlerde sabit.
  - Observability: karsilanmadi, istisna. Uclar ortak TraceId header'ini
    tasir, gecikme olculmuyor. Proje sahibi TBP-184 icin de gecikme
    olcumunu 2026-12-25'te TBP-203'e erteledi (Human Gate).
- Dogrulanmadi: tenant runtime rolunun yeni tablodaki yetkisi. Yayindan once
  ortamda kontrol edilmeli (handoff).

### REVIEW | TBP-126 duzeltme: Satis yaniti zaman alani adlari | 2026-12-24 | ACCEPTED
- Kapsam: SatisUclari.SatisYanit'ta uc alan adi (...ZamaniUtc) ve
  SatisApiEntegrasyonTests'e 3 test. Sozlesme ve client'lar degismedi.
- Reviewer: bagimsiz subagent (Codex kullanim limiti nedeniyle inceleyemedi),
  1 tur, 4461dc4 -> TEMIZ; P0/P1/P2 yok.
- P3-1 (giderildi): testler tamamlanmaZamaniUtc'nin OlusturmaZamani'ndan
  beslenmesini yakalamiyordu; taslak tamamlama testi iki ani ayirir. Kaniti
  yazarin mutasyon kosusu; bu test eki yeniden incelenmedi.
- P3-2 (giderildi): handoff kaydindaki eski commit/PR satiri guncellendi.
- Kanit: inceleyen yeniden kostu: SatisApiEntegrasyonTests 17/17, Mimari
  83/83, format temiz, Release build 0/0; tum satis yanitlarinin anahtarlari
  openapi.json ile ayni. CI 6/6 (4461dc4).
- Risk: HIGH (dis API contract etkisi; kullanici karari 2026-12-24). Rollback
  calistirilarak denenmedi, observability icin ayri dogrulama yapilmadi.
- Deferred: satis yanitinda null beyanlari (ayri is).

### REVIEW | TBP-102 duzeltme: para tutari istek bicimi | 2026-12-24 | ACCEPTED
- Kapsam: TenantUcYardimcilari.ParaCoz sozlesme deseni kontrolu,
  ParaTutariBicimTests, MusteriCariApi ve SatisApi 400 testleri.
- Reviewer: bagimsiz subagent, 2 tur, statik okuma -> TEMIZ. Tur-1: uretim
  kodunda P1/P2 yok; P3 (desen sozlesmeyle karsilastirilmiyor) ve yaniltici
  test yorumu giderildi. Tur-2: ikisi de kapandi, yalniz bu kaydin guncelligi
  icin P3 (giderildi). Codex kullanim limiti nedeniyle inceleme yapamadi;
  insan karari: bagimsiz incelemeyi alt ajan yapar.
- Diff disi, onceden var olan bulgular handoff kaydinda.
- Kanit: PR #144, aacc889 CI 6/6: Entegrasyon 1170/1170, Birim 595/595,
  Mimari 83/83. Factory job'i ilk denemede diff disi kararsiz test
  TEST-TBP-238-LOCK-01 ile dustu (348/349), ikinci denemede gecti; test
  ayri is olarak ele aliniyor. Ayrinti: tupbayi-handoff.md.

### REVIEW | TBP-126 duzeltme: Satis yaniti null beyanlari | 2026-12-24 | ACCEPTED
- Kapsam: openapi.json Satis ve SatisKalemiSonucu'nda 13 null beyani, yeniden
  uretilen iki client, SozlesmeSemasi ve sozlesme uyum testleri.
- Reviewer: bagimsiz subagent (Codex yerine; kullanici karari), 1 tur, commit
  oncesi diff -> P0/P1 yok; 1 P2, 4 P3.
- P2 (insan karariyla kapandi): oasdiff degisikligi breaking sayar; CI kapisi
  PR yazarindan farkli bir hesabin guncel onayini ister. Onay alinmadi;
  kullanici PR'in kapi kirmiziyken merge edilmesine karar verdi (2026-12-24).
- P3-1 (giderildi): SozlesmeSemasi beyan edilmemis alani geciriyordu; artik
  ihlal sayar. Kaniti yazarin mutasyon kosusu; bu ek yeniden incelenmedi.
- P3-2 (kabul edilen sinir): SozlesmeSemasi ofsetsiz date-time'i ve sonu satir
  sonlu para metnini gecerli sayar; bugunku cikti etkilenmez.
- P3-3 (giderildi): yeni Flutter testinin red-green kaniti olmadigi handoff'a
  yazildi.
- P3-4 (giderildi): PR #144 sonrasi main alindi, satis testleri yeniden kosuldu.
- Reviewer kaniti: alan listesi tam (8 + 5), fazla nullable yok; eski
  sozlesmeyle 5/5 kirmizi; dolu tipler bozulunca kirmizi. SatisApi 19/19,
  contracts validate PASS, test 54/54. Generator'i calistirmadi.
- Kanit: PR #149 (squash 2156771), CI 9f2afd7: 5/6 yesil, kirmizi yalniz onay
  adimi; Entegrasyon 1206/1206, Birim 595/595, Mimari 83/83.
- Risk: HIGH (dis API contract etkisi).

### REVIEW | TBP-126 duzeltme: POS Turkce tutar girisi | 2026-12-24 | ACCEPTED
- Kapsam: `paraCoz` / `sunucuTutariCoz` ayrimi, POS tutar alani hatalari ve
  gonderim kapisi, tek kez derlenen satis istegi (flutter/apps/tup_desktop).
- Reviewer: bagimsiz subagent (Codex kullanim limiti nedeniyle
  inceleyemedi), 2 tur -> TEMIZ; P0/P1 yok. Tur-1 P2 (giderildi): "0" ile
  acilan fiyat alaninda `1.000` yazimi `01.000` olup reddediliyordu ->
  bastaki sifir kabul edildi, 3 test. P2 (giderildi): satis gonderilirken
  alanlar degistirilebiliyordu, ekrandaki tutar kaydedilenden farkli
  gorunebiliyordu -> gonderim surerken alanlar kilitlenir. Tur-2 iki
  duzeltmeyi inceledi: alti gonderim sonucunda kilit kalkti, tek POST gitti,
  kuyruktaki govde gonderilenle ayni.
- P3 (ertelendi): alan hatasi dar pencerede dugmeleri asagi iter; tutar ust
  siniri yok; hata bandi sonraki gonderime kadar kalir.
- Kanit: tupbayi-handoff.md, ayni baslikli WORK_DONE kaydi. Reviewer
  cozucuyu bagimsiz referansla ~2 milyon metinde karsilastirdi, fark yok;
  6 mutasyonun hepsini testler yakaladi.
- CI: PR #146, 6/6 (477b4be); sonraki main birlestirme commit'lerinin
  CI sonucu merge oncesi PR'da kontrol edilir.
- Deferred (bu PR'dan once de vardi): gonderim surerken "Çıkış" yapilip ag
  hatasi olursa satis kuyruga alinmiyor; kuyruga yazma hatasi yakalanmiyor.
  Ikisinde de kullanici mesaj gormuyor.

### REVIEW | TBP-238 (test bakimi) | 2026-12-24 | ACCEPTED
- TEST-TBP-238-LOCK-01 yarisi giderildi; yalniz test dosyasi degisti.
- Reviewer: bagimsiz subagent, 2 tur -> ACCEPTED. Tur-1 BLOCKED (P2):
  baslama sinyali ayni release'in kilitAl yarisini sinamaz hale
  getiriyordu -> iki hat ayni tikte baslatilacak sekilde yeniden yazildi.
  Tur-2 uc P3: iki koruma birden bozulunca test asili kaliyordu -> 30 sn
  zaman asimi; handoff'ta okuma sayisi ve gecikme siniri ifadesi
  duzeltildi.
- Son inceleme (PR #147, 9e5114c): konuyu gormemis yeni bir subagent ->
  ACCEPTED, iki P3. Yarisan iki dagitimin sahibi ayni olmustu, eski testin
  yakaladigi "yalniz ayni sahip reddedilir" mutanti kaciyordu -> sahipler
  yeniden farkli (ship.sh / ship.sh-2). Zaman asimi yorumu duzeltildi.
  Bu iki duzeltme mutasyonla kanitli, ayrica incelenmedi.
- Codex incelemesi kota dolu oldugu icin tamamlanmadi; kullanici karariyla
  yerini alt ajan aldi (2026-12-24).
- Kanit (reviewer): test dosyasi 20/20; tek okuma gecikmesi 32/32, rastgele
  gecikme 60/60 yesil (eski test 5/32 ve 20/30 kirmizi); kilit ve durum
  korumasi mutantlari testi dusuruyor. PR CI 6/6 (9e5114c).
- Acik: farkli release'ler arasi ortam kilidi dogrudan sinanmiyor
  (onceden de yoktu).

### REVIEW | TBP-126 duzeltme: POS dar pencere yerlesimi | 2026-12-24 | ACCEPTED
- Kapsam: POS kart genislikleri, kayan kart icerigi, sabit uyari ve dugmeler;
  parcali Cari kosulu; musteri aday listesi (flutter/apps/tup_desktop).
- Reviewer: bagimsiz subagent, 2 tur -> TEMIZ; P0/P1 yok. Tur-1 P2
  (giderildi): tur dugmelerinin 160 px siniri tam dort satira denk gelip
  besinci satiri belirtisiz gizliyordu -> 184 px, yarim satir gorunur. Tur-1
  P3 (giderildi): uyari, ekranda gorunmeyen Indirim alanini isaret
  edebiliyordu -> kart o alana kayar.
- P3 (ertelendi): musteri seciliyken 1264x681'de Genel Toplam kayan alanda
  kalir (secilen yerlesimin sonucu; tutar odeme kartinda gorunur); 1280x649'da
  3 arac ve 40 turle fiyat alani kaydirmadan gorunmez; Windows metin boyutu
  %125 iken gizli tur satirinin ipucu kaybolur; listenin gorunmeyen
  kismindaki hatali kaleme otomatik kayilmaz.
- Kanit: tupbayi-handoff.md, ayni baslikli WORK_DONE kaydi. Reviewer eski
  kodda testlerin dustugunu, tek tek geri alinan 8 degisikligin her birinde
  ilgili testin kirmizi oldugunu gordu.
- CI (2026-12-25): PR #150, 6/6 (0e098bc); merge 0642670, main CI yesil.

### REVIEW | TBP-162 duzeltme: POS ag hatasinda satis kaybi | 2026-12-24 | ACCEPTED
- Kapsam: gonderim/cikis kilidi, ekran kapaliyken kuyruga yazma, kuyruga
  yazim hatasinin gosterimi (flutter/apps/tup_desktop).
- Reviewer: bagimsiz subagent, 5 tur; P0/P1 yok. 1. ve 4. tur
  REQUEST_CHANGES; 2., 3. ve 5. tur ACCEPTED. 5. turun son notunun duzeltmesi
  yeni bir turdan gecmedi, testle kanitli.
- P2 (giderildi): oturum sahibi bilinmiyorken ekran kapanirsa satis sessizce
  kayboluyordu -> hata yayilir. Ayni desen kuyruk bagli degilken de vardi,
  o da giderildi. 2 test, once kirmizi.
- P2 (giderildi, onceden de vardi): yanitsiz istekte "Satış tamamlanamadı" ve
  "Oturum sahibi doğrulanamadı" metinleri satisin sunucuya islenmis
  olabilecegini soylemiyordu; bastan girilen satis yeni anahtarla iki kez
  islenebilirdi -> metin duzeltildi. 2 test, once kirmizi.
- P3 (3. tur, giderildi): cozumlenemeyen 2xx ve 5xx yanitinda da ayni kesin
  metin cikiyordu, baslik govdeyle celisiyordu -> yalniz 3xx/4xx ret sayilir,
  kalaninda baslik "sonucu bilinmiyor". 6 test, once kirmizi.
- P2 (4. tur, giderildi, onceden de vardi): 409 SATIS_IDEMPOTENCY_CONFLICT
  onceki gonderimin kayitli oldugunu kanitlar, ekran "Satış tamamlanamadı"
  diyordu -> ayri baslik ve metin. 1 test, once kirmizi.
- P3 (5. tur, giderildi): metin olmayan `code` (or. ag gecidinden 503) uyariyi
  dusuruyordu -> kod yok sayilir, uyari gosterilir. 2 test, once kirmizi.
- P3 (giderildi): cikis sonrasi davranisi fazla vaat eden yorum/test adi; ayni
  karede cift dokunus ve uyari govdesi testleri. P3 (ertelendi): ekran
  kapaliyken yazilan zarfin gonderimi sonraki senkrona kalir; uygulamada
  genel hata isleyicisi yok.
- Kanit: tupbayi-handoff.md, ayni baslikli WORK_DONE kaydi. Ilk turda kacan
  mutasyonlar yeni testlerle yakalaniyor.
- CI (2026-12-25): PR #151, 6/6 (9d9f735); merge 38e6261, main CI yesil.

### REVIEW | TBP-126 / TBP-102 duzeltme: gecersiz tutar degeri 400 | 2026-12-24 | ACCEPTED
- Kapsam: SatisUclari giris kurallari, TenantUcYardimcilari ust siniri ve
  22003 yaniti, MusteriCariUclari cari hareket yolu, SatisApi /
  MusteriCariApi / ParaTutariBicim testleri.
- Reviewer: iki tur, iki ayri bagimsiz subagent, statik okuma (test
  kosmadilar). 1. tur: P1 yok, P2 bir, P3 bes baslik. 2. tur
  (aacc889..cbf5020): P1/P2 yok, P3 dort, test boslugu iki.
- P2 (gerekcesiz indirim hala 500) giderildi, test-first.
- Giderilen P3: /tamamla indirim degeri testi, 22003 icin uyari logu, ic
  hatanin 500 kaldiginin testi, eskimis test yorumu.
- Acik P3: tutar disi gecersiz girdiler, tasan ters kayit ve birikimli
  toplam dolunca gecerli isteklerin reddi; rapor_satis_gun ve kasa
  toplamlarinin tasmasi ayrica testli degil. Ayrinti handoff kaydinda.
- 2. turun P3'leri giderildi: uyari loguna tenantId (test-first), indirim
  kuralinin kaynagini yanlis gosteren yorum, handoff'taki kod degisikligi
  listesi ve 12/12 kaniti. /tamamla'da gecerli indirim testi eklendi.
- 2. turdan acik kalan test boslugu: tutar disi veritabani hatasinin 500
  kaldigi yalniz completeSale'de testli; completeDraftSale ve cari hareket
  ayni suzgeci kullanir.
- 2. turda bulunan, onceden var olan: /tamamla'da tutarsiz gonderilen
  indirimGerekcesi sessizce yok sayilir; sifir indirimde 200 karakteri asan
  gerekce kabul edilir (sozlesme maxLength 200). Duzeltilmedi.
- 2. turdan sonraki duzeltmeler ayrica incelenmedi.
- Kanit: tupbayi-handoff.md, ayni baslikli WORK_DONE kaydi.
- CI (2026-12-25): PR #148, 6/6 (3b62142), Entegrasyon 1221/1221; merge
  a6ce0d4, main CI yesil.

### REVIEW | TBP-126 duzeltme: POS satisinda kasa baglami | 2026-12-25 | ACCEPTED
- Kapsam: GET /api/v1/kasalar (sozlesme, PosUclari, uretilen istemciler), POS
  kasa/musteri/lokasyon kapilari ve testleri (flutter/apps/tup_desktop).
- Reviewer: bagimsiz subagent, 2 tur. 1. tur REQUEST_CHANGES, 2. tur (main
  38e6261 ile birlestirme dahil) ACCEPTED; yeni bulgu yok. Reviewer kod
  okudu, test kosmadi.
- P1 (giderildi): yeni testler sozlesme dosyasini calisma dizinine bagli
  yoldan okuyordu; CI flutter/ dizininden kosunca 16 test dusuyordu (yeniden
  uretildi) -> iki aday dizin denenir, kosum CI dizininden tekrarlandi.
- P2 (giderildi): kaldirilan test, parcaliya yazilan Cari tutarinin Nakit
  satisa karismamasini da koruyordu -> ayri test; mutasyonda kirmizi.
- P2 (giderildi): kasa secicisi Windows'ta yazilabiliyordu; ekranda secili
  olmayan kasanin adi gorunebilirdi -> yalniz secilir. 1 test, once kirmizi.
  Ayni kalip arac secicisinde onceden var, dokunulmadi.
- P2 (ertelendi): lokasyon listesi acilista bir kez okunur; uretimde lokasyon
  olusturan akis olmadigi icin ana veri paketine kabul maddesi yazildi.
- P2 kozmetik (giderildi): yetim yorum yerine tasindi.
- Dogrulanamadi: cok musterili tenant'ta acilis suresi; 100'den fazla aktif
  kasada kalanlar secilemez (tup turleriyle ayni sinir).
- Kanit: tupbayi-handoff.md, ayni baslikli WORK_DONE kaydi.
- Inceleme sonraki #148 birlestirmesini (69d0312) kapsamaz; orada cakisma
  yalniz docs/status kayitlarindaydi, etkilenen testler yeniden kosuldu.
- CI (2026-12-25): PR #155, 6/6 (69d0312); merge 9bdcfa8, main CI yesil.

### REVIEW | TBP-126 duzeltme: gecersiz satis referanslari 4xx | 2026-12-24 | ACCEPTED
- Kapsam: SatisKalemi.DegisimKarariYaz, SatisUclari giris denetimi ve FK
  eslemesi, SatisTests ve SatisApi testleri. PR #148'in kendi degisikligi
  haric.
- Reviewer: iki tur, bagimsiz subagent, statik okuma (test kosmadilar).
  1. tur REQUEST_CHANGES: P1 yok, P2 bir, P3 dort. 2. tur (53c0329, merge'den
  sonra tamamlandi; icerik b9077da ile ayni) ACCEPTED: P0/P1 yok, duzeltme
  gerektiren bulgu yok.
- P2 (bos GUID tupTuruId / musteriId hala 500) kullanici karariyla kapsama
  alindi ve test-first giderildi.
- Giderilen P3: taslagin iade turunu dolu sakladigi dogrulanir; iz
  kontrolune stok hareketi sayisi eklendi; eklenen yorumlar ASCII.
- Acik P3: uc referans hatasinda istemci mesaji geneldir ("Is kurali islemi
  reddetti."); neden yalniz koddan okunur. SATIS_CARI iki nedeni birden
  tasir. Mevcut kalipla tutarli, degistirilmedi.
- Temiz bulunan: ayni-tur normalizasyonu CHECK ve trigger'larla uyumlu,
  constraint adlari birebir, bilesik FK baska isletmenin kimligini ayni 422
  ile reddeder, istek ozeti ve replay degismez, sozlesme degismez.
- 2. turda acik, onceden var olan P2 (bu PR'in regresyonu degil, ayri is):
  handoff'ta kapsam disi yazilan girdiler satista hala 500 uretir.
- Testi olmayan, kod okunarak dogrulanan (P3): ayni turle tamamlanan satisin
  iptali, reversal'i ve ayni anahtarla replay'i; baska isletmenin tup turu
  veya musterisiyle istek.
- 1. turdan sonraki duzeltmeler 2. turda incelendi; odakli kapsam main
  9bdcfa8 uzerinde yeniden kosuldu, yesil. Reviewer once-kirmizi, mutasyon ve
  yerel test sonuclarini bagimsiz dogrulamadi.
- Kanit: tupbayi-handoff.md, ayni konulu WORK_DONE kaydi.
- CI (2026-12-25): PR #156, 6/6 (53c0329), Entegrasyon 1232/1232; merge
  b9077da. Main CI b9077da 5/6: 1232/1232 test gecti, backend isi PostgreSQL
  test kapsayicisi kapatilirken TaskCanceledException ile kirmizi bitti.
  Backend'i ayni olan sonraki main 59e19ec 6/6 yesil.

### REVIEW | Tenant ana verisi is paketi taslagi | 2026-12-25 | TASLAK, paket onayi bekliyor
- Kapsam: docs/status/tasks/tenant-ana-verisi-plan.md; todo.md ve handoff
  baglanti satirlari. Kod degisikligi yok.
- Reviewer: bagimsiz subagent, 2 tur; yalniz okudu, test kosmadi.
- 1. tur REQUEST_CHANGES (2 P1, 10 P2, 5 P3). P1: tenant runtime rolu ve
  OpenBao secret'ini yazan kod yok, hicbir pakette yoktu; musteri lokasyonu
  migration'i arka plan isi olmadan uretimde uygulanamaz. Ikisi de giderildi.
- 2. tur REQUEST_CHANGES (2 P2, 3 P3, metin duzeyi): acik sorularla baslama
  kosullari celiskisi, parola ekraninin yeri, K10 ifadesi, INV-AUD atiflari.
  Hepsi islendi; ucuncu tur yapilmadi.
- Dogrulanamadi: canli Jira, OpenBao'nun canli policy'si, uretimde tenant olup
  olmadigi.

### REVIEW | TBP-162: POS gonderim oncesi kayit | 2026-12-25 | ACCEPTED
- Kapsam: `tup_database` bekleyen gonderim tablosu/deposu ve v6 migration,
  `tup_desktop` gonderim akisi ve "Sonucu bilinmeyen satış" karti.
- Reviewer: bagimsiz subagent, 3 tur. 1. tur REQUEST_CHANGES, 2. ve 3. tur
  ACCEPTED'a uygun. 3. tur `b4ea787` uzerinde yapildi: 2. tur duzeltmelerini ve
  PR #155 ile birlestirmeyi kapsar. Sonraki #156 birlestirmesinde (6a83536)
  cakisma yalniz docs/status kayitlarindaydi; `flutter/` agaci ayni kaldi.
- 1. tur (hepsi giderildi, testler once kirmizi): reddedilen ve yerelde
  silinemeyen kayit hem formda hem kartta kalip iki anahtarla iki kez
  gonderilebiliyordu; sunucuda iptal edilmis satis "Satış tamamlandı"
  gorunuyordu; ikinci pencere yaniltici mesajla kilitleniyordu; sahte depo
  anahtar tekilligini uygulamiyordu; yarim kalan sema kurulumu dosyayi
  acilamaz birakiyordu; kapatma yazilirken yeniden gonderim acikti; kapali
  ekranda yazim hatasi yutuluyordu.
- 2. tur (giderildi): baska pencerede kapatilan kayit buradan gonderilip ikinci
  satis uretebiliyordu -> gondermeden once acik kayit yeniden okunur; iptal
  edilmis taslagin metni; kapali ekran yazim hatasinin testi.
- 2. tur (ertelendi, cift satis uretmez): iki pencereli yarista ilk gonderimde
  409 alan form ve yazip hata donen yerel yazim, POS yeniden acilana kadar
  satisi kilitler.
- Reviewer 1. tur duzeltmelerini tek tek geri aldi; kapali ekran yazim hatasi
  disinda hepsinde ilgili test dustu, onun testi sonradan eklendi.
- 3. tur (engelleyici yok): (a) yeniden gonderimin sonradan secilen kasadan
  etkilenmedigini kanitlayan test yoktu; (b) yeniden gonderimde kasa reddi
  "başka bir kasa seçin" diyordu; (c) tup turu, lokasyon veya kasa listesi
  yuklenemezse bekleyen kart gorunmuyor. (a) ve (b) asagidaki kapanis
  duzeltmesinde giderildi, (c) handoff'ta acik risk.
- CI (2026-12-25): PR #157, 6/6 (6a83536); merge 59e19ec, main CI yesil.
- Kapanis duzeltmesi (bu kayitla ayni PR; merge ve CI sonucu burada yok):
  bagimsiz subagent incelemesi ACCEPTED'a uygun, engelleyici yok; reviewer
  yalniz kod okudu, test kosmadi. LOW 1: mesaj cikis yolunu soylemiyordu ->
  "satış yoksa kaydı kapatıp baştan girin" eklendi (test once kirmizi; bu metin
  incelemeden sonra yazildi). LOW 2, onceden var, acik: ilk gonderim kasa
  yuzunden reddedilir ve yerel silme de basarisiz olursa kartin yaninda ilk
  gonderimin mesaji kalir; yeniden gonderimde dogru mesaj cikar.
- Kanit: tupbayi-handoff.md, ayni baslikli WORK_DONE kaydi.

### REVIEW | TBP-126 duzeltme: satista kalan gecersiz girdi 500'leri 400 | 2026-12-25 | ACCEPTED
- Kapsam: SatisUclari giris denetimleri, completeSale ve completeDraftSale
  x-error-codes listeleri, SatisApi testleri ve SozlesmeSemasi yardimcisi.
- Reviewer: bagimsiz subagent, bir tur, statik okuma (test kosmadi). Sonuc
  ACCEPTED: P1 yok, bu farkin getirdigi P2 yok.
- P2 (onceden var, acik): indirimGerekcesi icinde NUL karakteri 500 uretir.
  Reviewer kod okuyarak buldu, sonra gecici testle dogrulandi. Kapsam disi.
- P3 (bu fark, acik): completeSale aciklamasi "Is kurali reddi 422 doner"
  der, KREDI_LIMIT_ASIMI artik 409 altinda. Duzeltmesi istemci uretimi ister.
- P3 (onceden var, acik): GUN_KAPALI iki listede de yok, bugun API'den
  tetiklenemez; taslak anahtari tamamlamada tekrar kullanilinca yanit TASLAK
  donebilir (yalniz Cari odeme).
- Temiz bulunan: gecerli istek reddi yok (POS govdeleri dahil); testlerde bos
  dogrulama yok; eklenen ve tasinan kodlar dogru durumda; completeSale
  SATIS_DURUM uretemez.
- Sinir: HataKoduBeyanliOlmali yalniz verilen kodu denetler, listenin
  tamligini kanitlamaz.
- Kanit: tupbayi-handoff.md, ayni baslikli WORK_DONE kaydi.
- Inceleme sonraki main birlestirmesini (b55ba77) kapsamaz; cakisma yalniz bu
  dosyadaydi, backend ve sozlesme farki degismedi.
- CI (2026-12-25): PR #161, 6/6 (b55ba77); merge 0ff3cba. Onceki commit
  5eadeb3'un ilk kosusunda backend isi, butun testler gectigi halde PostgreSQL
  konteyneri kapanirken (TaskCanceledException) kirmizi bitti; kod degismeden
  ikinci denemede gecti. Kok neden ayri iste.

### REVIEW | TBP-126 duzeltme: POS'ta gerekcesiz indirimli taslak | 2026-12-25 | ACCEPTED
- Kapsam: pos_ekrani.dart _gonder/_indirimEngeli ve pos_ekrani_test.dart
  (flutter/apps/tup_desktop).
- Reviewer: bagimsiz subagent, 1 tur, karar ACCEPTED; P0-P2 bulgu yok. Reviewer
  kod okudu, test kosmadi.
- P3 (giderildi): taslakta gerekce alaninin gorunur alana kaydirildigini test
  kanitlamiyordu -> dar pencere testi "Taslağa Kaydet" ile de kosar; kaydirma
  kaldirilinca kirmizi. Bu test degisikligi incelemeden sonra yapildi.
- P3 (ertelendi, onceden var): 200 karakterden uzun gerekce istemcide
  yakalanmaz, sunucu taslakta da tamamlamada da 400 doner.
- P3 (ertelendi, onceden var): taslakta indirim ara toplami asabilir; sunucu
  SATIS_INDIRIM ile 422 doner, ekran nedeni gosterir.
- Dogrulanamadi: sunucunun kuyruktan gelen satis-taslak-olustur komutunu
  uygulama yolu izlenmedi.
- Inceleme sonraki main birlestirmelerini (6f54675, 8bbd6ee) kapsamaz; cakisma
  yalniz docs/status kayitlarindaydi. #161 gerekce kuralini degistirmedi.
- CI (2026-12-25): PR #163, 6/6 (8bbd6ee); merge fe82243, main CI 6/6.
- Kanit: tupbayi-handoff.md, ayni baslikli WORK_DONE kaydi.

### REVIEW | infra: backend CI kapanis hatasi | 2026-12-25 | ACCEPTED
- Kapsam: `PostgreSqlKonteyneri.cs`, `PostgreSqlKonteyneriTests.cs`.
- Reviewer: bagimsiz subagent, 1 tur: P1 yok, 1 P2, 6 P3. Kod ve kaynak
  okumasi ile kucuk Docker denemeleri; test kosturmadi.
- P2 (giderildi): eklenen `fsync=off` gereksizdi, Testcontainers.PostgreSql
  4.15.0 zaten veriyor (kaynakta ve calisan fiksturun argumanlarinda
  dogrulandi). Satir kaldirildi, handoff'taki olcum gercek ayarlarla yenilendi.
- P3 giderildi: yorumda "volume" yerine "konteynerin silinmesi"; kancanin
  DisposeAsync'ten once calistigi yazildi; testteki islevsiz assertion ve
  tekrar yorum kalkti.
- P3 birakildi: yeni testin tek satiri filtreyle kosarsa kanit bos kalir (CI
  filtresiz kosar); static alanda son baslatilan fikstur gecerlidir (bugun tek
  kullanim var); DROP dusuk olasilikla zaman asimina ugrayabilir (gorunur
  kalmasi tercih edildi).
- Inceleme sonrasi duzeltmeler ayrica incelenmedi, testle kanitli.
- Codex (PR 166): kullanim kotasi dolu oldugu icin inceleme yapamadi (iki
  deneme); kullanici karari geregi alt ajan incelemesi gecerli.
- CI (2026-12-25): PR #166, 6/6 (3aabbe8); merge 0fb7615, main CI 6/6.
- Kanit: tupbayi-handoff.md, ayni baslikli WORK_DONE kaydi.

### REVIEW | TBP-185 (1/2): olay altyapisi | 2026-12-26 | ACCEPTED
- Reviewer: bagimsiz subagent, 1 tur, kod okumasiyla; test kosturmadi.
  Engelleyici bulgu yok.
- LOW-MEDIUM (giderildi): yeni denemenin yeni olay urettigi sinanmiyordu;
  `GorevBasarisizBildirAsync_DenemeBasinaTekOlayYazar` ikinci denemeyi de
  dogrular.
- LOW (belgelendi): migration uygulanmamis tenant'ta akis 42P01 verir; yayin
  sirasi handoff'ta.
- 2/2'ye tasinan kisitlar: watermark okuma yok, tuketim durumu ayri tabloda,
  retention temizligi append-only trigger karari ister.
- Inceleme sonrasi test duzeltmesi ayrica incelenmedi, testle kanitli.
- Codex PR incelemesi ve CI: PR acilinca.
- Kanit: tupbayi-handoff.md, ayni baslikli WORK_DONE kaydi.

### REVIEW | TBP-185 (2/2): bildirim motoru | 2026-12-30 | ACCEPTED
- Kapsam: commit 2f6e4f3 — Notifications modulu, migration adimi,
  BildirimIsleyici/BildirimIsleyiciServisi, BildirimUclari, openapi ve
  regen client'lar, 4 test dosyasi.
- Reviewer: bagimsiz subagent, 1 tur, kod+dokuman okumasi; test kosturmadi.
- P1 yok. Tenant izolasyonu, atomik claim (ON CONFLICT upsert +
  RETURNING), watermark'siz message_id eslestirmesi, lease devralma,
  state machine'in yan etkisiz hatasi ve migration idempotentligi
  dogrulandi.
- P2 (giderildi): dedup ihlali yakalandiktan sonra abort olmus
  transaction uzerinde UPDATE+COMMIT calisiyordu (25P02) — Islendi hic
  yazilamaz, claim retry tuketip Karantina'ya duserdi. Gecersiz
  transaction rollback'lenip Islendi ayri commit'te yaziliyor;
  `Tarama_DedupCakismasi_IslendiVeTekKayit` ile kanitli.
- P3 birakildi: head-of-line blocking (beklenmeyen hata tum turu keser,
  son_hata yalniz RETRY_TUKENDI tasir), tur basina ust sinir yok (buyuk
  backlog tek tenant'i 30sn tick boyunca tutar), aday secimi her claim'de
  iki tabloda LEFT JOIN taramasi, bos tenant'ta TumunuCozAsync istisnasi
  log'suz atlaniyor, KaynakTablolar alani kullanilmiyor, islenen sayaci
  Karantina'yi da sayiyor, hata filtresi string StartsWith eslesmesi.
- Inceleme sonrasi P2 duzeltmesi ayrica incelenmedi, testle kanitli.
- Codex (PR 171, ad9c534, COMMENTED): tek bulgu P2 — eszamanli
  okundu/aksiyon isteklerinde concurrency token yoktu, AksiyonAlindi
  uzerine Okundu yazilabilirdi (last-write-wins). Giderildi: Bildirim'e
  PostgreSQL xmin IsRowVersion token'i; eskiyen istek
  DbUpdateConcurrencyException alip 409 BILDIRIM_DURUM_GECERSIZ doner.
  Kanit: EszamanliKullaniciGecisi_EskiyenIstekCakismaAlir,
  Entegrasyon 16/16.
- CI (2026-12-30): PR #171, 6/6 is yesil iki kosu — ad9c534
  (51956358340) ve Codex-P2 duzeltmeli 9f9ac1b (51958140678).
  1/2'den acik kalan merge-sonrasi main CI satiri bu PR kapsamindadir.
  Merge ddc6ff8 sonrasi main kosusu 51960006250: 6/6 is yesil
  (Backend 10m58s, Flutter 5m24s, Admin Web 54s, OpenAPI 12s,
  event-contracts 10s, Factory 11s). Satir kapandi.
- Kanit: tupbayi-handoff.md WORK_DONE (TBP-185 2/2).

### CHANGE_REQUEST | TBP-96 duz. + TBP-78 dar: kapali fazlara is ekleme | 2026-12-30 | INSAN KARARI
- Karar veren: kullanici (secenekli soru: "Change-request kaydi" secildi).
- Konu: Tenant ana verisi zinciri (todo.md TASLAK satiri -> paket listesi
  onayli) icinde Paket A (TBP-96 duzeltme, musteri stok lokasyonu) ve Paket B
  (TBP-78 dar dilim, Yonetici rolu), kapilari kapanmis fazlara is ekliyor:
  A -> P07, B -> P06'ya ertelenmis P05 isi.
- DAG politikasi secenegi: kapi yeniden acilmadi; insan karariyla bu
  change-request kaydi yeterli sayildi (plan
  `docs/status/tasks/tenant-ana-verisi-plan.md` §4).
- Kapsam notu: Paket onayi paket listesi icindir; her paket kendi basina
  planin kabul kriterleriyle yapilir ve ayri PR/review gecirir. Acik sorular
  A1-A8 plan §6'da duruyor; Paket A'nin baslamasi icin engel yok.

### ACCEPTED | TBP-96 duzeltme (Paket A): musteri stok lokasyonu | 2026-12-30
- Dal feature/tbp-96-musteri-lokasyonu, commit e4d148f; bagimsiz
  inceleme (subagent): P1 yok.
- Dogrulanan: musteri+lokasyon tek transaction (atomiklik testiyle);
  cakisma DB constraint'iyle (ux_musteri_isletme_telefon,
  ux_lokasyon_musteri_aktif; check-then-act yok); uyarlayici EF enlist +
  baglanti kimlik kontrolu; backfill yalniz aktif+lokasyonsuz musteri,
  uuidv7+ck_lokasyon_id_v7, ikinci kosu no-op; POS secimde tek refetch +
  stale-write korumasi.
- P2 (sonraki paket, plan A4 ile ortusur): PasiflestirAsync musterinin
  stok_lokasyon kaydini pasiflestirmiyor — pasif musterinin lokasyonu
  aktif ve listede gorunur kalir.
- P3: Isletmeler.SingleAsync tx disinda (tek-isletme modelinde dusuk
  risk); POS lokasyon fetch hatasi jenerik mesaja dusuyor; uyarlayici
  endpoint'te manuel new (mevcut emsal kalip); API-seviyesi paralel
  createCustomer race testi yok (servis seviyesinde kapsaniyor).

### MERGED | TBP-96 duzeltme (Paket A) | 2026-12-30
- PR #174 squash-merge `21b2808`; CI dal kosusu 6/6 yesil
  (run 51966047084, backend tam suit dahil). Codex review `f2abd90`
  uzerinde completed, bulgu yok.
- Merge-sonrasi main CI 6/6 yesil (run 51967827617, 21b2808).

### ACCEPTED | TBP-187 dilim 1 (Paket C): provisioning arka plan isi | 2026-12-30
- Dal feature/tbp-187-provisioning; bagimsiz inceleme: kullanici talimatiyla
  Codex/subagent kullanilmadi, diff ana ajan tarafindan satir satir okundu.
- Dogrulanan: claim SKIP LOCKED + domain transition disi raw UPDATE emsali
  (tenant_migration_isi ile ayni kalip); fiziksel adimlar sirali ve idempotent
  (DB/sema IF NOT EXISTS, rol IF NOT EXISTS + ALTER PASSWORD, secret overwrite,
  migration isi WHERE NOT EXISTS + ix_tenant_migration_isi_tenant_canli);
  runtime rol NOSUPERUSER/NOCREATEDB/NOCREATEROLE/NOREPLICATION/NOBYPASSRLS,
  PUBLIC CONNECT revoke + role-ozgu CONNECT, tup sema USAGE/DML/EXECUTE +
  yonetim rolune default privileges; parola yalniz ALTER ROLE literal'inde
  (escape'li), log/audit/exception'a tasinmaz; OpenBao yazici okuyucuyla ayni
  TLS/pinli-CA/AppRole sinifi, secret ref tenants/{id}/db guard'i;
  HazirMi = Tamamlandi + surum >= hedef; tarayici geride kalanlara is acar.
- Test kaniti: odakli 7/7, Tenant* 499/499, Entegrasyon tam 1316/1316,
  Birim 616/616, Mimari 83/83, Release 0/0, format temiz.
- P2 (dilim 2'ye devredildi): Calisiyor'da kalan provisioning isinin otomatik
  kurtarmasi yok — claim yalniz Kuyrukta secer; crash sonrasi kurtarma
  manuel yeniden-dene ile. Adimlar idempotent oldugundan guvenli ama
  tenant_migration_isi kira-kurtarma emsali (KirasiDolmusIsleriKurtar)
  provisioning isine de dilim 2'de uygulanmali.
- P3: OpenBaoOkumaHatasi yazma yolunda da hata tipi (isim okuma-yazma
  ayrimini karistiriyor, simetrik birakildi); tarayicida eszamanli iki tur
  unique index'e takilabilir (tur hatasi loglanir, bounded); surum_id
  string karsilastirma yyyyMMddHHmmss_Ad formatina bagimli (katalog yorumu
  ile tutarli).
- Duzeltme: OpenBao yazma hatasi artik PRV_SECRET_HATASI ile isaretleniyor
  (onceden jenerik PRV_KURULUM_HATASI); test kaniti 7/7.
- Codex connector (otomatik, reviewer degil) iki bulgu bildirdi; ikisi de
  bagimsiz dogrulandi ve giderildi:
  - P1: ayni kullanici_adi tasiyan ikinci tenant, pg_roles varlik kontroluyle
    ilk tenant'in rolunu sessizce paylasiyor -> ALTER ROLE PASSWORD ilk
    tenant'in secret'ini bozar + cross-DB grant (INV-TEN ihlali).
    TenantRuntimeRolKurucu'ya sahiplik savunmasi eklendi: rol varsa ve
    aclexplode ile baska DB'ye role-ozgu CONNECT grant'i gorulurse
    kurulum hard-fail (PRV_ROL_CAKISMASI). PUBLIC'ten miras CONNECT
    sayilmaz; kendi DB'sine grant'li rol idempotent devam eder.
    Kanit: AyniRolAdiBaskaTenant_IkinciTenantHataliyaDuser (ilk tenant'in
    parolasi ezilmeden baglanti suruyor).
  - P2: ix_tenant_migration_isi_tenant_hedef kosulsuz unique; Basarisiz/
    Tamamlandi isi ayni hedefi tasirken tarayici (ve MigrationIsiAcAsync)
    NOT EXISTS yalniz canli isi disladigindan INSERT unique violation ->
    tum bulk rollback + her tur hata. Iki INSERT'e de
    hedef_surum_id icin NOT EXISTS eklendi. Kanit:
    BasarisizHedefIsiVar_IkinciIsAcilmazVeHataUretmez.
- Test kaniti guncellendi: odakli 9/9, Tenant* 501/501, format temiz.


### MERGED | TBP-187 dilim 1 (Paket C) | 2026-12-30
- PR #176 squash-merge `db5f0e1`; dal kosusu CI iki kez 6/6 yesil
  (run 51976303845 `c8902d8`, run 51984945403 `e6ad8ba` — P1/P2 duzeltmeleri
  dahil). Codex connector otomatik raporladigi 2 bulgu dogrulanip giderildi.
- Merge-sonrasi main CI 6/6 yesil (run 51986634591, db5f0e1).
