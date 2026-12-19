# Cylinder ve Inventory Source of Truth ve Sahiplik Sözleşmesi

**Jira:** `TBP-106` (P08 epic `TBP-105`)
**Durum:** Önerildi — normatif kayıtlar ve altyapı kanıtları mevcut (bkz. §6);
modül implementasyonu TBP-107…115'e ait
**Normatif dayanaklar:** ADR-001, ADR-004, ADR-005, ADR-015,
`INV-STK-001`–`005`, `INV-TEN-001`–`004`,
`../standartlar/TupBayiProje_Source_of_Truth_ve_Domain_Ownership.md`
(`SOT-CYL-001`–`003`, `SOT-INV-001`–`004`),
`Tenant-Operasyon-SOT-ve-Sahiplik-Sozlesmesi.md`,
`Musteri-Pricing-Cari-SOT-ve-Sahiplik-Sozlesmesi.md`,
`TupBayiProje_Global_Invariantlar.md`

Bu belge P08 kapsamındaki iki bounded context'in (Cylinders, Inventory)
authoritative kapsamını, fiziksel sahiplik sınırlarını ve birbirleriyle
erişim kurallarını kapalı sözleşme olarak tanımlar. Tüp hareketlerinin
authoritative kaynağı Inventory movement ledger'ıdır; Cylinders tüp türü,
movement sözlüğü, takas politikası ve müşteri-tüp ilişkisinin sahibidir.

## 1. Source of truth kapsamı

| Kayıt | Sahip | Veri | Fiziksel kaynak | Tek yazma yetkisi | Diğer domainlerin erişimi |
|---|---|---|---|---|---|
| `SOT-CYL-001` | Cylinders | Tüp türü ve canonical movement sözlüğü | Tenant DB | Cylinders | Inventory ve Sales tanımlı tüp/movement kimliklerini kullanır |
| `SOT-CYL-002` | Cylinders | Cross-brand `CylinderExchangePolicy` | Tenant DB | Cylinders | Sales policy evaluation contract'ı üzerinden kullanır |
| `SOT-CYL-003` | Cylinders | Müşterideki tüp ve depozito ilişkisinin domain kaydı | Tenant DB | Cylinders | Sales ve Delivery command/event contract'ları |
| `SOT-INV-001` | Inventory | Stok lokasyonu ve Vehicle Stock lokasyon kimliği | Tenant DB | Inventory | Fleet araç kimliğini referanslar; Fleet stok yazamaz |
| `SOT-INV-002` | Inventory | Fiziksel tüp movement ledger | Tenant DB | Inventory | Movement command'ları ve movement event'leri |
| `SOT-INV-003` | Inventory | Ledger'dan üretilen stok projection'ı | Tenant DB | Inventory | Inventory query contract'ı; projection yeniden üretilebilir |
| `SOT-INV-004` | Inventory | Stok sayımı, adjustment ve fark iş akışı | Tenant DB | Inventory | Approval contract'ı ve audit event'leri |

Bu modüller dışında hiçbir modül bu kayıtları yazamaz; diğer domainler
yalnız `Sozlesmeler` katmanındaki query/command contract yüzeyi üzerinden
erişir. Projection, cache, rapor ve UI hiçbir zaman bu state'in
authoritative kaynağı değildir.

## 2. Fiziksel sahiplik sınırları

1. Tüm `SOT-CYL-*` ve `SOT-INV-*` verisi **tenant başına ayrı fiziksel
   PostgreSQL veritabanında**, `tup` şemasında tutulur (ADR-001; P06/P07'de
   kurulan migration kataloğu ve `tup` şema kararıyla aynı). Tenant business
   verisi Master DB'ye yazılamaz.
2. Migration DDL adımları `TenantMigrationAdimi` contract'ıyla kendi
   modüllerinden gelir ve `SqlTenantMigrationUygulayici` mevcut sürüm
   zincirine forward-only ve idempotent eklenir.
3. Modül sınırları önceki fazlarla aynıdır: başka modülün tenant DB
   tablosuna doğrudan yazma/okuma yoktur; modüller arası kullanım yalnız
   `Sozlesmeler` üzerindendir. Tenant bağlamı `DogrulanmisTenantBaglami`
   zinciriyle çözülür (ADR-015); istemci beyanı bağlantı seçimine girmez.
4. Cross-tenant referans veya ortak tablo `BLOCKED` sonucudur
   (`INV-TEN-002`).

## 3. Bounded context ayrımı ve etkileşim kuralları

- **Cylinders** (`SOT-CYL-001/002/003`): tüp türü kataloğunun, fiziksel
  hareketi anlatan canonical movement türü sözlüğünün, marka-değişim
  politikasının ve müşteride duran tüp/depozito ilişkisinin sahibi.
  Inventory ledger'a ancak sözlükte tanımlı movement türüyle kayıt
  yazabilir; Sales takas kararını Cylinders'ın policy evaluation
  contract'ıyla alır — kural kopyalanmaz. Müşterideki tüp kaydı Customers
  müşteri kimliğini referanslar; Customers bu ilişkiyi yazmaz.
- **CYL-003 ↔ INV sınırı**: Cylinders'ın müşteri-tüp kaydı **ilişki ve
  depozito sorumluluğunu** tutar (hangi tüp türü hangi müşteriye
  emanet edildi, depozito tutarı/yükümlülüğü); fiziksel miktarın
  authoritative kaynağı yine Inventory movement ledger'ıdır — müşteri
  lokasyonundaki dolu/boş tüp sayısı ledger'dan türetilir. Cylinders
  paralel bir fiziksel bakiye tutmaz; iki kayıt arasındaki fark
  reconciliation konusudur, ikinci bir gerçek değildir.
- **Inventory** (`SOT-INV-001/002/003/004`): fiziksel lokasyon modelinin,
  movement ledger'ın, stok projection'ının ve sayım/fark iş akışının
  sahibi. Lokasyon türleri kapalı kümedir: **Depo** (tanımı Tenant
  Operations'ın `SOT-OPS-002` kaydı; Inventory yalnız depo kimliğini
  referanslar), **Araç** (araç kimliği Fleet'in sahipliği; Vehicle Stock
  bağımsız fiziksel lokasyondur — `INV-STK-003`), **Müşteri** (kimliği
  Customers'ın `SOT-CUS-001` kaydı). Fleet veya Delivery Vehicle Stock
  miktarını doğrudan değiştiremez.
- **Movement ledger otoritesi** (`INV-STK-001`, ADR-004): fiziksel stok
  değişikliğinin tek authoritative kaynağı ledger kaydıdır; bakiye doğrudan
  artırılamaz/azaltılamaz. Dolu (`FULL`) ve boş (`EMPTY`) stoklar ayrı
  durumlardır; biri diğerinin türevi değildir (`INV-STK-002`). Tamamlanmış
  movement hard-delete/overwrite edilemez; düzeltme bağlı
  reversal/correction hareketiyle yapılır (`INV-STK-004`).
- **Projection** (`SOT-INV-003`, ADR-005): stok bakiyesi ledger'dan
  üretilen, yeniden oluşturulabilir projection'dır; authoritative değildir
  ve movement olmadan değiştirilemez. Projection movement ile aynı
  transaction'da güncellenir veya ledger'dan deterministik rebuild edilir;
  projection hatası ledger'ı değiştiremez. Drift'in tespiti ve onarımı
  Inventory'nin sorumluluğundadır: Inventory, projection'ı ledger'dan
  yeniden hesaplayıp farkı raporlayan bir reconciliation işlemi sunar
  (owner contract); tetikleme sıklığı (zamanlanmış/istek üzerine)
  TBP-115'in implementasyon kararıdır. Drift sessizce düzeltilemez —
  reconciliation sonucu (drift var/yok, onarıldı) kayıt altına alınan
  görünür bir çıktı üretir ve düzeltme yalnızca rebuild ile yapılır.
- **Atomiklik** (`INV-STK-005`): bir iş işleminin stok üzerindeki bütün
  etkileri tek transaction sınırında commit/rollback olur. Duplicate
  movement, oversell ve eşzamanlı güncelleme yarışları veri katmanında
  engellenir (check-then-act yasak; unique claim/atomik işlem).
- **Cross-owner iş etkileri**: satış/teslimat gibi tek iş işleminin birden
  fazla sahip domain'e (ör. Sales state + Inventory movement + Accounting
  posting) dokunan etkileri `TupBayiProje_Source_of_Truth_ve_Domain_Ownership.md`
  §5'in atomik orchestration kuralına girer. Bu sözleşmenin bağlayıcı
  kuralı: bütün sahip yazıları tek commit sınırında olur (sahipler aynı
  tenant DB'yi paylaştığından tek transaction teknik olarak mevcuttur) ve
  görünür kısmi-commit state'i yasaktır. Sales fazı bunun yerine ertelenmiş
  (outbox/inbox) koreografi seçerse, ara durumların açık ve görünür
  state'ler, telafi kayıtlarının ve tamamlanma yolunun tanımlı olması
  gerekir — bu seçim Sales fazının kendi kararıdır, bu sözleşmeden
  türetilemez ve sözleşmeyi gevşetmeden yapılamaz.

## 4. Erişim ve authorization kuralları

- Modül uçları `TenantOturumuPolitikasi` ister (P05/TBP-77): operatör
  belirteci `403 FORBIDDEN` ile reddedilir.
- Canonical movement sözlüğü ve tüp türü kimlikleri Cylinders'ın
  authoritative kaydıdır; Inventory ve Sales yalnız tanımlı kimlikleri
  kullanır — yerel movement/tür string'i üretmek `BLOCKED` sonucudur.
- Sayım farkı ve adjustment akışı (`SOT-INV-004`) onay contract'ıyla
  bağlanır; `IsletmeOperasyonAyarlari`'nin sayım-gerekçe politikası
  (TBP-90) Tenant Operations'ın kuralı olarak uygulanır.
- Belge numaralandırması (ör. sayım tutanağı) Tenant Operations'ın
  authoritative sözlüğüdür (`BelgeNumaraUretici`, TBP-91); numara üretim
  kuralı bu modüllerde kopyalanmaz.

## 5. Kapsam dışı (defer kayıtları)

| Konu | Durum | Gerekçe |
|---|---|---|
| Tüp türleri ve canonical movement sözlüğü | TBP-107'de implemente edildi | `tup.tup_turu` (marka+kapasite+ad; işletme başına aktif tekil ad) + `HareketTuru` kapalı kümesi `Cylinders.Sozlesmeler`'de — Inventory türleri bu sözlükten tüketir |
| Stok lokasyon modeli | TBP-108'de implemente edildi | `tup.stok_lokasyon` — kapalı `LokasyonTuru` (Depo/Araç/Müşteri); her fiziksel hedefin tek aktif lokasyon kaydı kısmi unique ile zorlanır; depo/müşteri bileşik FK, araç Fleet kimliği (fiziksel FK sonraki faz) |
| Movement ledger → envanter projection | TBP-109'da implemente edildi | `tup.stok_hareket` append-only defter + `tup.stok_bakiye` projection (trigger ile aynı transaction); taraf başına `kaynak_durumu`/`hedef_durumu`; `SOT-INV-002/003`; rebuild yeteneği ADR-005 gereği |
| Stok sayımı, adjustment, fark iş akışı | TBP-110'da implemente edildi | `tup.stok_sayim` tutanağı + `tup.stok_sayim_kalemi` — kapalı `SayimDurumu` (Acik→OnayBekliyor→Onaylandi→Uygulandi|Iptal); farklar onay sonrası `SayimFarkDuzeltme` hareketleriyle ve tek transaction'da deftere yazılır; gerekçe zorunluluğu `IsletmeOperasyonAyarlari.SayimFarkiGerekceZorunlu` politikası servis parametresi olarak uygulanır; API ucu sonraki paket |
| Müşterideki tüp ve depozito takibi | TBP-111'de implemente edildi | `tup.musteri_tup_emaneti` — ilişki + depozito sorumluluğu (adet başına `depozito_birim_tutari`, 0=depozitosuz); kapalı `EmanetDurumu`, tek aktif dönem kısmi unique, Kapalı terminal+silinemez; fiziksel adet tutulmaz (Inventory ledger'ından türetilir) |
| Cross-brand CylinderExchangePolicy | TBP-112'de implemente edildi | `tup.tup_degisim_kabul` — marka kabul listesi (isletme+marka, aktif kabul tekil); evaluation kuralı: aynı tür implicit izin, çapraz markada iade markası aktif kabulde (harf duyarsız `lower(marka)` tekilliği) + kapasite eşit; `SOT-CYL-002`; policy evaluation contract'ı Sales'e sonraki pakette açılır |
| Tedarikçi dolu kabul / boş iade | TBP-113'te implemente edildi | `TedariktenDoluKabul`/`TedarikciyeBosIade` tek-taraflı türler; yön disiplini yazıcıda + `ck_hareket_tek_uclu`/`ck_hareket_tedarik_durum` DB savunması (fazladan taraf = gizli transfer yasak; kabul Dolu/iade Bos zorunlu); tedarikçi lokasyon değildir |
| Concurrency ve oversell koruması | TBP-114'te implemente edildi | Deterministik kilit sırası: iki-taraflı hareketlerde bakiye anahtarları lexicographic sırada işlenir — kutuplu transferde circular wait imkânsız (`StokKilitSirasiSurumu`; `stok_bakiye_dus`/`stok_bakiye_ekle` helper'ları, hedef UPDATE-first + race-safe INSERT..ON CONFLICT); eşzamanlı oversell/duplicate/ilk-çekim/lost-update kanıtları `StokEszamanlilikTests` |
| Ledger rebuild, duplicate, izolasyon testleri | TBP-115'te implemente edildi | `tup.stok_uyum` append-only calisma kaydi (her calisma iz birakir, drift sessizce duzeltilemez) + `tup.stok_bakiye_rebuild` deterministik rebuild (ayni ledger ayni projection — zaman ledger'daki son katki hareketinden); dogrudan-yazim guard'i flag degil deger denetimidir (derinlik 0'da yalniz ledger agregatiyla birebir tutarli yazim gecer, UPDATE'te anahtar kolonlar kilitli, DELETE yalniz net-0 kovada); `StokBakiyeUyumlastirici` bagimsiz ledger hesabiyla drift tespiti, `LOCK TABLE stok_hareket SHARE ROW EXCLUSIVE` ile dondurulmus ledger uzerinde tek tx kayit+onarim; tetikleme istek-uzerine (implementasyon karari) |
| Satış orchestration'ında stok etkisi | Sonraki faz | Sales fazı (atomik sahip-çağrı kuralı §3) |
| Exchange policy'nin Sales'e açılması | TBP-112 sonrası | Policy evaluation contract implementasyonu |
| Tenant business audit hedefi | Normatif karar bekliyor | `SOT-AUD-001` notu: hedef TBP-202'ye bağlı |

## 6. Doğrulama

| Kural | Kanıt |
|---|---|
| Tenant başına ayrı DB, `tup` şeması | `TenantVeritabaniBootstrapper` + `TenantBaglantiPocTests` |
| Migration zinciri | `SqlTenantMigrationUygulayici` + modül katalog testleri (idempotent, forward-only) |
| Server-side tenant çözümleme | `OturumTenantBaglamiCozucusu`, `TenantBaglantiCozucusu`, TBP-82 negatif testleri |
| Ledger otoritesi (`INV-STK-001/002/004`) | TBP-109/115: ledger dışı bakiye yazımı ve hard-delete reddi testleri |
| Lokasyon modeli (`INV-STK-003`) | TBP-108: kapalı lokasyon kümesi + Vehicle Stock bağımsızlığı testleri |
| Atomiklik (`INV-STK-005`) | TBP-114/115: eşzamanlı oversell, duplicate movement, rollback senaryoları |
| Projection determinizmi ve drift onarımı (ADR-005) | TBP-115: aynı ledger → aynı projection rebuild kanıtı; drift tespit/onarım senaryosu |
| Katman ve modül sınırı | `MimariKuralMotoru` kanonik kural seti |
