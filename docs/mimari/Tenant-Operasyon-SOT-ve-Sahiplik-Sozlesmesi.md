# Tenant Operations Source of Truth ve Sahiplik Sözleşmesi

**Jira:** `TBP-85`
**Durum:** Önerildi — normatif kayıtlar ve altyapı kanıtları mevcut (bkz. §6);
modül implementasyonu TBP-86…92'ye ait
**Normatif dayanaklar:** ADR-001, ADR-002, ADR-003, ADR-015, `INV-TEN-001`–`004`,
`../standartlar/TupBayiProje_Source_of_Truth_ve_Domain_Ownership.md`
(`SOT-OPS-001`–`004`), `Master-DB-Sema-Sozlesmesi.md`,
`Identity-SOT-ve-Tenant-Cozumleme-Sozlesmesi.md`,
`TupBayiProje_Global_Invariantlar.md`

Bu belge Tenant Operations bounded context'inin authoritative kapsamını,
fiziksel sahiplik sınırlarını ve diğer modüllerle erişim kurallarını kapalı bir
sözleşme olarak tanımlar. Yeni business rule getirmez; `SOT-OPS-*` kayıtlarını,
P05'te kurulan kimlik/tenant çözümleme zincirini ve TBP-65'in tenant DB
altyapısını bağlar.

## 1. Tenant Operations source of truth kapsamı

`SOT-OPS-*` uyarınca Tenant Operations'ın sahibi olduğu authoritative state:

| Kayıt | Veri | Fiziksel kaynak | Tek yazma yetkisi | Diğer domainlerin erişimi |
|---|---|---|---|---|
| `SOT-OPS-001` | İşletme profili, şube ve operasyon ayarları | Tenant DB | Tenant Operations | Kimlik ve scope içeren query contract'ları |
| `SOT-OPS-002` | Depo tanımı ve depo türü | Tenant DB | Tenant Operations | Inventory lokasyon referansı üzerinden |
| `SOT-OPS-003` | Tenant kullanıcı referansı ve şube ataması | Tenant DB | Tenant Operations | Identity kimliği referansı ve authorization query'si |
| `SOT-OPS-004` | Ürün kataloğu ve ürün temel bilgileri | Tenant DB | Tenant Operations | Pricing, Sales, Orders ve Inventory ürün kimliğiyle referanslar |

Tenant Operations dışında hiçbir modül bu kayıtları yazamaz; diğer domainler
yalnız `Sozlesmeler` katmanındaki query/contract yüzeyi üzerinden okur.
Projection, cache, rapor ve UI hiçbir zaman bu state'in authoritative
kaynağı değildir.

## 2. Fiziksel sahiplik sınırları

1. Tüm `SOT-OPS-*` verisi **tenant başına ayrı fiziksel PostgreSQL
   veritabanında** tutulur (ADR-001). Tenant business verisi Master DB'ye
   yazılamaz — SOT §2 control-plane sınırı ve `Master-DB-Sema-Sozlesmesi.md`
   whitelist'i bunu zaten yasaklar.
2. Tenant DB'de business tablolar `tup` şemasında kurulur
   (`TenantVeritabaniBootstrapper.TenantSemaAdi`; TBP-65 ara kararı, TBP-69
   provisioning contract'ıyla uyumlu — TBP-86'da `tup.isletme` ve `tup.sube`,
   TBP-87'de `tup.depo`, TBP-88'de `tup.kullanici_sube_atamasi`,
   TBP-89'da `tup.urun`, TBP-90'da `tup.isletme_operasyon_ayarlari`, TBP-91'de `tup.belge_numara_sayaci` ile teyit edildi). Migration geçmişi `tup.__tenant_migration_gecmisi`
   tablosundadır; DDL adımları `TenantMigrationAdimi` contract'ıyla modüllerden
   gelir ve `SqlTenantMigrationUygulayici` forward-only ve idempotent uygular.
3. Tenant DB ile Master DB arasında **fiziksel bütünlük (FK) yoktur**.
   `kullanici_id`, `operator_id` gibi kimlik referansları yalnız kimlik
   değeri taşır; doğrulama uygulama katmanındaki query'lerle yapılır
   (`SOT-OPS-003` "Identity kimliği referansı").
4. Tenant Operations veritabanı bağlamı, sunucuda `DogrulanmisTenantBaglami`
   zinciriyle çözülen bağlantıdan üretilir (`TenantBaglantiCozucusu`,
   ADR-015). İstemci beyanı bağlantı seçimine hiçbir noktada girmez —
   `Bearer_SuresiDolmus` ve `IstemciTenantBeyani` negatif testleriyle
   sabittir (TBP-82).

## 3. Modül sınırı

- Bounded context: `backend/src/Moduller/TenantOperations/` — Domain,
  Uygulama, Sozlesmeler, Altyapi katmanları; kanonik katman yönü kök
  `AGENTS.md` §3 ve `MimariKuralMotoru` kurallarıyla aynıdır.
- Modüller arası kullanım yalnız `Sozlesmeler` üzerinden: Inventory
  `SOT-OPS-002`'yi lokasyon referansıyla; Pricing, Sales, Orders ve Inventory
  `SOT-OPS-004`'ü ürün kimliğiyle kullanır. Başka modülün Tenant DB
  tablosuna doğrudan yazma veya okuma erişimi yoktur.
- `DogrulanmisTenantBaglami` modüllerin aldığı tek tenant authority tipidir;
  Tenant Operations içinde de paralel bir tenant authority tipi
  tanımlanmaz (Identity sözleşmesi §2 madde 5'in Tenant Ops uzantısı).
- İnsan okunabilir belge numaralandırması (TBP-91) Tenant Operations'ın
  authoritative sözlüğüdür; belge numarası üretim kuralı modül dışında
  kopyalanmaz.

## 4. Erişim ve authorization kuralları

- Tenant Operations uçları `TenantOturumuPolitikasi` ister (P05/TBP-77):
  operatör belirteci tenant business yüzeyine `403 FORBIDDEN` ile
  reddedilir; `DogrulanmisTenantBaglami` üretemez.
- `SOT-OPS-003` kapsamındaki tenant kullanıcı referansı ve şube ataması:
  kullanıcı kimliği Identity `kullanici`'sine referanstır; aynı
  kullanıcının başka tenant'taki ataması bu kaydı etkilemez. Rol/şube
  scope modeli TBP-78/TBP-88'in konusudur ve bu sözleşmeyi daraltmadan
  genişletilemez.
- Cross-tenant veri erişimi, ortak tenant tablosu veya tenant bilgisini
  client'tan routing authority yapmak `BLOCKED` sonucudur
  (`INV-TEN-002`).

## 5. Kapsam dışı (defer kayıtları)

| Konu | Durum | Gerekçe |
|---|---|---|
| Tenant kullanıcı–şube atama modeli | TBP-88'de implemente edildi | `tup.kullanici_sube_atamasi`; `kullanici_id` FK'siz Identity referansı |
| Tenant kullanıcı rol ve şube/depo scope authorization | TBP-78 | Rol modeli ayrı contract; atama kaydı TBP-88'de hazır |
| Depo türü çeşitleri ve lokasyon şeması | TBP-87 | `SOT-OPS-002` implementasyonu |
| Ürün/tüp ürün kataloğu entity'leri | TBP-89'da implemente edildi | `tup.urun`; fiyat Pricing'e, stok Inventory'ye, tüp türü registry'si Cylinders'e ait |
| Operasyon ayarları yüzeyi | TBP-90'da implemente edildi | `tup.isletme_operasyon_ayarlari` — işletme başına tek kayıt; politika kümesi Figma 'Ayarlar / İşletme ve Operasyon' ekranının kapalı listesi; marka değişim eşleşme tablosu Cylinders'e ait |
| Belge numaralandırma kuralları | TBP-91'de implemente edildi | `tup.belge_numara_sayaci` + `BelgeNumaraUretici`; format `{ONEK}-{YYYY}-{NNNNNN}`, kapalı tür kümesi SAT/ORD/TAH/IA/DUZ; atomik `ON CONFLICT DO UPDATE ... RETURNING` artışı |
| Sınır negatif testleri | TBP-92'de tamamlandı | FK 23503 (sube/urun/ayar→isletme), ck 23514 (depo tür-şube ters yön, pasif<oluşturma, sayaç≤0) kanıtları `TenantOperationsVeritabaniTests`'te |
| Tenant business audit hedefi | Normatif karar bekliyor | `SOT-AUD-001` notu: hedef TBP-202'ye bağlı |
| Business event yayını (outbox) | Henüz tanımlı değil | ADR-008 offline outbox istemci tarafı; sunucu outbox ayrı karar |
| 18 pilot endpoint implementasyonu | P06 sonrası sıra | 2026-12-11 insan kararı; operatör authz modeli hazır |

## 6. Doğrulama

| Kural | Kanıt |
|---|---|
| Tenant başına ayrı DB, `tup` şeması | `TenantVeritabaniBootstrapper` + `TenantBaglantiPocTests` (120 tenant) |
| Master DB'de tenant business verisi yok | `Master-DB-Sema-Sozlesmesi.md` whitelist + `MasterVeritabaniEntegrasyonTests` |
| Server-side tenant çözümleme | `OturumTenantBaglamiCozucusu`, `TenantBaglantiCozucusu`, TBP-82 negatif testleri |
| Yetkilendirme ayrımı | `TenantOturumu`/`OperatorOturumu` politikaları, zarflı 403 (TBP-77, TBP-82) |
| Katman ve modül sınırı | `MimariKuralMotoru` kanonik kural seti |
| Contract | `contracts/openapi.json` + generated client'lar |

Bu sözleşmeye aykırı genişletme (ör. Tenant Operations tablosunu Master
DB'ye açmak, `kullanici_id`'ye fiziksel FK kurmak, başka modülün ops
tablosuna doğrudan yazması) `BLOCKED` sonucudur.
