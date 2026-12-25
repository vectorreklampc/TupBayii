# todo.md — TupBayiProje İş Paketleri

> **İş seçimi ve tekil durumun kanonik kaynağı.** Jira erişilemez durumdadır;
> `../../jira/TupBayiProje_Jira_Projesi.md` (TBP-1…226) ve commit kayıtlarındaki
> TBP-233…269 bu listenin backlog kaynağıdır. Kayıtlar çelişirse canlı
> doğrulama (kod + test) esas alınır, tutarsızlık `tupbayi-review.md`'ye yazılır.
>
> Durum: `BACKLOG` → `IN_PROGRESS` → `REVIEW` → `ACCEPTED` / `BLOCKED` → `DONE`

## Faz durumu (2026-12-10 güncellemesi)

| Faz | Kapsam | Durum |
|---|---|---|
| P00 | Yönetişim + 16 ADR | ✅ DONE — tüm `TupBayiProje_*.md` ve `docs/adr/` mevcut |
| P01 | Platform temeli (TBP-14…26) | ✅ DONE — monorepo, iskeletler, CI, OpenAPI + mock, generated client'lar |
| P02 | Factory MVP (TBP-29…45) | 🟡 KISMİ — 15 modül + 323 test; TBP-36 runner PR'ı açık (#23), TBP-37…45 durumu belirsiz |
| P03 | Figma Core (TBP-47…56) | ✅ PİLOT KAPSAM ONAYLI — R0-1 VERIFIED 12 satır + login state'ler + Premium Kit onaylı sayılır; kalan ekranlar taslak (2026-12-11 kararı) |
| P04 | Multi-Tenant Core (TBP-58…71) | ✅ DONE — TBP-58…71 done (PR #25–49); **P04-GATE insan onayı alındı (2026-12-11)** |
| P05 | Identity/Security (TBP-74…83) | ✅ DONE — P05-GATE insan onayı alındı (2026-12-11) |
| P06–P17 | İş domainleri | ⬜ BACKLOG — P06 açık, sıradaki faz |

## Tamamlanan son işler

| TBP | İş | Kanıt |
|---|---|---|
| TBP-233…246 | Factory sertleştirme, audit, izlenebilirlik | PR #27…32 merge |
| TBP-248 | Pilot matris | PR #29 |
| TBP-249 | Pilot auth: session, tenant çözümleme, Flutter login | PR #35 (127 entegrasyon testi ✓) |
| TBP-60 | Tenant metadata secret: OpenBao + operator + tup_auth | PR #37 (523 entegrasyon testi ✓) |
| TBP-61 | Tenant provisioning state machine (SOT-PRV-001) | PR #38 (532 entegrasyon testi ✓) |
| TBP-62 | Server-side TenantConnectionResolver (ADR-015) | PR #39 (537 ✓) |
| TBP-63 | Bounded cache parametreleri ölçümle belirlendi | PR #40 (539 ✓) |
| TBP-64 | PgBouncer uyumluluk PoC | TBP-60 dalıyla geldi; 9/9 test yeşil (2026-12-11 doğrulandı) |
| TBP-65 | Tenant DB bootstrap akışı | PR #41 (547 entegrasyon testi ✓) |

## Sıradaki iş sırası

| Sıra | TBP | İş | Bağımlılık |
|---|---|---|---|
| 1 | TBP-62 | Server-side TenantConnectionResolver — **DONE** (PR #39) | TBP-60/61 ✓ |
| 2 | TBP-63 | Bounded NpgsqlDataSource cache — **DONE** (PR #40) | TBP-62 |
| 4 | TBP-65…68 | Tenant DB bootstrap + migration registry/queue/recovery — **DONE** (TBP-65 PR #41, TBP-66 PR #43, TBP-67 PR #44, TBP-68 PR #45) | TBP-63 |
| 5 | TBP-69…70 | Provisioning service + API contract + yaşam döngüsü — **DONE** (TBP-69 PR #46, TBP-70 PR #47; operator authz → QUESTION) | TBP-65 |
| 6 | TBP-71 | 100+ tenant connection PoC — **DONE** (PR #48; parametreler kesinlesti) | TBP-63…68 → **P04-GATE** |
| 7 | P05 | P05 DONE (TBP-74…83, PR #50-57, TBP-78→P06, GATE onaylı); **P06 açık** — TBP-85 done (PR #58), TBP-86 done (PR #59), TBP-87 done (PR #60), TBP-88 done (PR #61), TBP-89 done (PR #62), TBP-90 done (PR #63), TBP-91 done (PR #64), TBP-92 done (PR #65); **P06 DONE** (TBP-85…92, PR #58-65, TBP-93 GATE onaylı 2026-12-12); **P07 açık** — TBP-95 done (PR #66), TBP-96 done (PR #67), TBP-97 done (PR #68), TBP-98 done (PR #69), TBP-99 done (PR #70), TBP-100 done (PR #71), TBP-101 done (PR #72), TBP-102 done (PR #73), TBP-103 done (PR #74); **P07 DONE** (TBP-95…103, PR #66-74, TBP-104 GATE onaylı 2026-12-11); **P08 açık** — TBP-106 done (PR #75), TBP-107 done (PR #76), TBP-108 done (PR #77), TBP-109 done (PR #78), TBP-110 done (PR #79), TBP-111 done (PR #80), TBP-112 done (PR #81), TBP-113 done (PR #82), TBP-114 done (PR #83), TBP-115 done (PR #84); **P08 DONE** (TBP-106…116, PR #75-84, TBP-116 GATE insan onayli 2026-12-19); **P09 acik** — TBP-118 done (PR #85), TBP-119 done (PR #86); TBP-120 done (PR #87), TBP-121 done (PR #88), TBP-122 done (PR #89), TBP-123 done (PR #90), TBP-124 done (PR #91), TBP-125 done (PR #92), TBP-126 done (PR #93), TBP-127 done (PR #94); **P09 DONE** (TBP-118..127, PR #85-94, TBP-128 P09-GATE insan onayli 2026-12-19); **P10 acik** — TBP-130 done (PR #95), TBP-131 done (PR #96), TBP-132 done (PR #97), TBP-133 done (PR #98), TBP-134 done (PR #99), TBP-135 done (PR #100), TBP-136 done (PR #101), TBP-137 done (PR #102), TBP-138 done (PR #103), TBP-139 done (PR #104); **P10 DONE** (TBP-130..139, PR #95-104, TBP-140 P10-GATE insan onayli 2026-12-19); **P11 acik** — TBP-142 done (PR #105), TBP-143 done (PR #106), TBP-144 done (PR #107), TBP-145 done (PR #108), kasa kurali duzeltmesi done (PR #109), TBP-146 done (PR #110), Flutter SDK 3.50.1 yukseltmesi done (PR #111), TBP-147 done (PR #112), TBP-148 done (PR #113), TBP-149 done (PR #114), TBP-150 done (PR #115); **P11 DONE** (TBP-142..150, PR #105-115, TBP-151 P11-GATE insan onayli 2026-12-20); **P12 acik** — TBP-153 done (PR #116); TBP-154 done (PR #117), TBP-155 done (PR #118), TBP-156 done (PR #119); TBP-157 done (PR #120), TBP-158 done (PR #121), TBP-159 done (PR #122), TBP-160 done (PR #123); TBP-161 done (PR #124), TBP-162 done (PR #125), TBP-163 done (PR #126); **P12 DONE** (TBP-153..163, PR #116-126, TBP-164 P12-GATE insan onayli 2026-12-21); **P13 acik** — TBP-166 done (PR #127), TBP-167 done (PR #128), TBP-171 done (PR #129), TBP-168 done (PR #130), TBP-169 done (PR #131), TBP-170 done (PR #132), TBP-172 done (PR #133), TBP-173 done (PR #134), TBP-174 done (PR #135), TBP-175 done (PR #136), TBP-176 done (PR #137); **P13 DONE** (TBP-166..176, PR #127-137, TBP-177 P13-GATE insan onayli 2026-12-22); **P14 acik** — TBP-179 done (PR #138), TBP-180 done (PR #139), TBP-181 done (PR #140), TBP-182 done (PR #141); TBP-183 done (PR #143), TBP-184 done (PR #152) | P04-GATE ✓ |
| — | TBP-96 düz., 78, 187, 192, 193 | Tenant ana verisi: boş tenant'tan ilk satışa — **TASLAK**, paket onayı bekliyor; plan: `tenant-ana-verisi-plan.md` | paket başına planda |
| — | TBP-270…273 | POS ana ekranı ve tüp dışı ürün satışı — TBP-270 **IN_PROGRESS**, kalanı BACKLOG; ayrıntı aşağıda | aşağıda |
| — | TBP-36 | Synthetic quality runner — **DONE** (PR #23, `ce419d4`; 4 karar spec'e işlendi) | bağımsız |
| — | TBP-269 | Kanıtlı hafıza — **DONE** (PR #49; AC-1/AC-7 açık, TBP-38+Jira gerek) | bağımsız |

## POS ana ekranı ve tüp dışı ürün satışı (TBP-270…273)

Kaynak: Figma `unveOhyF2AlrBYA34ez6x6`, `4:2` POS / Ana Ekran. Kullanıcı kararları
(2026-12-25): tasarımın tamamı alınır, contract'ta karşılığı olmayan alanlar
geliştirilir. Bayi hırdavat dahil her ürünü satabilir, katalog açık uçludur.
Tüp dışı ürün depo veya araçtan satılır; tüp satışı araçtan sürer. Müşteri kodu
otomatik üretilir. Tüp dışı stok ayrı deftere yazılır, tüp defteri değişmez
(seçim kullanıcı tarafından uygulayıcıya bırakıldı).

### TBP-270 — Ürün kataloğu | IN_PROGRESS | risk MEDIUM | bağımlılık yok

SOT-OPS-004, SOT-PRI-001, INV-TEN-*.

- Acceptance: AC-1 ürün; birim (adet, kilogram, metre, litre, paket), barkod,
  özellik etiketi, görsel anahtarı ve tüp türü bağını taşır. Mevcut kayıtlar
  `Adet` birimiyle geçerli kalır; migration yalnız ekler.
- Acceptance: AC-2 barkod işletme içinde benzersizdir. Tüp ürünü yalnız adetle
  satılır; tüp türü bağı yalnız tüp ürününde olabilir. Kurallar hem domain'de
  hem veritabanında zorlanır.
- Acceptance: AC-3 `GET /urunler` aktif ürünleri sayfalı verir, ada veya tam
  barkoda göre arar; her satır güncel liste fiyatını, fiyat yoksa null taşır.
- Acceptance: AC-4 `GET /urunler/{urunId}/guncel-fiyat` en yeni liste fiyatını
  verir; ürün yok veya pasifse `NOT_FOUND`, fiyat yoksa `FIYAT_YOK` (404).
- Acceptance: AC-5 iki uç da oturumsuz 401, operatörle 403 döner; başka
  tenant'ın ürünü görünmez.
- Acceptance: AC-6 contract değişikliği geriye uyumludur; client'lar üretilir.
- Kapsam dışı: ürün ve fiyat **ekleme/düzenleme** ucu ve ekranı. Bugün bu
  kayıtları açan production yolu yok; ayrı paket gerekir.

### TBP-271 — Tüp dışı stok defteri | BACKLOG | risk HIGH | TBP-270

INV-STK-001…005, SOT-INV.

- Acceptance: tüp dışı ürün Inventory içinde ürün bazlı, append-only ayrı
  deftere yazılır; bakiye defterden türer, eksiye düşmez, eşzamanlı çıkışta korunur.
- Acceptance: kilogram, metre ve litre ondalıklı; adet ve paket tam sayıdır.
- Acceptance: mevcut tüp defteri, kısıtları ve raporları değişmez.
- Acceptance: lokasyon bazlı ürün stoğu okunabilir.

### TBP-272 — Tüp dışı satış ve müşteri arama | BACKLOG | risk HIGH | TBP-271

INV-STK-*, INV-FIN-*. TBP-96 ve TBP-250 müşteri dallarıyla aynı dosyalara dokunur;
önce onların birleşmesi beklenir.

- Acceptance: satış, tüp ve tüp dışı kalemi tek transaction'da yazar; tüp dışı
  kalem seçilen depo veya araçtan düşer; yetersiz stokta hiçbir iz kalmaz.
- Acceptance: aynı idempotency anahtarı ikinci satış veya stok etkisi üretmez.
- Acceptance: müşteri kodu işletmede benzersiz ve sıralıdır, mevcut müşterilere de
  verilir; müşteri telefon, ad veya kodla aranır.

### TBP-273 — POS ana ekranı | BACKLOG | risk MEDIUM | TBP-272

- Acceptance: `4:2` yerleşimi masaüstünde kurulur; "Satışı Tamamla" sepeti
  `7:609` ödeme ekranına taşır.
- Acceptance: `42:84` durumları (yükleniyor, boş, doğrulama, yetki, ağ hatası,
  başarı) gösterilir; `8:169` yetersiz stok ve `8:211` kredi limiti bağlanır.
- Acceptance: görseller uygulamaya gömülüdür; bilinmeyen görsel anahtarı genel
  ikon gösterir.

## Kapanan sorular (2026-12-11 insan kararları)

- [x] P04-GATE: ONAYLANDI — P05 açıldı.
- [x] TBP-69 operator authz: P05'te SaaS operatör rolü/claim ile kurulacak.
- [x] P03 Figma: pilot kapsam onaylı sayılır; kalan ekranlar taslak.
- [x] TBP-37…45: P02 backlog'da tutulur (P02 'KISMİ' kalır).
- [x] 18 pilot endpoint: P05 authz modelinden sonra implemente edilir.
