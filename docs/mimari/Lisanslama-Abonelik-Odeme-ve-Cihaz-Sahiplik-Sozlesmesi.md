# Lisanslama, Abonelik, Ödeme ve Cihaz Sahiplik Sözleşmesi (SOT-LIC-001 / SOT-DEV-001 / SOT-BIL-001)

Bu belge, `SOT-LIC-001`, `SOT-DEV-001` ve `SOT-BIL-001`'in P13
rafinesidir: abonelik, lisans, cihaz ve ödeme yaşam döngülerinin kapalı
state machine kayıtları, Billing→Licensing sınırı, lisans enforcement
politikası ve webhook doğrulama kurallarının normatif kaydıdır. Amaç,
merkezi SaaS katmanında lisans ve ödeme gerçeğinin tek sahipten, fail-closed
ve denetlenebilir biçimde yönetilmesidir.

Normatif referanslar: `TupBayiProje_State_Machine_ve_Yasam_Dongusu_
Standardi.md` (kayıt şeması, transition contract, hata kodları),
`TupBayiProje_Global_Invariantlar.md` (`INV-PAY-001..003`,
`INV-AUD-001..003`), `Master-DB-Sema-Sozlesmesi.md` (kayıt whitelist'i),
`TupBayiProje_Source_of_Truth_ve_Domain_Ownership.md` (`SOT-LIC-001`,
`SOT-DEV-001`, `SOT-BIL-001`), `ADR-010` (cihaz offline lisansı,
`Onerildi`), `ADR-002` (Master/tenant DB sınırı).

## 1. Sahiplik modeli

- **Licensing** (`Moduller/Licensing`): `Abonelik` (subscription, trial,
  grace, suspension) ve `Lisans` state'inin (`SOT-LIC-001`) ile `Cihaz`
  aktivasyon/limit/revoke state'inin (`SOT-DEV-001`) sahibidir. Kayıtlar
  yalnız Master DB'dedir; tenant business verisi taşımaz.
- **Billing** (`Moduller/Billing`): `OdemeNiyeti`, `OdemeDenemesi` ve
  `OdemeSaglayiciOlayi` kayıtlarının — ödeme gerçeğinin — sahibidir
  (`SOT-BIL-001`). Sağlayıcı webhook'unu yalnız Billing işler.
- **Sınır**: Licensing provider webhook'unu doğrudan yorumlayamaz;
  abonelik/lisans state değişikliği yalnız Billing'in doğrulanmış ödeme
  state geçişini taşıyan contract event'i üzerinden yapılır
  (`INV-PAY-003`). Billing lisans/cihaz state'ine yazamaz.
- **Audit**: Licensing/Billing transition ve webhook olayları control-plane
  audit'idir; `DenetimKaydi`'ne Audit pipeline'ı yazar (`SOT-AUD-001`).
- Client beyanı (lisans durumu, cihaz kimliği, ödeme sonucu) authoritative
  değildir; enforcement kararı server-side üretilir (§4, ADR-010).

## 2. State machine kayıtları

Kayıt şeması ve transition contract'ı State Machine standardı §2/§3'tür.
Aşağıdaki dört machine kapalı durum kümesiyle tanımlıdır; `ANY -> X` ve
joker transition yoktur.

### 2.1 `SM-SUB-001` — Abonelik

| Alan | Değer |
| --- | --- |
| Sahip domain | Licensing |
| Aggregate | `Abonelik` (`abonelik`, Master DB, `SOT-LIC-001`) |
| Initial state | `Trial` |
| States | `Trial`, `Aktif`, `Grace`, `Askida`, `Iptal` (terminal), `SuresiDoldu` (terminal) |
| Error namespace | `SUB_STATE_*` |
| Audit sınıfı | Control-plane; transition + actor + correlation (`INV-AUD-001`) |
| Jira kaynağı | `TBP-166` |
| Test Oracle | `GS-TBP-176-*` (trial expiry, grace, suspension geçişleri) |

| `TransitionId` | From | To | Tetikleyici | Guard / kural |
| --- | --- | --- | --- | --- |
| `SUB-T01` | `Trial` | `Aktif` | Billing `SubscriptionPaid` contract event'i | Ödeme bu aboneliğin `OdemeNiyeti`'ne bağlı (`INV-PAY-003`); event idempotent tüketilir |
| `SUB-T02` | `Trial` | `SuresiDoldu` | Zaman tabanlı worker | `now > trialBitis`; grace'siz trial bitimi |
| `SUB-T03` | `Aktif` | `Grace` | Zaman tabanlı worker | `now > donemBitis` ve yenileme ödemesi doğrulanmadı |
| `SUB-T04` | `Grace` | `Aktif` | Billing `SubscriptionPaid` | `SUB-T01` ile aynı kural; yeni `donemBitis` event'te taşınır |
| `SUB-T05` | `Grace` | `Askida` | Zaman tabanlı worker | `now > graceBitis` |
| `SUB-T06` | `Aktif`, `Trial`, `Grace` | `Askida` | Operatör suspension command'ı | `SaaSOperatoru` yetkisi; neden kodu zorunlu |
| `SUB-T07` | `Askida` | `Aktif` | Operatör command'ı veya `SubscriptionPaid` | Operatör: askıya alma nedeni kaldırıldı. Ödeme: `SUB-T01` kuralı |
| `SUB-T08` | `Askida` | `Iptal` | Operatör iptal command'ı | `SaaSOperatoru` yetkisi; neden kodu zorunlu |
| `SUB-T09` | `Trial`, `Aktif`, `Grace` | `Iptal` | Müşteri/operatör iptal command'ı | İptal terminaldir; iade kararı Billing'in işidir (§3), abonelik state'ini geri almaz |
| `SUB-T10` | `Aktif` | `Aktif` | Billing `SubscriptionPaid` (erken yenileme) | `SUB-T01` kuralı (`INV-PAY-003`, event idempotent). Abonelik aktifken sonraki dönem ödenebilir: kesinti olmaz, bitiş **mevcut `donemBitis`'ten** uzar — ödeme gününden değil. `donemBitis` event'te taşınır; taşınan bitiş mevcut bitişten büyük değilse veya niyet `sonOdemeNiyetiId` ise bildirim eski/tekrar sayılır — state etkisi yoktur (`INV-PAY-002`) |

`Trial`/`Aktif`/`Grace` yazma erişimi açık; `Askida`, `Iptal`,
`SuresiDoldu` erişim etkisi §4 matrisindedir.

**Zaman-tabanlı orkestrasyon (TBP-176):** `SUB-T02/T03/T05` geçişleri
`AbonelikYasamDongusuServisi.ZamanlanmisGecisleriUygulaAsync` ile uygulanır
(gerçek zamanlayıcı/hosting ayrı iş). Her abonelik `FOR UPDATE` kilitlenir,
koşul kilit altında yeniden doğrulanır; `SUB-T02` LIC-T04 cascade'ini
(lisans `GeriAlindi` + canlı cihazlar `GeriAlindi`), `SUB-T05` LIC-T02
cascade'ini (Aktif lisans `Askida` + Aktif cihazlar `Askida`) abonelik
geçişiyle aynı commit'te uygular. Lisans grafiği `Beklemede→Askida`
tanımlamadığı için `Beklemede` lisans `SUB-T05`'te dokunulmaz kalır.
Kanıt: `GS_TBP_176_01..06`.

### 2.2 `SM-LIC-001` — Lisans

| Alan | Değer |
| --- | --- |
| Sahip domain | Licensing |
| Aggregate | `Lisans` (`lisans`, Master DB, `SOT-LIC-001`) |
| Initial state | `Beklemede` |
| States | `Beklemede`, `Aktif`, `Askida`, `GeriAlindi` (terminal) |
| Error namespace | `LIC_STATE_*` |
| Audit sınıfı | Control-plane; transition + tetikleyici abonelik olayı |
| Jira kaynağı | `TBP-166` |
| Test Oracle | `GS-TBP-176-*` |

| `TransitionId` | From | To | Tetikleyici | Guard / kural |
| --- | --- | --- | --- | --- |
| `LIC-T01` | `Beklemede` | `Aktif` | Abonelik `Trial` veya `Aktif` oluşu | Aynı domain içi orkestrasyon; abonelik yaratıldığında lisans beklemeye, ilk trial/aktif geçişinde aktife alınır |
| `LIC-T02` | `Aktif` | `Askida` | Abonelik `Askida` geçişi | `SM-SUB-001` `SUB-T05`/`SUB-T06` ile **aynı Master DB transaction'ında** commit edilir (standart §4 adım 8-9); abonelik ve lisans state'i ayrı ayrı commit edilemez — ara durum (`Askida` abonelik + `Aktif` lisans) gözlenemez |
| `LIC-T03` | `Askida` | `Aktif` | Abonelik `Aktif` geçişi | `SUB-T07` ile aynı transaction'da; `LIC-T02` atomiklik kuralı |
| `LIC-T04` | `Beklemede`, `Aktif`, `Askida` | `GeriAlindi` | Abonelik `Iptal`/`SuresiDoldu` geçişi veya operatör revoke | `GeriAlindi` terminaldir; yeniden lisans yeni `Lisans` kaydıdır |

`Lisans`, cihaz aktivasyonunun ve lisans enforcement sorgusunun
tek authoritative kaynağıdır; abonelik state'i doğrudan cihaza lisans
kararı olarak kullanılmaz.

### 2.3 `SM-DEV-001` — Cihaz

| Alan | Değer |
| --- | --- |
| Sahip domain | Licensing |
| Aggregate | `Cihaz` (`cihaz`, Master DB, `SOT-DEV-001`) |
| Initial state | `Kayitli` |
| States | `Kayitli`, `Aktif`, `Askida`, `GeriAlindi` (terminal) |
| Error namespace | `DEV_STATE_*` |
| Audit sınıfı | Control-plane; aktivasyon/revoke ayrı audit sınıfı |
| Jira kaynağı | `TBP-166` |
| Test Oracle | `GS-TBP-176-*` (limit, revoke, askı) |

| `TransitionId` | From | To | Tetikleyici | Guard / kural |
| --- | --- | --- | --- | --- |
| `DEV-T01` | `Kayitli` | `Aktif` | İlk aktivasyon command'ı | Lisans `Aktif` ve `aktifCihazSayisi < cihazLimiti`; aşımda kararlı `CIHAZ_LIMIT_ASIMI` (`DEV_STATE_PRECONDITION_FAILED` sınıfı) |
| `DEV-T02` | `Aktif` | `Askida` | Operatör askı command'ı veya lisans `Askida` | Lisans askısı cihazları toplu askıya alır |
| `DEV-T03` | `Askida` | `Aktif` | Operatör command'ı veya lisans `Aktif` | `DEV-T01` guard'ları yeniden doğrulanır (limit dahil) |
| `DEV-T04` | `Kayitli`, `Aktif`, `Askida` | `GeriAlindi` | Operatör revoke veya lisans `GeriAlindi` | Terminaldir; cihaz kaydı yeniden aktive edilemez — yeni kayıt yeni `Cihaz` satırıdır |

Uygulama notu (TBP-173): `aktifCihazSayisi` yalnız `Aktif` cihazları sayar
(`Kayitli`, `Askida`, `GeriAlindi` saymaz). Aktivasyon, askı ve revoke
komutları tek Master DB transaction'ında çalışır; aynı lisansa ait tüm
komutlar `lisans` satırını `SELECT ... FOR UPDATE` ile sıralar, böylece limit
sayımı kilit altında yapılır ve eşzamanlı aktivasyonlar limiti aşamaz.
Lisans/cihaz komutları aynı `DbContext` üzerinde çağıranın hazırladığı
abonelik geçişiyle tek `SaveChanges`'te commit edilir (`LIC-T02` atomikliği:
çağıran `abonelik.AskiyaAl` + lisans komutunu aynı context'te yapar);
lisans/cihaz kayıtlarında bekleyen değişiklik varken komut
`DEV_BEKLEYEN_DEGISIKLIK` ile fail-closed reddedilir. Cihaz geçişlerinin
control-plane audit kaydı (aktör/correlation) endpoint ve audit kompozisyonu
gelince ayrı iş olarak bağlanır; bu ticket audit yazmaz.
Lisans askısı `Aktif` cihazları, lisans revoke'u tüm canlı cihazları aynı
transaction'da toplu geçirir. Lisans `Aktif`'e dönünce cihazlar otomatik
aktive edilmez; her cihaz için `DEV-T03` operatör komutu ve limit
doğrulaması gerekir (fail-closed). Kararlı kodlar: `CIHAZ_LIMIT_ASIMI`,
`DEV_LISANS_AKTIF_DEGIL`, `DEV_LISANS_GERI_ALINDI`, `DEV_BULUNAMADI`,
`DEV_GECIS_GECERSIZ`, `LIC_GECIS_GECERSIZ`.

`cihazLimiti`, `trialSuresi`, `graceSuresi` ve `donemSuresi` plan
parametresidir — değerler `Abonelik`/plan kaydında taşınır, bu sözleşme
mekanizmayı sabitler; sayısal değerler operatör/politika kararıdır (§8).

### 2.4 `SM-PAY-001` — Ödeme Niyeti

| Alan | Değer |
| --- | --- |
| Sahip domain | Billing |
| Aggregate | `OdemeNiyeti` (`odeme_niyeti`, Master DB, `SOT-BIL-001`) |
| Initial state | `Beklemede` |
| States | `Beklemede`, `Islemede`, `Basarili` (terminal), `Basarisiz`, `Iptal` (terminal), `Iade` (terminal) |
| Error namespace | `PAY_STATE_*` |
| Audit sınıfı | Control-plane; webhook olayı + dedup referansı (tam ödeme verisi yazılmaz, `INV-AUD-003`) |
| Jira kaynağı | `TBP-166` |
| Test Oracle | `GS-TBP-176-*` (duplicate/out-of-order webhook) |

| `TransitionId` | From | To | Tetikleyici | Guard / kural |
| --- | --- | --- | --- | --- |
| `PAY-T01` | `Beklemede` | `Islemede` | İlk `OdemeDenemesi` provider'a gönderildi | Deneme kaydı aynı transaction'da yaratılır |
| `PAY-T02` | `Islemede` | `Basarili` | Doğrulanmış `OdemeSaglayiciOlayi` (success) | İmza + dedup + sıra kuralları §5; `INV-PAY-001/002` |
| `PAY-T03` | `Islemede` | `Basarisiz` | Doğrulanmış `OdemeSaglayiciOlayi` (failure) | `Basarisiz` terminale yakın ama çıkışlı: `PAY-T04` ile yeni deneme mümkün |
| `PAY-T04` | `Basarisiz` | `Islemede` | Yeni `OdemeDenemesi` | `PAY-T01` kuralı; deneme sayısı sınırı plan/parametre kararı (§8) |
| `PAY-T05` | `Beklemede`, `Islemede`, `Basarisiz` | `Iptal` | İptal command'ı (operatör/abonelik iptali) | Provider'a gönderilmiş deneme varsa iptal provider tarafında da kapatılır |
| `PAY-T06` | `Basarili` | `Iade` | Doğrulanmış refund olayı | `Basarili`'den tek tanımlı çıkış; iade abonelik state'ini geri almaz — abonelik etkisi Licensing'in ayrı kararıdır |

`OdemeDenemesi` ayrı state machine değildir: deneme kaydı `PAY-T01`/`PAY-T04`
içinde yaratılır ve provider sonucu `OdemeSaglayiciOlayi` olarak dedup'lu
append-only tutulur.

## 3. Billing → Licensing sınırı

1. Billing, `SM-PAY-001` `Islemede -> Basarili` geçişini commit ettikten
   sonra `SubscriptionPaid` contract event'ini üretir (standart §8: commit
   edilmemiş state için event yok). Event en az `odemeNiyetiId`,
   `abonelikId`, yeni `donemBitis`, event kimliği ve `occurredAt` taşır.
2. Licensing bu event'i tek giriş noktasından, idempotent tüketir:
   aynı event kimliği ikinci `SUB-T01`/`SUB-T04`/`SUB-T07`/`SUB-T10`
   üretemez. `Aktif` abonelikte event `SUB-T10`'dur: bitiş mevcut
   `donemBitis`'in üzerine bir dönem eklenmiş haliyle taşınır (hesap intent
   yaratımında yapılır); daha eski veya tekrar bildirim state'i değiştirmez.
3. Licensing'in abonelik/lisans/cihaz state'i Billing tarafından doğrudan
   yazılamaz; `Iade` olayı aboneliği otomatik askıya/iptale götürmez —
   Licensing'in ayrı transition kararıdır.
4. `Abonelik` -> `OdemeNiyeti` bağı niyet yaratımında kurulur; Licensing
   ödeme başlatmak için Billing'in command contract'ını çağırır, provider
   API'sini doğrudan bilmez.

## 4. Lisans enforcement politikası (TBP-174 zemin)

Enforcement kararı tek kanaldan üretilir: `LisansDurumu` sorgusu `Lisans`
+ abonelik erişim matrisini birleştirir. Client'ın önbelleği veya bayrağı
authority değildir; **istemci tarafı** offline lisans kararı yalnız
`ADR-010` imzalı artefact'iyle mümkündür (§6) — server-side sync kabul
enforcement'ı (kayıtlı cihaz + `Lisans` state) artefact'ten bağımsız
her zaman uygulanır.

| Abonelik state | Lisans state | Yazma erişimi | Sync kabulü | Görünüm |
| --- | --- | --- | --- | --- |
| `Trial`, `Aktif`, `Grace` | `Aktif` | Tam | Açık | Grace'de süre uyarısı gösterilir |
| `Askida` | `Askida` | Read-only | Yeni mutating komut ret (`LIC_SUSPENDED`); okuma/kuyruk sorgusu açık | Askı bandı + neden |
| `Iptal`, `SuresiDoldu` | `GeriAlindi` | Read-only | Ret (`LIC_EXPIRED`) | Sonlandırma bilgisi |
| (lisans hiç yok) | — | Kapalı | Ret (`LIC_YOK`) | Kurulum durumu |

Uygulama notu (TBP-174): karar tek noktada `Licensing` üretilir
(`ILisansDenetimiSozlesmesi`); sync intake (`SenkronKomutAlimi`) dedupe
sonrası, `DogrulaAsync`/cihaz kontrolü öncesi uygular — `LIC_*`/
`DEV_REVOKED` kodları sync-cihaz kontrolüyle maskelenmez. Ret kalıcı
`senkron_komut` kaydı yazılmaz; deterministik yeniden hesaplanır —
askıdaki zarf istemci outbox'ında bekler ve lisans `Aktif`'e dönünce aynı
zarf yeniden gönderilip kabul edilir ("kuyrukta kalır"); önceden kabul
edilmiş zarfın replay'i askıda bile replay sonucunu döner. İstemci tarafı
`SyncLisansBeklet` varyantıyla `LIC_SUSPENDED`/`LIC_YOK`'u `Pending`'e
çevirir — deneme bütçesi harcanmaz; `LIC_EXPIRED`/`DEV_REVOKED` terminal
`SyncRet`'tir. Sıralama içinde: karar cihazdan `lisansId`'ye iner
(tenant'ın `GeriAlindi` + yeni lisans satırları birlikte durabilir;
cihazın bağlı olduğu lisans otoritedir), lisans yoksa `LIC_YOK`, cihaz
yoksa `DEV_REVOKED`; `beklemede` lisans kapalıdır (`LIC_EXPIRED`) ve
`DEV_REVOKED` kayıtsız/`Aktif` olmayan tüm cihaz durumlarını kapsar (asli
state istemciye sızmaz). Denetim bağı isteğe bağlı parametredir — DI
kaydı `Program.cs`'te yapıldı ama intake'in endpoint tüketicisi henüz
yok; bağlanmadan intake gate'siz önceki davranışı sürdürür (bilinen
ara-dönem sınırı, handoff riski).

`Askida` iken read-only: yeni satış/teslimat/kasa komutu ret edilir;
mevcut veri okunur ve outbox'a yazılmış bekleyen zarf kuyrukta kalır —
silinmez, lisans `Aktif`'e döndüğünde normal akış sürer. `CIHAZ_LIMIT_ASIMI`
aktivasyonda, `DEV_REVOKED`/`LIC_*` kodları sync kabulünde kararlı hata
olarak döner.

## 5. Webhook doğrulama, tekrar ve sıra kuralları

1. **İmza** (`INV-PAY-001`): `OdemeSaglayiciOlayi` yalnız provider imzası
   doğrulandıktan sonra `odeme_saglayici_olayi`'ne yazılır ve state'e
   uygulanır. İmza başarısız olay reddedilir ve audit'lenir; state etkisi
   yoktur. İmza anahtarı provider adapter'ında tutulur, log'a yazılmaz.
2. **Dedup** (`INV-PAY-002`): `providerOlayId` UNIQUE; aynı olay ikinci kez
   geldiğinde işlenmiş sonuç döner (idempotent replay), ikinci etki yok.
3. **Sıra** (`INV-PAY-002`): provider olayları `providerOlayZamani` (veya
   provider'ın monoton sıra alanı) üzerinden değerlendirilir; mevcut
   `OdemeNiyeti` state'inden daha eski sonuca ait olay state'i geri alamaz.
   Sıra bilinmiyorsa olay `SirasiBelirsiz` olarak karantinaya alınır —
   sessiz uygulanmaz.
4. **İlk işleme**: dedup claim'i atomik insert ile yapılır (check-then-act
   yok); eşzamanlı webhook yarışında UNIQUE ihlali deterministik
   replay/conflict sonucudur (TBP-169/170/175).

   **Eşzamanlılık stratejisi (TBP-175 kararı):** PostgreSQL advisory lock
   **benimsenmiyor**. Kilit gereken her kaynak tek doğal satıra
   indirgeniyor: `saglayici_olay_id` dedup claim'i unique constraint,
   aynı niyete yarışan farklı olaylar `odeme_niyeti` satırının `xmin`
   optimistic-concurrency + bounded retry'siyle serileşir — `xmin`
   kaybedeni fresh state'le yeniden değerlendirilip sıra/geçiş kuralına
   göre `Islendi` veya `SirasiBelirsiz` karantinaya düşer. §4.4
   advisory-lock önkoşulu ("doğal row lock yoksa") karşılanmıyor;
   session-scoped lock zaten yasaktır. Kanıt:
   `EszamanliIkiFarkliOlayAyniNiyette_TekIslendiTekKarantina` — niyet
   okumasında kurulan rendezvous iki tx'i aynı stale `xmin` ile yazmaya
   götürür; kaybedenin ikinci tam geçişi (concurrencia retry yolu)
   `DedupOkumaSayisi >= 3 && SonIslenenOkumaSayisi >= 3` ile gözlenir —
   `sonIslenen` okuması uygulanan ve karantinaya düşen olayda ortaktır,
   unique-ihlali ikinci geçişi ise bu sorguya hiç ulaşmaz; çift sayaç
   retry'ı dal seçiminden bağımsız ayırt eder. Tetikleyici:
   niyet başına birden çok kaynağı aynı anda tutan yeni bir akış eklenirse
   strateji §4.4 koşullarıyla yeniden değerlendirilir.
5. **Bilinmeyen event türü**: state'e uygulanmaz; append-only kayıt +
   telemetry ile görünür kalır.

## 6. Offline lisans artefact'i (TBP-172)

`ADR-010` `Onerildi` durumundadir. TBP-172 Human Gate kararlari (2026-12-21):

| Konu | Karar |
| --- | --- |
| Imza | ECDSA P-256 + SHA-256, IEEE P1363 imza bicimi; private key yalniz sunucuda, cihaza SPKI public key gider |
| Rotasyon | Artefact `kid` tasir; cihaz birden cok aktif public key tutar; bilinmeyen `kid` fail-closed ret |
| Gecerlilik | 7 gun (`duzenlemeZamani` + 7 gun); sinirda `now >= bitis` dolmus sayilir |
| Clock-tamper | Cihaz monoton `sonGorulen` saklar; `now < sonGorulen - 5dk` veya `now < duzenlemeZamani - 5dk` ret (`SaatGeriAlindi`) |

Artefact: `v1|kid|lisansId|cihazId|tenantId|duzenleme|bitis` kanonik ASCII bayt
dizisi imzalanir; tasima bicimi `base64url(kanonik).base64url(imza)`. Dogrulama
sirasi: bicim, kid, imza, cihaz/tenant, saat, sure; imza dogrulanmadan icerik
hakkinda karar verilmez. Uretim yalniz `Aktif` lisans + `Aktif` cihaz icin
yapilir; revoke/askida artefakt uretilmez. Offline revoke gecikmesi en cok
gecerlilik suresi kadardir (7 gun); server sync kabul enforcement'i (§4)
artefact'ten bagimsiz her zaman uygulanir.

Bu ticket referans uretici/dogrulayici ve negatif testleri saglar. Istemci
tarafi dogrulayici (Flutter), HTTP dagitim endpoint'i ve private key saklama
isletimi ayri islerdir; o zamana dek istemci offline lisans kapisi uygulanmaz
ve mutating komutlar server'da fail-closed yakalanir.

## 7. Doğrulama — P13 ticket ↔ sözleşme maddesi

| Ticket | Sözleşme maddesi | Kanıt beklentisi |
| --- | --- | --- |
| TBP-166 bu belge | §1..§6 | Machine kayıtları + transition tabloları; review.md kaydı |
| TBP-167 Master DB modelleri | §2 | `abonelik`/`lisans`/`cihaz`/`odeme_*` şema + kapalı durum alanları |
| TBP-168 IPaymentGateway | §3, §5 | Adapter contract; imza doğrulama seam'i |
| TBP-169 Webhook inbox | §5 | `providerOlayId` dedup + append-only kayıt |
| TBP-170 Signature/replay/sıra | §5, `INV-PAY-001/002` | İmza ret, duplicate replay, out-of-order karantina testleri |
| TBP-171 Ödeme→abonelik aktivasyonu | §3, `INV-PAY-003` | `SubscriptionPaid` event → `SUB-T01/T04/T07/T10` geçiş + erken-yenileme idempotency testleri |
| TBP-172 Signed offline license | §6, `ADR-010` | İmza/revoke/clock-tamper negatif testleri |
| TBP-173 Cihaz yaşam döngüsü | §2.3 | `DEV-T01..T04`, limit ve revoke testleri |
| TBP-174 License enforcement | §4 | Erişim matrisi uçtan uca; `LIC_*`/`DEV_*` kararlı kodlar |
| TBP-175 Payment concurrency | §5.4 | Atomik dedup claim + `xmin`/bounded-retry serileştirme kanıtı (advisory-lock benimsenmiyor, §5.4 karar notu) |
| TBP-176 Negatif senaryolar | §2, §5 | `GS-TBP-176-*`: duplicate/out-of-order webhook, trial expiry, grace, revoke |

## 8. Ertelenenler / açık kararlar

| Konu | Durum | İlgili iş |
| --- | --- | --- |
| `trialSuresi`, `graceSuresi`, `donemSuresi`, `cihazLimiti`, deneme sayısı sınırı | Plan/operatör parametresi — mekanizma sabit, değerler politika kararı | TBP-167 plan modeli |
| İmza algoritması, anahtar rotasyonu, artefact geçerlilik süresi, clock-tamper toleransı | Karara bağlandı (§6, 2026-12-21); ADR-010 durumu `Onerildi` kalır | TBP-172 |
| İstemci tarafı offline lisans kapısı (Flutter doğrulayıcı, dağıtım endpoint'i, private key işletimi) | Artefact biçimi TBP-172 ile tanımlı; istemci uygulaması ayrı iş, o zamana dek yok — bilinen ara-dönem sınırı; mutating komutlar server sync kabul enforcement'ında (`§4`) fail-closed yakalanır, sessiz geçiş üretmez | TBP-172 |
| Payment provider seçimi ve credential yönetimi | Adapter sözleşmesi §3/§5'e sabitli; vendor kararı ayrı | TBP-168 |
| `Askida` iken read-only'nin ince taneli kapsamı (hangi komut tipleri ret) | §4 matrisi `mutating komut` seviyesinde; komut listesi enforcement implementasyonunda Sync §3 kümesiyle uyumlu tutulur | TBP-174 |
| `SirasiBelirsiz` karantina olaylarının operatör çözüm akışı | Görünür + audit zorunlu; operatör UI kararı ayrı | TBP-186 |

## 9. Onay ve durum

- Oluşturan: `TBP-166` (P13 contract faz başlangıcı).
- Durum: `Taslak` — PR incelemesi + review.md kaydı ile `Kabul` olur.
- Uygulama kuralı: sonraki P13 ticket'ları bu sözleşmeyle çelişemez;
  çelişki varsa implementasyon durur ve `SPEC_REQUIRED`/`BLOCKED` olarak
  raporlanır.
