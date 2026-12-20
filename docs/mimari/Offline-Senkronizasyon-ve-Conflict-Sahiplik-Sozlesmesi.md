# Offline, Senkronizasyon ve Conflict Sahiplik Sözleşmesi (SOT-SYN-001)

Bu belge, `SOT-SYN-001`'in P12 rafinesidir: offline command envelope'ın
alan sözlüğü, domain bazlı offline yetenek matrisi, conflict çözüm
politikası ve stale/refresh kurallarının normatif kaydıdır. Amaç,
çevrimdışı üretilen komutların veri kaybı ve sessiz last-write-wins
üretmeden server tarafında güncel kurallarla sonuçlanmasını sağlamaktır.

Normatif referanslar: `ADR-008` (durable outbox + server yeniden
doğrulama), `ADR-009` (conflict açık değerlendirme + Conflict Review),
`ADR-010` (cihaz offline lisansı), `INV-OFF-001..004`,
`docs/standartlar/TupBayiProje_Transaction_Concurrency_Idempotency_ve_
Guvenlik_Standardi.md`, `docs/standartlar/TupBayiProje_State_Machine_
ve_Yasam_Dongusu_Standardi.md`.

## 1. Sahiplik modeli

- **Sync** (`SOT-SYN-001` sahibi, `Moduller/Sync`): offline command
  envelope'ın, cihaz sırasının, pending/conflict state'in ve server-side
  doğrulama + domain command dispatch contract'ının sahibidir. Sync,
  domain state'ini doğrudan yazmaz; komutu sahibi domain'in command
  contract'ına teslim eder.
- **Domain sahipleri**: envelope içeriğini değil domain sonucunu üretir.
  Sync'in teslim ettiği komut, domain'in online komutuyla **aynı command
  contract'ından** geçer — offline'a özel ikinci bir yazma yolu
  tanımlanmaz.
- **İstemci local store** (TBP-154): envelope'ların ve read projection
  cache'inin cihazdaki durabıl evidencesi; authoritative değildir.
- Client'ın tenant, yetki, sıra veya saat beyanı authoritative değildir
  (INV-OFF-003); hepsi server-side doğrulanır.

## 2. Offline Command Envelope (TBP-156 zemin)

§3 matrisinde `Acik` isaretli her offline komut tek zarfta tasınır;
alanlar kapalı kümedir. `Kapali` komut tipleri zarf-tip kumesinde
yer almaz — istemci bunlari offline iken uretmez (§3).

| Alan | Tip | Kural |
| --- | --- | --- |
| `komutId` | uuidv7 | Zarf kimliği; dedupe doğal anahtarı. Client üretir, server `komutId`'yi claim eder — aynı `komutId` ikinci kez replay'dir |
| `idempotencyKey` | string | Domain komutunun intent anahtarı; client üretir, retry yeni key üretmez (INV-FIN-004 kalıbı) |
| `tenantBeyani` | uuid | Client beyanı — routing authority değildir; server `DogrulanmisTenantBaglami` ile karşılaştırır, uyumsuzluk `TENANT_UYUMSUZ` rejected |
| `actorKullaniciId` | uuid | Komutu üreten kullanıcı; server sync anında güncel yetkiyle yeniden doğrular (INV-OFF-003) |
| `cihazId` | uuid | Kayıtlı cihaz beyanı; server cihaz kaydını doğrular. Offline lisans gate'i ADR-010 `Onerildi` durumda — imza/revoke/clock-tamper politikasi TBP-172'de kararlasana dek zorunlu gate degildir (§8) |
| `cihazSirasi` | int64 | Cihaz başına monoton sıra; boşluk komutu reddetmez ama sıra bilgisi audit'e yazılır (§5) |
| `komutTipi` | string | Kapalı küme — §3 matrisindeki tip adları; bilinmeyen tip `KOMUT_TIPI_BILINMIYOR` rejected |
| `payload` | json | Domain komut gövdesi; `x-schema-revision` zarf düzeyinde taşınır, bilinmeyen revizyon işlenmez |
| `olusturmaZamaniClient` | timestamptz | Bilgilendirme; server zamanı `kabul_zamani` olarak authoritative'dir |
| `oncekiKomutId` | uuidv7 \| null | Ayni cihazda varsayilan sonuca dayali uretilen komutun bagli oldugu zarf; null = bagimsiz. Bagli zincir semantigi §4 `BAGIMLI_REDDEDILDI` satiri |
| `zarfRevizyonu` | int | Envelope şema revizyonu; bilinmeyen revizyon `ZARF_REVIZYON` rejected |

Envelope durumları kapalı kümedir — `Pending` (local outbox'ta),
`Gonderiliyor`, `KabulEdildi`, `Rejected`, `Conflicted`. `Rejected` ve
`Conflicted` terminalleri kullanıcıya görünür kalır (INV-OFF-004);
başarısız sync başarılı gösterilemez.

## 3. Domain bazlı offline yetenek matrisi

Bir komut tipi ancak aşağıdaki üç koşulu sağlarsa offline zarfa
alınabilir:

1. **Dedupe edilebilir**: `komutId` + `idempotencyKey` ile server
   tekil sonuç üretebilir (domain zaten idempotent contract taşır).
2. **Etkisi server'da yeniden üretilebilir**: komutun finansal/stok
   etkisi client'ta hesaplanmış snapshot'a değil server'ın güncel
   kurallarına dayanır (INV-OFF-003); client hesaplaması yalnız
   önizlemedir.
3. **Durumu görünür**: pending/stale/rejected/conflicted istemcide
   rozete bağlanır (INV-OFF-004).

Pilot kararı (bu fazın kabulü):

| Domain | Komut tipi | Offline zarf | Koşul / not |
| --- | --- | --- | --- |
| Sales | `satis-taslak-olustur`, `satis-kalem-ekle`, `satis-kalem-cikar` | Açık | Taslak henüz finans etkisi üretmez; server mevcut taslak kurallarıyla doğrular |
| Sales | `satis-tamamla` | Açık — `Pending` etkili | Finans+stok etkisi server tek-tx'inde; client'ta bakiye değişmiş gösterilmez, `pending` rozeti zorunlu. Bu sonuca dayali uretilen sonraki komutlar `oncekiKomutId` ile baglanir (§4 cascade) |
| Sales | `ters-satis` | Kapalı — zarfa alinmaz | Reversal zinciri (tek-ters claim + orijinal FOR UPDATE) server-tx bariyeri ister. Kapali komut outbox'a girmez: istemci islemi uretemez, kullaniciya `cevrimdisi` gosterilir; zarf-tip kumesinde yoktur, baglaninca da gonderilmez — islem ancak online tekrar denenir |
| Delivery | `gorev-yola-cik`, `teslimat-basarisiz-bildir` | Açık | Kurye sahası; durum bariyeri geçmiş çağrı server'da replay/durum-ret üretir |
| Delivery | `teslim-et` | Açık — `Pending` etkili | Stok+cari+emanet etkisi server tek-tx'inde; fiyat kurali §4 `FIYAT_UYUMSUZ` satiri. Bu sonuca dayali sonraki komutlar `oncekiKomutId` ile baglanir (§4 cascade) |
| Delivery | `gorev-iade-kapat` | Kapalı | Sayım reconciliation'ı canlı karşılaştırma ister |
| Accounting | kasa/tahsilat/gider/sayim/gun-kapat/fark-onay/duzeltme | Kapalı | §4 concurrency bariyerleri FOR UPDATE + tek-tx ister; offline üretim anlamsız — P11 §5 defer'ı bu kararla kapanır |
| Inventory | stok hareket yazımları | Kapalı | Ledger + projection ayni tx bariyeri (SOT-INV-003) |
| Orders | siparis/dispatch komutlari | Kapalı | Dispatch yarışı atomik claim ister (SOT-ORD-002) |
| Customers / TenantOps / Fleet / Cylinders / Pricing | yazma komutlari | Kapalı | Pilot kapsam disi |
| Tum domainler | read projection (katalog, musteri, gorev listesi) | Açık — cache | §6 stale kurallari; cache authoritative degildir |

Yeni komut tipi matrise ancak üç koşulun kanıtıyla ve contract/PR
kaydıyla eklenir; matris dışı tip `KOMUT_TIPI_BILINMIYOR` rejected'dir.

## 4. Conflict çözüm matrisi

ADR-009: silent last-write-wins yasaktır (INV-OFF-001); çözülemeyen
`Conflicted` durumuna alınır ve Conflict Review'a gider. Domain ×
senaryo politikası:

| Senaryo | Politika | Sonuç durumu |
| --- | --- | --- |
| Aynı `komutId` + aynı zarf içeriği tekrar | Dedupe — ilk kabul edilmiş kayıt replay edilir | `KabulEdildi` (replay) |
| Aynı `komutId` + farklı zarf içeriği | Kimlik başka zarfa bindirilemez — kayıtlı karar dönmez | `Rejected` (`ZARF_UYUMSUZ`) |
| Aynı `idempotencyKey` + aynı payload | Domain idempotency replay'i | `KabulEdildi` (replay) |
| Aynı `idempotencyKey` + farklı payload | `IDEMPOTENCY_CONFLICT` | `Rejected` |
| Sıra boşluğu (`cihazSirasi` atlaması) | Komut bağımsız doğrulanır; boşluk `audit'e siraya_gore_bosluk` olarak yazılır — komut bekletilmez | Kural sonucu |
| Aynı `(cihaz, cihazSirasi)` farklı `komutId` | Sıra tek tüketilir; tüketilmemiş geç-gelen sıra ise bağımsız doğrulanır | `Rejected` (`SIRA_DEDUPE`) / Kural sonucu |
| Stale base-version (payload beklenen domain state'inden türetilmiş) | Domain'in optimistic-version/barrier kuralı geçer; çözülemezse `Conflicted` | `Rejected` veya `Conflicted` |
| `teslim-et`'te fiyat uyumsuzlugu: payload `beklenenBirimFiyat`/`beklenenToplam` tasir; server mevcut fiyatla birebir eslesirse isler, farkliysa yeni fiyatla otomatik islem **yasak** — musteriye gosterilen tutar beyani vardir | `Conflicted` (`FIYAT_UYUMSUZ`) → Conflict Review |
| Finans/stok etkili çakışma (ör. offline teslim-et başka teslimatın son stokuyla çakışır) | Otomatik merge yok — `Conflicted` → Conflict Review | `Conflicted` |
| Bagimli komut: `oncekiKomutId` ile bagli oldugu zarf `Rejected`/`Conflicted` oldu | Komut domain'e **teslim edilmez** — kirik workflow yerine deterministic cascade; kullaniciya gosterilir | `Rejected` (`BAGIMLI_REDDEDILDI`) |
| Yetki/tenant/cihaz revokesi (INV-OFF-003) | Güncel server doğrulaması reddeder | `Rejected` (`YETKI`/`TENANT_UYUMSUZ`/`CIHAZ`) |
| Bilinmeyen `komutTipi`/`zarfRevizyonu` | Sessizce islenmez | `Rejected` |

Tamamlanmış ledger kaydı conflict çözümü için değiştirilmez (ADR-009);
çözüm gerekiyorsa domain'in reversal/correction yolu (P11 §3) kullanılır.

## 5. Sıra ve doğrulama kuralları (TBP-158 zemin)

- `cihazSirasi` cihaz başına monotondur; server son işlenen sırayı
  `(tenant, cihaz)` bazında saklar ve audit'e yazar.
- Sıra boşluğu komutu reddettirmez — offline komutlar birbirinden
  bağımsız doğrulanır; boşluk izlenebilirlik bilgisidir.
- Bosluk recovery protokolu: server her sync kabul cevabinda
  `(tenant, cihaz)` icin `sonIslenenSira` ve beklenen araliktaki
  `eksikSira` listesini doner. Client eksik siraya ait zarf local
  outbox'ta `Pending`/`Gonderiliyor` ise yeniden gonderir; zarf
  terminal (`KabulEdildi`/`Rejected`/`Conflicted`/discard) ise bosluk
  kalici sayilir ve `siraya_gore_bosluk` audit'iyle kapatilir —
  komut kaybi sessiz kalmaz, kullaniciya `KAYIP_KOMUT` uyarisi
  gosterilir.
- `kabul_zamani` server saatidir; client saati sıralama authority
  değildir.
- Out-of-order gelen komut mevcut state'i geri alamaz — domain durum
  bariyeri geçmiş çağrıyı replay/ret üretir.

## 6. Stale data ve refresh kuralları (TBP-159 zemin)

- Local read projection `son_guncelleme` ve `kaynak_revizyon` taşır;
  TTL'siz veri `stale` rozetiyle gösterilir, authoritative gibi sunulamaz.
- `Pending`/`Rejected`/`Conflicted` zarf durumu her ilgili ekranda
  görünür rozet ister; kullanıcı action'ı (retry/discard) Conflict
  Review akışına bağlanır.
- Discard semantigi: `Rejected`/`Conflicted` terminal zarf immutable
  kalir. Kullanicinin discard'i zarfi yalniz aktif retry/outbox
  kuyrugundan cikarir; orijinal zarf ve terminal sonucu local outbox
  gecmisinde silinmeden korunur. Terminal zarf duzenlenip tekrar
  gonderilemez — islemin tekrar denenmesi yeni `komutId` + yeni
  `idempotencyKey` tasiyan **yeni bir zarftir**.
- Refresh, server'dan revizyonlu çekimdir; cihazın yerel yazısı
  kabul edilmeden cache'i authoritative gibi ezemez.

## 7. Doğrulama — P12 ticket ↔ sözleşme maddesi

| Ticket | Sözleşme maddesi | Kanıt beklentisi |
| --- | --- | --- |
| TBP-153 bu belge | §1..§6 | Matris ve zarf sözlüğü; review.md kaydı |
| TBP-154 local projection | §1 (istemci local store), §6 | Drift/SQLite şeması + metadata alanları |
| TBP-155 durable outbox | §2 (Pending/Gonderiliyor), ADR-008 | Uygulama kapanışı kayıpsız; pending görünür |
| TBP-156 envelope modeli | §2 | Kapalı alan kümesi + revizyon + tip kümesi |
| TBP-157 sync coordinator | §2, §5, §6 | Bounded retry/backoff; connectivity state; başarısız sync başarılı gösterilemez |
| TBP-158 sequence/idempotency | §4, §5 | komutId dedupe, sıra boşluğu audit'i, tenant/yetki yeniden doğrulama testleri |
| TBP-159 stale/refresh | §6 | Stale rozeti + revizyonlu refresh testleri |
| TBP-160 conflict resolver | §4 | Çözülemez → `Conflicted` + Conflict Review; finans/stok silent-merge ret testleri |

## 8. Ertelenenler / kapsam dışı

| Konu | Neden defer | Ilgili karar |
| --- | --- | --- |
| Kasa/finans komutlarının offline kabulü | §3 pilot kararı: FOR UPDATE + tek-tx bariyerleri offline'da anlamsız; istemci çevrimdışı gösterir | §3 |
| Gerçek-zamanlı push/sync kanalı | Pilot'ta pull-tabanlı sync | — |
| Conflict Review UI akışı | TBP-160 resolver state'ini tüketir; ekran tasarımı ayrı iş | — |
| Çok-cihaz aynı-actor eşzamanlılığı | Cihaz başına sıra zaten bağımsız; çakışma §4 matrisine girer | — |
| Envelope imzalama | Kanal TLS + tenant sınırı yeterli varsayımı; ihtiyaç doğarsa ayrı karar | — |
| Offline cihaz lisans gate'i | ADR-010 `Onerildi`; imza/revoke/clock-tamper politikasi TBP-172 kabul kriterlerine bagli — sozlesme bu fazda yalniz cihaz kayit dogrulamasi zorlar | TBP-172 |

## 9. Onay ve durum

- Olusturan: TBP-153 (P12 contract faz baslangici).
- Durum: `Taslak` — PR incelemesi + review.md kaydi ile `Kabul` olur.
- Uygulama kurali: sonraki P12 ticket'lari bu sozlesmeyle celisemez;
  celiski varsa implementasyon durur ve `SPEC_REQUIRED`/`BLOCKED` olarak
  raporlanir.
