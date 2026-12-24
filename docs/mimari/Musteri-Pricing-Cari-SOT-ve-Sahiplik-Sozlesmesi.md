# Müşteri, Pricing ve Cari Source of Truth ve Sahiplik Sözleşmesi

**Jira:** `TBP-95` (P07 epic `TBP-94`)
**Durum:** Önerildi — normatif kayıtlar ve altyapı kanıtları mevcut (bkz. §6);
modül implementasyonu TBP-96…103'e ait
**Normatif dayanaklar:** ADR-001, ADR-015, `INV-TEN-001`–`004`,
`INV-FIN-001`–`004`,
`../standartlar/TupBayiProje_Source_of_Truth_ve_Domain_Ownership.md`
(`SOT-CUS-001`–`002`, `SOT-PRI-001`, `SOT-ACC-001`),
`Tenant-Operasyon-SOT-ve-Sahiplik-Sozlesmesi.md`,
`Identity-SOT-ve-Tenant-Cozumleme-Sozlesmesi.md`,
`TupBayiProje_Global_Invariantlar.md`

Bu belge P07 kapsamındaki üç bounded context'in (Customers, Pricing,
Accounting cari çekirdeği) authoritative kapsamını, fiziksel sahiplik
sınırlarını ve birbirleriyle erişim kurallarını kapalı sözleşme olarak
tanımlar. `SOT-ACC-002` (kasa, vardiya, tahsilat, gider) bu sözleşmenin
konusu değildir ve ayrı faza aittir.

## 1. Source of truth kapsamı

| Kayıt | Sahip | Veri | Fiziksel kaynak | Tek yazma yetkisi | Diğer domainlerin erişimi |
|---|---|---|---|---|---|
| `SOT-CUS-001` | Customers | Bireysel/ticari müşteri, iletişim bilgisi ve müşteri durumu | Tenant DB | Customers | Customer query contract'ı ve müşteri kimliği |
| `SOT-CUS-002` | Customers | Müşteri adresleri ve teslimat notları | Tenant DB | Customers | Orders ve Delivery salt-okunur snapshot/query kullanır |
| `SOT-PRI-001` | Pricing | Fiyat geçmişi, aktif fiyat ve müşteri özel fiyatı | Tenant DB | Pricing | Fiyat çözümleme contract'ı; satışta çözümlenen fiyat snapshot'ı |
| `SOT-ACC-001` | Accounting | Cari ledger, kredi limiti, vade ve aging sonucu | Tenant DB | Accounting | Cari query ve posting/reversal command'ları |

Bu modüller dışında hiçbir modül bu kayıtları yazamaz; diğer domainler
yalnız `Sozlesmeler` katmanındaki query/command contract yüzeyi üzerinden
erişir. Projection, cache, rapor ve UI hiçbir zaman bu state'in
authoritative kaynağı değildir.

## 2. Fiziksel sahiplik sınırları

1. Tüm `SOT-CUS-*`, `SOT-PRI-*` ve `SOT-ACC-001` verisi **tenant başına
   ayrı fiziksel PostgreSQL veritabanında**, `tup` şemasında tutulur
   (ADR-001; P06'da kurulan migration kataloğu ve `tup` şema kararıyla
   aynı). Tenant business verisi Master DB'ye yazılamaz.
2. Migration DDL adımları `TenantMigrationAdimi` contract'ıyla kendi
   modüllerinden gelir ve `SqlTenantMigrationUygulayici` mevcut sürüm
   zincirine forward-only ve idempotent eklenir.
3. Modül sınırları Tenant Ops ile aynıdır: başka modülün tenant DB
   tablosuna doğrudan yazma/okuma yoktur; modüller arası kullanım yalnız
   `Sozlesmeler` üzerindendir. Tenant bağlamı `DogrulanmisTenantBaglami`
   zinciriyle çözülür (ADR-015); istemci beyanı bağlantı seçimine girmez.
4. Cross-tenant referans veya ortak tablo `BLOCKED` sonucudur
   (`INV-TEN-002`).

## 3. Bounded context ayrımı ve etkileşim kuralları

- **Customers** (`SOT-CUS-001/002`): müşteri kimliği, durumu ve adres
  kaydının sahibi. Sales, Orders ve Delivery müşteri kimliğini referanslar;
  adres/teslimat notu ancak salt-okunur snapshot veya query contract'ıyla
  kullanılır — kaynak kayıt değiştirilmeden snapshot geriye yazılmaz.
- **Pricing** (`SOT-PRI-001`): aktif fiyat, fiyat geçmişi ve müşteri özel
  fiyatının sahibi. Sales satış anında fiyatı Pricing'in çözümleme
  contract'ıyla çözer ve sonucu kendi aggregate'inde **snapshot** olarak
  saklar; snapshot sonradan Pricing'i değiştirmez. Fiyat çözümleme
  sırası (müşteri özel → aktif liste) bu modülün kuralıdır.
- **Accounting** (`SOT-ACC-001`): cari ledger ve borç/alacak sonucunun
  sahibi. Sales/tahsilat etkileri Accounting'in posting contract'ıyla
  ledger'a yazılır; başka modül cari bakiye set edemez (`INV-FIN-001` —
  bakiye tek başına otorite değildir).
- Tamamlanmış cari kayıtlar hard-delete/overwrite edilemez; düzeltme
  bağlı reversal/correction kaydıyla yapılır (`INV-FIN-002`). Finans
  etkileri tek transaction sınırında commit/rollback olur
  (`INV-FIN-003`); tekrarlanabilir posting idempotency anahtarı ister
  (`INV-FIN-004`).

## 4. Erişim ve authorization kuralları

- Üç modülün uçları `TenantOturumuPolitikasi` ister (P05/TBP-77):
  operatör belirteci `403 FORBIDDEN` ile reddedilir.
- Telefonla hızlı arama ve duplicate policy (TBP-98)
  `SOT-CUS-001`'in uzantısı olarak bağlandı: telefon domain'de kanonik
  rakam biçimine normalize edilir (10–15 rakam, biçimlendirme
  işaretleri atılır); arama ve duplicate karşılaştırması bu değerle
  yapılır. Duplicate kuralı: aynı işletmede iki **aktif** müşteri aynı
  telefonu taşıyamaz; pasifleştirilmiş kayıt numarayı serbest bırakır.
- Belge numaralandırması (ör. müşteri/cari belgeleri) Tenant
  Operations'ın authoritative sözlüğüdür (`BelgeNumaraUretici`,
  TBP-91); numara üretim kuralı bu modüllerde kopyalanmaz.

## 5. Kapsam dışı (defer kayıtları)

| Konu | Durum | Gerekçe |
|---|---|---|
| Müşteri domaini (bireysel/ticari) | TBP-96'da implemente edildi | `tup.musteri` + `Customers` modülü; `fk_musteri_isletme` yalnız DDL'de (modül sınırı gereği EF ilişkisi yok) |
| Çoklu adres ve teslimat notu | TBP-97'de implemente edildi | `tup.musteri_adresi`; müşteri başına tek aktif birincil (kısmi unique), bileşik FK `(isletme_id, musteri_id)` |
| Telefonla arama + duplicate policy | TBP-98'de implemente edildi | Kanonik telefon = yalnız rakam (10–15); `ux_musteri_isletme_telefon` kısmi unique — aynı işletmede iki aktif müşteri aynı telefonu taşıyamaz, pasif kayıt numarayı serbest bırakır |
| Fiyat geçmişi ve müşteri özel fiyat | TBP-99'da implemente edildi | `tup.urun_fiyat_kaydi` + `tup.musteri_ozel_fiyat_kaydi` (append-only, `tutar>0` numeric(19,4)); bileşik FK `urun`/`musteri` (TBP-99 `ux_urun_isletme_id`) |
| Cari ledger çekirdeği | TBP-100'de implemente edildi | `tup.cari_hareket` append-only defter (Borc/Alacak, `tutar>0`); bakiye türetilir; reversal `ters_kayit_id` bağlı; `ux_cari_idempotency` tekil anahtar (INV-FIN-001/002/004) |
| Kredi limiti, vade, aging | TBP-101'de implemente edildi | `tup.musteri_kredi_sarti` (müşteri başına tek satır; null limit = limitsiz, null vade = peşin); `cari_hareket.vade_tarihi` posting'de yazılır; `VadeAsimDilimi` kapalı kümesi (0/1-30/31-60/61-90/90+) ve `KrediDurumu` değerlendiricisi domain kuralı — aging/raporlama bunlardan türetilir |
| Müşteri/cari API + authorization | TBP-102'de implemente edildi | `/api/v1/musteriler` yüzeyi (arama/CRUD/pasifleştirme, adres, cari özet/hareket/ters-kayıt, kredi şartı) `TenantOturumuPolitikasi` altında; `Idempotency-Key` posting/ters-kayıtta zorunlu; optimistic `version` ile 409 CONCURRENCY_CONFLICT; duplicate telefon 409 MUSTERI_TELEFON_TEKRAR; kredi aşımı `KrediLimitAsimiYoneticiOnayiZorunlu` ile 409 KREDI_LIMIT_ASIMI |
| Vade raporunda mahsup | TBP-183'te implemente edildi (ürün kararı 2026-12-24) | Yalnız rapor hesabıdır, ledger'a eşleştirme yazılmaz. Satış/teslimat anında alınan ödeme önce kendi borcunu, kalan alacak en eski vadeli borcu kapatır; vadesiz borç sıraya kayıt günüyle girer ve ayrı kovada gösterilir. Terslenmiş kayıt tersiyle birlikte hesaptan çıkar. Açık borç toplamı = max(0, net bakiye). Gecikme günü UTC güne göre hesaplanır (`VadeTarihiHesapla` ve cari hareket listesiyle aynı). Belge kimliği `satis-cari:`, `satis-ters:` ve `tahsilat:` anahtar öneklerinden tanındığı için cari hareket uçları bu önekleri istemciden kabul etmez (400) |
| Bütünlük negatif testleri | TBP-103 | Ledger/snapshot kanıtları |
| `SOT-ACC-002` kasa/vardiya/tahsilat/gider | Sonraki faz | Ayrı epic |
| Müşterideki tüp/depozito ilişkisi | SOT-CYL-003 | Cylinders modülü (P08) |
| Tenant business audit hedefi | Normatif karar bekliyor | `SOT-AUD-001` notu: hedef TBP-202'ye bağlı |

## 6. Doğrulama

| Kural | Kanıt |
|---|---|
| Tenant başına ayrı DB, `tup` şeması | `TenantVeritabaniBootstrapper` + `TenantBaglantiPocTests` (120 tenant) |
| Migration zinciri | `SqlTenantMigrationUygulayici` + `TenantOperationsVeritabaniTests` (idempotent, forward-only) |
| Server-side tenant çözümleme | `OturumTenantBaglamiCozucusu`, `TenantBaglantiCozucusu`, TBP-82 negatif testleri |
| Yetkilendirme ayrımı | `TenantOturumu`/`OperatorOturumu` politikaları (TBP-77, TBP-82) |
| Katman ve modül sınırı | `MimariKuralMotoru` kanonik kural seti |
| Belge numarası sözlüğü | `BelgeNumaraUretici` + eşzamanlılık testi (TBP-91) |
