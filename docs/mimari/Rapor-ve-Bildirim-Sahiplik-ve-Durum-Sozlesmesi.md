# Rapor ve Bildirim Sahiplik ve Durum Sözleşmesi

> TBP-179 — [P14] Raporlar, Bildirimler ve Merkezi SaaS Yönetimi.
> Bu sözleşme TBP-180…TBP-188'in uygulama sınırını belirler: her rapor
> ailesinin authoritative kaynağı, aggregation'ın kime ait olduğu,
> tutarlılık garantisi ve notification kuralları. Sözleşme mevcut kayıtları
> daraltır; `docs/standartlar/TupBayiProje_Source_of_Truth_ve_Domain_Ownership.md`
> ile çelişirse kayıt defteri esastır ve çelişki review'e yazılır.

## 1. Kararlar

| Karar | Seçim | Gerekçe |
|---|---|---|
| Aggregation ownership | **Hibrit** | Domain-içi rapor sahip domain'in projection'ında kalır (Accounting `RaporKasaGun`/`RaporCariBakiye`/`RaporUyum` emsali); Reporting modülü yalnız cross-domain/dashboard kompozisyonu üretir. `SOT-REP-001`'in "sahip domainlerin event/query contract'larından beslenir" şartı korunur. |
| Tazelik modeli | **Eventual + uyum damgası** | Projection'lar eventually-consistent; her rapor çıktısı `uretilmeZamani` taşır, projection tabanlı çıktı ayrıca `kaynakVersiyon` damgası taşır; deterministik rebuild + uyum denetimi doğrular. Senkron okuma OLTP yükü nedeniyle reddedildi; tek-authoritative-ledger invariant'ı ile uyumlu. |

## 2. Rapor source envanteri

Her rapor ailesi için authoritative kaynak sahip domain'in SOT kaydıdır.
Projection ve rapor çıktısı hiçbir zaman ikinci bir gerçek kaynak üretmez
(SOT §7 doğrudan yazma yasağı). `SOT-INV-003` gibi yeniden üretilebilir
projection kayıtları authoritative kaynak sütununda yer almaz; sahip
domain'in çıktısı olarak besleme sütununda anılır.

| Rapor ailesi | Ticket | Authoritative kaynak | Aggregation sahibi | Besleme | Tazelik |
|---|---|---|---|---|---|
| Yönetici dashboard | TBP-180 | Satır bazında ilgili `SOT-*` kayıtları (Sales, Inventory, Accounting, Delivery) | **Reporting** (cross-domain kompozisyon, `SOT-REP-001`) | Sahip domainlerin query contract'ları veya tanımlı projection event'leri | Eventual; kart başına `uretilmeZamani`. Gün `Europe/Istanbul` iş günüdür (raporlarla aynı); kapanan teslimat sayıları TBP-184 projection'ından okunur (§3.4) |
| Satış raporları | TBP-181 | `SOT-SAL-001` (sale aggregate, satırlar, fiyat snapshot'ı), `SOT-SAL-002` (reversal/correction) | **Sales** domain projection'ı | Sale event'leri | Eventual + uyum damgası |
| Tüp ve araç stok raporları | TBP-182 | `SOT-INV-002` (fiziksel movement ledger), `SOT-INV-004` (sayım/adjustment iş akışı), `SOT-CYL-003` (müşterideki tüp/depozito), `SOT-INV-001`/`SOT-FLT-001` (araç ve lokasyon kimliği) | Domain-içi alt raporlar: stok görünümü **Inventory** (`SOT-INV-003` projection'ı ledger'dan üretilir), müşteri tüp-depozito görünümü **Cylinders** query contract'ı; tüp+araç birleşik görünümü **Reporting** kompozisyonu | Movement event'leri ve domain projection/query çıktıları | Eventual + uyum damgası |
| Cari ve finans raporları | TBP-183 | `SOT-ACC-001` (cari ledger, kredi/vade/aging), `SOT-ACC-002` (kasa, tahsilat, gider, gün sonu ledger'ı) | **Accounting** domain projection'ı — mevcut `RaporKasaGun`, `RaporCariBakiye`, `VadeAsimDilimi` | Posting event'leri | Eventual + `KasaCariRaporUyumlastirici` uyum denetimi; uçlar `finans-raporlari/kasa-gunluk` ve `finans-raporlari/cari-bakiye`. Vade dilimleri istek anında cari defterden, bakiyeyle tek snapshot'ta hesaplanır (mahsup kuralı: Müşteri-Pricing-Cari sözleşmesi §5) |
| Teslimat ve kurye raporları | TBP-184 | `SOT-DEL-001`/`SOT-DEL-002` (teslimat state, kanıt, reconciliation), `SOT-ORD-001`/`SOT-ORD-002` (sipariş, dispatch), `SOT-FLT-002` (atama uygunluğu) | Domain-içi alt rapor: teslimat performans/kanıt görünümü **Delivery** projection'ı (`rapor_teslimat_gun`); kurye+dispatch+uygunluk birleşik görünümü **Reporting** kompozisyonu | Teslimat/dispatch event'leri ve domain query çıktıları | Eventual + `TeslimatRaporUyumlastirici` uyum denetimi; uçlar `teslimat-raporlari/performans` ve `teslimat-raporlari/kurye-dispatch`. Kurye satırında kapanan görev ve başarısız denemeler istenen gün aralığına (en fazla 31 gün) göre, aktif görevler anlık sayılır; deneme, onu yapan kuryeye yazılır. Araç için "uygun" kararı üretilmez, yalnız kapasite, aktiflik ve aktif görev gösterilir (§3.4) |
| Merkezi SaaS admin ekranları | TBP-186, TBP-187 | `SOT-TEN-001`, `SOT-LIC-001`, `SOT-DEV-001`, `SOT-BIL-001`, `SOT-PRV-001` (Master DB); `SOT-OBS-001` (health/telemetry — fiziksel kaynağı Telemetry store, Master DB'ye kopya varsayılmaz) | **Sahip control-plane domain'i** (Tenancy/Licensing/Billing) — doğrudan okuma veya aynı modülün projection'ı; health verisi Observability query'sinden | Master DB okuma + `SOT-OBS-001` için Telemetry store sorgusu | Senkron veya kısa cache; her ekran `uretilmeZamani` damgalı |

### Sınır kuralları

- Merkezi admin ekranları yalnız control-plane verisi gösterir; tenant
  business verisi (satış, cari, stok, müşteri) merkezi rapora **girmez**
  (`INV-TEN-002`, bu sözleşme §6).
- Cross-domain bir rapor satırı yalnızca sahip domain'in tanımlı
  event/query contract'ından beslenir; başka domainin tablosuna doğrudan
  okuma yapılmaz (mevcut katman kuralı).
- Rapor filtresi, yetki kapsamı veya tenant bilgisi client beyanından
  alınmaz; `DogrulanmisTenantBaglami` ve server-side authorization çıktısı
  esastır (`INV-TEN-003`).

## 3. Aggregation ownership kuralları

1. **Domain-içi rapor** — tek domain'in authoritative kaydından üretilen
   rapor, o domain'in kendi projection'ında hesaplanır. Reporting modülüne
   taşınmaz; Accounting'deki mevcut kalıp emsaldir.
2. **Cross-domain rapor** — birden çok domainin verisini birleştiren
   dashboard/kompozisyon `SOT-REP-001` kapsamında Reporting modülünün
   çıktısıdır ve iki biçim alabilir: (a) **kalıcı projection** —
   deterministik rebuild ve uyum şartı (§3.3) uygulanır; girdisi olan
   her bileşen sürüm/pozisyon damgası taşımak zorundadır (§4);
   (b) **anlık query response kompozisyonu** — saklanmaz, projection
   sayılmaz; §3.3 rebuild/uyum şartı uygulanmaz. Bileşen damgaları §4'teki
   kaynak-başına kurala tabidir: damga sunan kaynak damgasıyla, sunmayan
   yalnız `uretilmeZamani` ile temsil edilir. Reporting kaynak domain
   state'ini değiştiremez.
3. **Yeniden üretilebilirlik** — her projection, kaynak
   ledger/aggregate/event akışından deterministik olarak yeniden
   üretilebilir olmalıdır (§4 uyum denetimi). Rebuild sonucu mevcut
   projection'la farklıysa uyum denetimi kaydı üretilir; sessiz overwrite
   yasaktır.
4. **Kompozisyon sınırı** — Reporting, domain projection'ını tekrar
   hesaplamaz; domain'in yayınladığı projection/event çıktısını
   birleştirir. Aynı metriğin iki farklı hesaplaması yasaktır.
5. **Yetki** — rapor satırı üretiminde domain kuralları uygulanmaz; ama
   raporun **görüntülenme** yetkisi server-side authorization ile
   belirlenir. UI/controller yetki kararı vermez.

## 4. Tutarlılık ve tazelik sözleşmesi

- Her rapor response'u `uretilmeZamani` (çıktının üretilme zamanı)
  damgası taşır; projection tabanlı çıktı ayrıca `kaynakVersiyon` (kaynak
  ledger/event pozisyonu veya sürüm göstergesi) damgası taşır. Damgasız
  rapor çıktısı üretilmez.
- Cross-domain/kompozisyon raporda `kaynakVersiyon` tek değer değil,
  kaynak başına damga kümesidir: her bileşen kendi sahip domain'inin
  sürüm/pozisyon damgasını taşır ve uyum denetimi kaynak başına, o
  kaynağın kendi tutarlı kesitinde yapılır. Cross-domain "aynı an"
  kesiti garanti edilmez; damgalar bileşenlerin hangi kaynak sürümünden
  geldiğini görünür kılar. Doğrudan domain query contract'ından beslenen
  bileşen, contract sürüm/pozisyon damgası sunuyorsa onu taşır;
  sunmuyorsa yalnız `uretilmeZamani` taşır ve uyum sütunu o bileşen için
  uygulanmaz. Damgasız bileşen yalnız anlık response kompozisyonunda
  kullanılır; **kalıcı Reporting projection'ının girdisi olamaz** —
  kalıcı projection'a giren her bileşenin kaynağı sürüm/pozisyon damgası
  sunmak zorundadır, aksi halde deterministik rebuild kesiti
  doğrulanamaz (§3.3).
- Doğrudan okunan kaynaklarda (ör. merkezi admin'in Master DB okuması)
  projection sürümü yoktur; `kaynakVersiyon` yerine sorgu zamanı
  `uretilmeZamani` tek damga olarak yeterlidir — `kaynakVersiyon`
  zorunluluğu projection tabanlı çıktıya uygulanır.
- Stale projection okumak hata değildir; damga istemciye görünür kılınır.
  Fail-closed gerektiren tek durum: projection kaynağı hiç üretilememiş
  veya rebuild doğrulaması başarısız olmuşsa rapor `RAPOR_KAYNAK_YOK`
  ile döner; boş sonuç gibi sunulmaz.
- Uyum denetimi: `KasaCariRaporUyumlastirici` emsali — projection ile
  authoritative kaynak aynı beklenen satır kümesi üzerinden karşılaştırılır;
  fark `RaporUyum`-benzeri görünür kayıtla yazılır, sessizce düzeltilmez.
- Tenant business raporlarında tazelik hedefi ticket bazında değil bu
  sözleşmeyle sabittir: event-driven projection güncellemesi; zaman
  bazlı yeniden hesaplama (ör. gün sonu, vade aging) kaynak domain'in
  tanımlı zamanlayıcısıdır — Reporting kendi zamanlayıcısıyla domain
  state'i türetmez.

## 5. Notification kuralları

`SOT-NOT-001` kapsamı: Notifications modülü delivery state ve kullanıcı
aksiyon durumunun sahibidir; kaynak domain event'lerini tüketir, kaynak
domain state'ini değiştiremez (SOT §4 `SOT-NOT-001`, §7).

### 5.1 Tetikleme kaydı

Bildirim üreten olay kaynak domain'in tanımlı event contract'ıdır
(`event-contracts/registry.json`, `ADR-014`). Bu sözleşme kuralı tanımlar;
bildirim üreten olayların listesi ve kanal eşlemesi TBP-185'in
implementasyonunda sözleşmenin ilgili satırına eklenir. Öngörülen
tetikleyici aileleri:

- Lisans/abonelik: grace başlangıcı, askıya alma, cihaz limiti doluluk
  eşiği (Licensing event'leri — `SOT-LIC-001`/`SOT-DEV-001`).
- Finans: vade aşımı, gün sonu kapanış uyuşmazlığı (Accounting —
  `SOT-ACC-001`/`SOT-ACC-002`).
- Operasyon: teslimat başarısızlığı, stok sayım farkı (Delivery/Inventory).

İlk dilimde (TBP-185) bildirim üreten olaylar ve kanal eşlemesi:

| Olay | Kaynak | Ne zaman | Kanal |
|---|---|---|---|
| `DeliveryAttemptFailed` | Delivery, `tup.teslimat_olay` | Kurye denemeyi başarısız bildirdiğinde; deneme başına bir olay | Uygulama içi |
| `DayCloseDifferenceDetected` | Accounting, `tup.gun_sonu_olay` | Gün sonu sayım farkı 0 değilse; gün sonu başına bir olay | Uygulama içi |

Diğer aileler (lisans/abonelik, vade aşımı, stok sayım farkı) sonraki
dilimlere bırakılmıştır (kullanıcı kararı, 2026-12-26).

Contract'sız event'ten bildirim üretilmez; bilinmeyen event sürümü
sessizce işlenmez.

### 5.2 Delivery state

| State | Anlam |
|---|---|
| `Planlandi` | Event tüketildi, dedup claim oluştu, gönderim bekliyor |
| `Gonderiliyor` | Kanala teslim denemesi sürüyor |
| `Iletildi` | Kanal kabul etti (terminal, kanal bazında) |
| `Susturuldu` | Kullanıcı bildirim tercihi/abonelik iptaliyle gönderilmedi (terminal, görünür) |
| `Karantina` | Bounded retry tükendi veya kalıcı hata (terminal, görünür) |

`Gonderiliyor` kaydı durable'dır; gönderim claim'i ve retry sayacı Tenant
DB'deki kalıcı delivery kaydında tutulur. Process çökmesi sonrası devam,
claim'in süre dolmasıyla bir sonraki işleyicinin kaydı yeniden
sahiplenmesiyle yapılır — process-local claim, bellek içi kuyruk veya
zamanlayıcıya dayalı recovery yasaktır. Claim sahiplenme, timeout ve
yeniden deneme sınırları Transaction standardının durable inbox/outbox,
`Processing` recovery ve retention kurallarına tabidir
(`TupBayiProje_Transaction_Concurrency_Idempotency_ve_Guvenlik_Standardi.md`
§6–§7); somut lease şekli TBP-185'te kesinleşir.

Dış kanal teslimi **at-least-once** sınırındadır: kanal isteği kabul
edildikten sonra `Iletildi` yazılamadan süreç çökerse lease sonrası aynı
teslim yeniden denenebilir. Delivery kaydının dedup anahtarı
(`kaynakOlayId`, `aliciKimligi`, `kanal`) kanala idempotency-key olarak
iletilir; kanal idempotency desteklemiyorsa tekrar teslim kabul edilen
risktir ve tüketici tarafı duplicate toleranslı tasarlanır. Unique
delivery kaydı ikinci *kayıt* oluşumunu engeller; dış kanal tekrarını
değil.

Kullanıcı aksiyon state'i ayrıdır: `Okunmadi → Okundu` veya
`AksiyonAlindi`. Aksiyon kaynağı yalnız Notifications'ın kendi kaydıdır;
bildirim üzerinden kaynak domain state'i değişmez.

### 5.3 Dedup, idempotency ve retry

- Dedup anahtarı: `(kaynakOlayId, aliciKimligi, kanal)`. Aynı anahtarla
  ikinci delivery kaydı oluşamaz; claim atomik unique constraint'le
  yapılır — check-then-act yasaktır (Transaction standardı §6.2).
- Aynı olayın tekrar tüketimi yeni bildirim üretmez; duplicate event
  dedup claim'e takılır ve `Islendi`/`Karantina` benzeri kararlı sonuç
  döner.
- Kanal teslim hatası yalnız transient sınıfta bounded backoff + jitter
  ile retry edilir; tükenince `Karantina` state'i görünür olur —
  unbounded retry ve sessiz düşürme yasaktır (§5.2).
- Kanal sınırı: tenant-içi bildirim kaydı Tenant DB'dedir
  (`SOT-NOT-001`). Master DB şema sözleşmesi `SOT-NOT` kayıtlarını kapalı
  whitelist dışında tutar; control-plane/operatör bildirimi için ayrı
  SOT kaydı ve whitelist kararı gerekir — bu sözleşme o kapsamı vaat
  etmez (§8). Tenant business payload'ı control-plane'e taşınmaz.

### 5.4 Audit ve hassas veri

- Bildirim üretimi, delivery sonucu ve kullanıcı aksiyonu audit'lenir;
  audit business state değildir (`INV-AUD-001`, `SOT-AUD-001`).
- Bildirim payload'ı ve log/audit alanında PII minimize edilir; secret,
  tam ödeme verisi ve başka tenant bilgisi yazılmaz (`INV-AUD-003`).
- Bildirim tercihi/abonelik iptali kullanıcı tarafında kayıtlıdır;
  susturulan bildirim ayrı `Susturuldu` terminal state'iyle görünür kalır
  — `Karantina` (hata/retry tükenmesi) ile karıştırılmaz. `Susturuldu`
  kaydı da dedup claim'ini tüketir ve audit'lenir.

## 6. Tenant izolasyonu ve yetki

- Tenant raporları yalnız `DogrulanmisTenantBaglami` ile çözülen Tenant
  DB'den veya `SOT-REP-001` kapsamındaki tenant-scoped report store'dan
  okunur. Ayrı report store kullanılıyorsa `INV-TEN-001` paritesi
  geçerlidir: her tenant'ın rapor verisi kendi fiziksel kaynağında
  tutulur; birden çok tenant'ın rapor verisi ortak veritabanında,
  tabloda veya şemada birleştirilemez. Client `TenantId` routing
  authority değildir (`INV-TEN-002`, `INV-TEN-003`, `INV-TEN-004`).
- Cross-tenant rapor yoktur; merkezi görünüm yalnız control-plane
  kayıtlarının ve `SOT-OBS-001` kapsamındaki maskelenmiş health/telemetry
  verisinin aggregation'ıdır — tenant business verisi bu kapsama girmez.
- Rapor erişim yetkisi server-side authorization kararıdır; UI
  görünürlüğü yetki kanıtı değildir. Yetkisiz rapor isteği kararlı
  yetki hata koduyla reddedilir, boş rapor dönmez.

## 7. Doğrulama ve kanıt referansları

TBP-188 (rapor tutarlılığı, permission ve tenant-isolation testleri)
için öngörülen golden senaryo başlıkları — detay implementasyon
ticket'larında kesinleşir:

| GS | Senaryo |
|---|---|
| GS-TBP-188-01 | Projection ↔ authoritative kaynak uyum denetimi farkı kayıt üretir; sessiz düzeltme yok |
| GS-TBP-188-02 | Rapor response'u `uretilmeZamani` damgalı; projection tabanlı çıktı ayrıca `kaynakVersiyon` damgalı; kaynak yoksa `RAPOR_KAYNAK_YOK` |
| GS-TBP-188-03 | Başka tenant'ın verisi rapor satırına sızamaz (cross-tenant negatif test) |
| GS-TBP-188-04 | Yetkisiz kullanıcı rapor erişiminde kararlı ret; UI gizleme yetki yerine geçmez |
| GS-TBP-188-05 | Aynı `(kaynakOlayId, alici, kanal)` ile duplicate bildirim oluşmaz — atomik claim kanıtı |
| GS-TBP-188-06 | Bounded retry tükenince `Karantina`; tekrar tetikleme ikinci delivery üretmez |
| GS-TBP-188-07 | Merkezi admin ekranında tenant business verisi görünmez (Master DB sınırı) |

## 8. Deferred ve açık maddeler

- Reporting ve Notifications modülleri bu sözleşmeyle **tanımlanır**;
  modül iskeleti, DbContext ve migration implementasyon ticket'larında
  (TBP-180+ / TBP-185) açılır.
- Bildirim kanallarının somut listesi (in-app, push, e-posta) ve kanal
  başına retry bütçesi TBP-185'te kesinleşir; bu sözleşme yalnız kuralı
  sabitler.
- Merkezi admin ekranlarının operatör authorization modeli TBP-186/187
  kapsamındadır; mevcut operator-authz QUESTION kaydı çözülmeden endpoint
  açılmaz.
- Dashboard kartlarının metrik listesi ve her kartın hangi domain
  contract'ından beslendiği TBP-180'da bu sözleşmenin §2 tablosuna satır
  detayı olarak eklenir.
- Bu sözleşmedeki kuralların `INV-REP-*`/`INV-NOT-*` kimlikleriyle
  `TupBayiProje_Global_Invariantlar.md` ve `factory/invariants/
  kayit-defteri.json` yürütülebilir kaydına geçmesi ayrı Jira Change
  Request ve `INV-GOV-002` yetkisi gerektirir; TBP-179 bu yetkiyi
  kullanmaz ve yeni INV ilan etmez.
- Control-plane/operatör bildiriminin fiziksel kaynağı için ayrı SOT
  kaydı ve Master DB whitelist kararı gerekir; bu sözleşme tenant-içi
  kapsamı sabitler, operatör bildirimi TBP-185/186 kararına kalır.
