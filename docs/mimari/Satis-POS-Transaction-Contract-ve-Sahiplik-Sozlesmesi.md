# Satış ve POS Transaction Contract'ı ve Sahiplik Sözleşmesi

**Jira:** `TBP-118` (P09 epic `TBP-117`)
**Durum:** Önerildi — normatif kayıtlar mevcut; modül implementasyonu
TBP-119…127'ye ait
**Normatif dayanaklar:** ADR-001, ADR-004, ADR-005, ADR-015,
`INV-STK-001`–`005`, `INV-FIN-001`–`003`, `INV-TEN-001`–`004`,
`../standartlar/TupBayiProje_Source_of_Truth_ve_Domain_Ownership.md`
(`SOT-SAL-001`–`002`, `SOT-CYL-001`–`003`, `SOT-INV-001`–`004`,
`SOT-PRI-001`, `SOT-ACC-001`, `SOT-CUS-001`),
`Cylinder-Inventory-SOT-ve-Sahiplik-Sozlesmesi.md` (§3 atomik
sahip-çağrı kuralı), `Musteri-Pricing-Cari-SOT-ve-Sahiplik-Sozlesmesi.md`,
`TupBayiProje_Global_Invariantlar.md`
**Figma dayanağı (VERIFIED):** POS ana `4:2`, ödeme/tamamlama `7:609`,
yetersiz stok `8:169`, kredi limiti `8:211`

Bu belge P09 kapsamındaki Sales bounded context'inin authoritative
kapsamını, POS satış transaction'ının atomik orchestration modelini ve
diğer sahip domainlerle erişim kurallarını kapalı sözleşme olarak
tanımlar. Satış state'inin sahibi Sales'tir; stok etkisi Inventory'nin,
finansal etki Accounting'in, tüp/depozito ilişkisi Cylinders'ın
contract'ları üzerinden tek commit sınırında yazılır.

## 1. Source of truth kapsamı

| Kayıt | Sahip | Veri | Fiziksel kaynak | Tek yazma yetkisi | Diğer domainlerin erişimi |
|---|---|---|---|---|---|
| `SOT-SAL-001` | Sales | Sale aggregate, satış satırları, uygulanan fiyat snapshot'ı, ödeme satırları ve satış state | Tenant DB | Sales | Sale command/query/event contract'ları |
| `SOT-SAL-002` | Sales | Sale cancellation, reversal ve correction ilişkisi | Tenant DB | Sales | Accounting ve Inventory sahiplerine tanımlı reversal command'ları |

Sales'in satış içinde **sahip olmadığı** ve contract üzerinden tükettiği
kayıtlar:

| İhtiyaç | Sahip kayıt | Erişim |
|---|---|---|
| Stok etkisi (dolu teslim, boş alım) | `SOT-INV-002` ledger | `StokHareketYazici` — canonical `HareketTuru` |
| Cari/depozito finansal kayıt | `SOT-ACC-001` | Accounting posting contract'ı (advisory lock + tek tx) |
| Fiyat çözümleme | `SOT-PRI-001` | Pricing query contract'ı; sonuç satış satırına **snapshot** yazılır |
| Müşteri + kredi şartı | `SOT-CUS-001`, `SOT-ACC-001` | Müşteri kimliği referansı; kredi kararı Accounting'den |
| Takas/değişim uygunluğu | `SOT-CYL-002` | `tup_degisim_kabul` üzerinden policy evaluation contract'ı |
| Müşterideki tüp/depozito ilişkisi | `SOT-CYL-003` | `musteri_tup_emaneti` command contract'ı |
| Belge numarası (`SAT-YYYY-NNNNNN`) | Tenant Operations | `BelgeNumaraUretici` — `BelgeTuru.Satis` TBP-91'de eklendi; TBP-119'da tx-aware çekirdek + contract uyarlayıcısı geldi |
| Hareket türü sözlüğü | `SOT-CYL-001` | `HareketTuru` enum'u — yerel tür string'i `BLOCKED` |

## 2. Satış transaction modeli

### 2.1 Sale aggregate

- Satış: `satis` başlığı + `satis_kalemi` satırları (tüp türü referansı,
  adet, **uygulanan birim fiyat snapshot'ı**, depozito kalemi) +
  `satis_odeme` ödeme satırları + tüp değişim bilgisi.
- Fiyat snapshot'ı satış anında kopyalanır (`SOT-SAL-001`): sonradan
  Pricing kaydı değişse satışın tutarı değişmez. Snapshot'sız satır
  `BLOCKED`.
- Boş tüp iadesi ayrı kalemdir ve **parasal etkisi yoktur** (Figma
  `7:609`: "EMPTY iadesi otomatik parasal indirim değildir") — iade
  yalnız fiziksel hareket (`MusteridenBosAlim`) ve gerekiyorsa emanet
  kapanışı üretir.
- Depozito, müşteri emanet kaydıyla ilişkili ayrı satır/etkidir;
  `SOT-CYL-003` sorumluluğu Cylinders'ın contract'ı üzerinden işlenir.
  **TBP-122 kararları:**
  - Kalem `depozito_birim_tutari` snapshot'ı taşır; depozito etkisi
    `depozito_tutari = (miktar − bos_iade_miktari) × depozito_birim_tutari`
    olarak `genel_toplam`'a dahildir — iade edilen boş zaten depozito
    taşır, değişim net adet üzerinden ücretlendirilir.
  - `bos_iade_miktari ≤ miktar` kalem başına zorlanır: net negatif
    depozito **iadesi** demektir; iade/mahsup akışı defer'da olduğundan
    fail-closed reddedilir (domain + `ck_skalem_bos_sinir`).
  - Depozito > 0 taşıyan kalem müşteri bağlantısı gerektirir
    (`SATIS_DEPOZITO` + trigger); yükümlülük emanet takibine bağlanır.
  - Tamamlamada her müşterili kalem için `IMusteriEmanetSozlesmesi`
    aynı tx'te çağrılır: Aktif emanet yoksa açılır, varsa depozito
    birim tutarı **son anlaşmaya** güncellenir (idempotent upsert;
    serileştirme contract içindeki transaction-scoped advisory lock).

### 2.2 Kapalı durum kümesi

```
Taslak → Tamamlandi → (Iptal | Ters)
```

- `Taslak`: "Taslağa Kaydet" ile yazılabilen, stok/cari etkisi
  **üretmeyen** taslak. Taslak üzerinde orchestration çalışmaz.
- `Tamamlandi`: orchestration'ın tek commit'iyle yazılan terminal-öncesi
  durum; yalnızca `Iptal` (henüz teslim edilmemiş/aynı gün iptal akışı)
  veya `Ters` (reversal) ile devam eder.
- `Iptal`/`Ters`: terminal. Reversal ilişkisi `SOT-SAL-002` altında
  orijinal satışa bağlı ters kayıtla tutulur; satış hard-delete
  edilemez.
- Geçersiz geçiş kararlı hata kodu üretir; serbest string state yoktur.

### 2.3 Atomik orchestration (tek commit sınırı)

"Satışı Tamamla" tek iş işlemidir ve bütün sahip yazıları **aynı tenant
DB transaction'ında** commit/rollback olur (Cylinder-Inventory SOT §3
bağlayıcı kuralı — sahipler aynı tenant DB'yi paylaşır):

1. Sale aggregate `Tamamlandi` olarak yazılır (Sales).
2. Stok hareketleri `StokHareketYazici` üzerinden yazılır: dolu teslim
   `AractanMusteriyeTeslim` (araç→müşteri Dolu), boş iade varsa
   `MusteridenBosAlim` (müşteri→araç). Satış noktası lokasyonu
   contract parametresidir; POS araç/depo lokasyonunu çözümleyen kural
   TBP-119'da kararlaştı: çağıran lokasyon kimliklerini açık verir,
   servis çözümleme yapmaz (POS katmanı kuralı).
3. Cari/depozito posting'i Accounting contract'ıyla yazılır (cari
   satış + ödeme satırları; müşteri advisory lock kalıbı korunur).
4. Emanet/depozito ilişkisi Cylinders contract'ıyla işlenir.

Görünür kısmi-commit state'i yasaktır: adımlardan biri başarısızsa
(yetersiz stok `8:169`, kredi limiti `8:211`, unique-claim çakışması)
bütün transaction rollback olur ve UI'a kararlı hata kodu döner.
Ertelenmiş (outbox/inbox) koreografi bu sözleşmede **seçilmemiştir**;
ileride gerekirse ara state'ler ve telafi kayıtları tanımlanarak ayrı
karara bağlanır.

### 2.4 Ödeme modeli

- `OdemeTuru` kapalı kümesi bu sözleşmede kapanır: `Nakit`, `Kart`,
  `Banka`, `Cari`. TBP-120 bu türlerin akış detayını implemente eder;
  kümeye ekleme/çıkarma sözleşme değişikliği demektir.
- **Parçalı ödeme bir yöntem değil kompozisyondur**: satış birden çok
  `satis_odeme` satırı taşıyabilir (Figma `7:609`: Nakit+Kart+Cari
  satırları). Her satır tek `OdemeTuru` + pozitif tutar taşır.
- Tamamlama önkoşulu: `sum(odeme.tutar) = genel_toplam` (Kalan=0).
  Kalan ≠ 0 iken `Tamamlandi` geçişi kararlı hatayla reddedilir.
- **`Cari` satırı tahsilat değil borçlandırma etkisidir.** Accounting'e
  iki ayrı etki iletilir: satışın genel toplamı müşteriye **borç**
  kaydı olarak, `Nakit`/`Kart`/`Banka` ödeme satırları **tahsilat**
  etkisi olarak yazılır; `Cari` satırı ayrıca tahsilat üretmez — net
  cari bakiye etkisi tanım gereği `genel_toplam − tahsilatlar =
  cari_satır_tutarı`dır. Brüt borç + tahsilat ayrımı olmadan net
  yazımı, çift veya eksik finansal etki demektir (`INV-FIN-001`).
- `Cari` satırı müşteri kredi şartını tüketir: limit kontrolü
  Accounting tarafında, satışa ait posting ile aynı transaction'da
  yapılır (Figma `7:609` "Kredi limiti kontrol edildi"; ihlal `8:211`).

### 2.5 Tüp değişimi ve takas değerlendirmesi

- Boş iade ↔ dolu teslim eşleşmesi (Figma `7:609`: "1 EMPTY → 1 FULL •
  Depozito uygulanır") satışın değişim satırıdır. Aynı tüp türünde
  değişim implicit izinlidir.
- Çapraz marka/tür takasında izin `SOT-CYL-002` policy evaluation
  contract'ından alınır: iade markası işletmenin aktif kabul
  listesinde (harf-duyarsız) ve kapasiteler eşit olmalıdır. Sales kuralı
  kopyalamaz; değerlendirme sonucu (izin/ret + gerekçe) contract
  çıktısıdır.
- Değerlendirme **satış transaction'ı içinde** tek seferde yapılır ve
  karar fiyat snapshot'ı gibi satış satırına yazılır (marka, kapasite,
  izin sonucu). Eşzamanlı politika değişikliği için geçerli-karar
  kuralı: **doğru liste, evaluation sorgusunun gördüğü committed
  listedir** — değerlendirme ile satış commit'i arasında başka bir
  transaction politikayı değiştirirse satış yine de evaluation
  anındaki kararla geçerlidir; politika değişikliği geriye dönük
  değil ileriye dönük etkilidir ve satışın karar anı
  değerlendirmedir. Ek kilit gerekmez; yarış penceresi tanım
  gereği kapalıdır.
- Uygun olmayan takas satışın tamamlanmasını kararlı hatayla engeller.

### 2.6 Idempotency ve kanıt

- Satış tamamlama `Idempotency-Key` zorunludur (`x-idempotency-required`);
  anahtar intent'ten gelir, retry katmanı üretmez. Aynı anahtar + aynı
  payload tek mantıksal sonuç; aynı anahtar + farklı payload kararlı
  conflict (INV-FIN-001).
- Türetilen hareket anahtarları satış kimliğinden belirlenir:
  `satis:{id}:{sira}` (TBP-110'daki deterministik sıra-numarası
  kalıbı) — tekrar tamamlama aynı anahtarları üretir, `ux_hareket_anahtar`
  atomik claim'i duplicate yazımı veri katmanında reddeder.
- Belge numarası `SAT-YYYY-NNNNNN` biçimindedir ve yalnız
  `BelgeNumaraUretici`'nden gelir (Tenant Operations sözlüğü; `BelgeTuru`
  uzantısı TBP-119'da tx-aware çekirdekle tüketildi).
- Orchestration tek transaction'dır; savepoint'li kısmi deneme
  görünür state üretmez.

## 3. Reversal, iptal ve düzeltme (`SOT-SAL-002`)

- İptal: `Taslak → Iptal` (yalnız durum değişimi) veya
  `Tamamlandi → Iptal`; Tamamlandi iptalinde orchestration'ın tersi
  tek transaction'da yazılır — stok için bağlı ters hareketler
  (`ters_kayit_id`; stok reversal tekilliği `INV-STK-004` +
  `ux_hareket_ters_tek`), cari ve ödeme/kasa etkileri için Accounting
  reversal posting'i (`INV-FIN-002` + `ux_cari_ters_tek`).
- **TBP-125 kararları (reversal modeli):**
  - Ters stok hareketi `HareketTuru.TersKayit` satırıdır; kaynak ve
    hedef tarafları orijinal hareketin yer değiştirmiş halidir —
    bakiye tetikleyicisi kaynak−/hedef+ uyguladığından ters satır
    orijinal etkiyi geri alır. `IStokHareketSozlesmesi.
    TersHareketYazAsync` orijinali `(isletme_id, hareket_anahtari)`
    tekilinden bulur; yoksa `STOK_TERS`, orijinal zaten ters kayıtsa
    yine reddedilir (ters-in-tersi yasak).
  - Ters cari posting `ICariSatisPostingSozlesmesi.
    SatisTersPostingYazAsync` ile yazılır: orijinal
    `satis-cari:{satisId}:*` kayıtlarının her biri `TersKayitOlustur`
    ile Bore↔Alacak terslenir; anahtarlar `satis-ters:{satisId}:*`
    kalıbındadır. Orijinal borç kaydı yoksa `CARI_TERS` (fail-closed).
  - **Emanet için ayrı Cylinders yazımı gerekmez** (TBP-125 kararı):
    depozito yükümlülüğü `depozito_birim_tutari × ledger adedi`'nden
    türetilir — ters hareketler fiziksel sayımı geri aldığından
    yükümlülük kendiliğinden düzelir. Emanet kaydının depozito şartı
    "son anlaşma" olarak kalır; reversal'da geri alınmaz (geçmiş şart
    tutulmaz — kabul edilmiş sınır).
  - Reversal satışı `durum=Tamamlandi` olarak doğar, `ters_satis_id =
    orijinal.Id` taşır → `ux_satis_ters_tek` orijinal-id üzerinde tek
    reversal'ı zorlar. Orijinal satış `durum=Ters` olup reversal'a
    işaret eder (çift yönlü bağ). Reversal satırı `Taslak` iken
    `ters_satis_id` taşıyamaz (`ck_satis_zamanlar`) — işaret
    `Taslak→Tamamlandi` geçişinde yazılır.
  - Reversal kalemleri orijinalin birebir kopyasıdır (tutarlar,
    `liste_birim_fiyat`, depozito, `iade_tup_turu_id`, değişim karar
    snapshot'ı, indirim, onay). Yetki trigger'ı reversal'da da
    çalışır — orijinal onaysız indirim taşıyorsa ve politika
    sonradan açılmışsa reversal yalnız yeni `fiyat_onay_kullanici_id`
    ile tamamlanabilir.
- Ters (`Ters`): aynı gün sonrası/teslim sonrası düzeltme; yeni
  reversal satışı orijinal `satis` kaydına bağlanır, kendi
  `SAT-YYYY-NNNNNN` belge numarasını `BelgeNumaraUretici`'nden alır.
  Orijinal satışın tek aktif reversal'ı olur — tekillik DB'de
  `ux_satis_ters_tek` ile zorlanır; reversal idempotency anahtarı
  `satis-ters:{orijinalId}` olarak orijinal satıştan deterministik
  türetilir (tekrar çağrı aynı kaydı replay eder), ters stok hareket
  anahtarları `satis-ters:{orijinalId}:{sira}` (`:iade` suffix'li)
  kalıbındadır (`INV-FIN-004`).
- Ters satış da append-only'dir; orijinal satış overwrite edilmez.
- Correction (satır düzeltmesi) serbest düzenleme değildir: düzeltme
  ancak reversal + yeni satış ikilisiyle yapılır (`TersSatisOlusturAsync`
  + normal `TamamlaAsync` kompozisyonu) — kayıtların korunması
  `INV-STK-004`, finansal reversal `INV-FIN-002`, işlem bütünlüğü
  `INV-FIN-003`, duplicate/eşzamanlılık koruması
  `INV-STK-005`/`INV-FIN-004`.

## 4. Erişim ve authorization kuralları

- Satış uçları `TenantOturumuPolitikasi` ister (P05/TBP-77): operatör
  belirteci `403 FORBIDDEN`.
- **TBP-124 kararları (fiyat override/indirim/yetkilendirme):**
  - `genel_toplam = urun_ara_toplami − indirim_tutari + depozito_toplami`
    (Figma `7:609` Tutar Özeti); indirim satış başlığında skaler
    `indirim_tutari` + `indirim_gerekcesi` olarak tutulur ve yalnız ürün
    ara toplamını aşamaz — depozito indirilemez.
  - Fiyat override tespiti kalem `liste_birim_fiyat` snapshot'ıyla
    yapılır: çağıran referans fiyatı Pricing'den çözer (lokasyon
    çözümleme precedenti), `birim_fiyat <> liste_birim_fiyat` override
    sayılır; liste verilmediyse (null) override tespit edilemez — POS
    katmanının doğru referansı geçirmesi caller yükümlülüğüdür.
  - Yetki kuralı: `fiyat_degisikligi_yonetici_onayi_zorunlu` isletme
    ayarı (Tenant Operations) satış tx'i içinde okunur (değerlendirme
    anı committed değeri; satır yoksa fail-closed zorunlu sayılır).
    Ayar açıkken `indirim_tutari > 0` veya override'lı kalem varsa
    `fiyat_onay_kullanici_id` zorunludur; aksi halde
    `SATIS_FIYAT_YETKI` ile tam rollback. Kural servis katmanında ve
    `satis_kilit_engelle` trigger'ında (P0001) çift zorlanır;
    tamamlanmış satışta indirim/gerekçe/onay alanları dondurulur.
  - Onay, onaylayan yöneticinin kullanıcı kimliği snapshot'ıdır
    (Identity'ye FK'siz referans, SOT-OPS-003 kalıbı). Rol/yetki
    doğrulaması TBP-78 tenant rol modeline defer'dir — kayıt beyanı ve
    karar anını belgeler; yetki semantiği "onaylayan kimlik + ayar"
    bileşimidir.
  - `FarkliMarkaDegisimiIzinli` ana anahtarı TBP-124'te evaluation'a
    bağlandı: false iken çapraz-tür değişim kabul listesinden bağımsız
    reddedilir (aynı-tür implicit izin etkilenmez); ayar yoksa
    fail-closed kapalı sayılır.
- Tenant bağlamı `DogrulanmisTenantBaglami` zinciriyle çözülür
  (ADR-015); istemci beyanı bağlantı seçimine girmez.
- Sales, Inventory/Accounting/Cylinders/Pricing tablolarına doğrudan
  yazamaz; tüm etkiler sahiplerin command contract'ıyla yapılır.
  Modüller aynı tenant DB'yi paylaşır — tek transaction teknik
  olarak tek `NpgsqlTransaction` üzerinden sağlanır.

## 5. Kapsam dışı (defer kayıtları)

| Konu | Durum | Gerekçe |
|---|---|---|
| Sale aggregate + orchestration implementasyonu | TBP-119 done (PR #86) | `satis`/`satis_kalemi`/`satis_odeme` + tek-tx `SatisServisi` (Taslak/Tamamla, sahip contract çağrıları `DbConnection`+`DbTransaction` ile aynı tx'te) |
| Nakit/Kart/Banka/Cari/parçalı ödeme akışları | TBP-120 done (PR #87) | `ICariSatisPostingSozlesmesi`: brüt borc + tahsilat ayrımı, müşteri advisory lock + in-tx limit kontrolü; parçalı ödeme kompozisyon satırları `satis_odeme`'de — ayrı "Parçalı" türü yok |
| Standart dolu satış + boş dönüş akışı | TBP-121 done (PR #88) | `IStokHareketSozlesmesi.BosIadeYazAsync` → `MusteridenBosAlim` (müşteri Dolu → araç Bos), aynı tx'te; parasal etki yok, aynı tür implicit izin |
| Depozito ve customer-held cylinder entegrasyonu | TBP-122 done (PR #88+) | `IMusteriEmanetSozlesmesi` upsert + kalem depozito snapshot'ı + `genel_toplam` depozito dahil (§2.1 TBP-122 kararları) |
| Cross-brand policy POS entegrasyonu | TBP-123 done (PR #90) | `IDegisimPolitikasiSozlesmesi` evaluation satış tx'i içinde; karar snapshot'ı satıra (`iade_marka`, `iade_kapasite_kg`, `degisim_sonucu`); `IadeTupTuruId` ile çapraz-tür iade `MusteridenBosAlim`'i iade türünde yazar; ret → `SATIS_DEGISIM` tam rollback. Migration notu: karar zorunluluğu yalnız `Taslak→Tamamlandi` geçişindedir (İptal/Ters etkilenmez); migration-öncesi Taslak satışlar servis üzerinden tamamlanınca evaluation otomatik yeniden yapılır — eski kararsız iade satırının doğrudan tamamlanması fail-closed reddedilir |
| Fiyat override, indirim, yetkilendirme | TBP-124 done (PR #91) | `indirim_tutari`/`indirim_gerekcesi`/`fiyat_onay_kullanici_id` satış snapshot'ı + kalem `liste_birim_fiyat` override tespiti; `fiyat_degisikligi_yonetici_onayi_zorunlu` in-tx okunur, ihlalde `SATIS_FIYAT_YETKI` (servis + trigger P0001); `FarkliMarkaDegisimiIzinli` ana anahtarı evaluation'a bağlandı (§4 TBP-124 kararları) |
| Sale reversal/cancellation/correction akışları | TBP-125 done (PR #92) | `IptalEtAsync` + `TersSatisOlusturAsync` (FOR UPDATE orijinal + mirror reversal + aynı-tx ters etkiler); `IStokHareketSozlesmesi.TersHareketYazAsync` (swap'li `TersKayit`), `ICariSatisPostingSozlesmesi.SatisTersPostingYazAsync` (`satis-ters:{id}:*`); emanet reversal'da yazımsız — yükümlülük ledger'dan türemsel (§3 TBP-125 kararları) |
| Onaylı Figma'dan Desktop POS | TBP-126 | UI katmanı |
| POS Golden Scenario + atomicity/concurrency/idempotency | TBP-127 | Kanıt paketi |
| Araç/depo satış noktası lokasyon çözümleme | TBP-119'da kararlaştı | Çağıran `kaynakLokasyonId`/`hedefLokasyonId`'yi açık parametre verir; lokasyon çözümleme kuralı POS katmanının işi (servis contract'ta parametre olarak kalır) |
| `BelgeTuru` satış uzantısı | TBP-119'da kapatıldı | `BelgeTuru.Satis`+`SAT` prefix'i TBP-91'de vardı; TBP-119 tx-aware `BelgeNumaraUretici` çekirdeği + `IBelgeNumaraSozlesmesi` uyarlayıcısını ekledi |
| Kart provizyon/banka entegrasyonu | Kapsam dışı | `Kart`/`Banka` satırları kasa kaydıdır; provizyon ayrı faz |
| Depozito iade/mahsup akışı | Sonraki paket/faz | `SOT-CYL-003` kapanış semantiği ayrı karar |
| Offline satış kuyruğu | Kapsam dışı | `INV-OFF-*` ile ayrı fazda kararlaştırılır |

## 6. Doğrulama

- Bu sözleşmenin bağlayıcı kuralları: tek commit sınırı, fiyat
  snapshot'ı, kapalı `SaleDurumu`, ödeme satırı toplamı = genel toplam,
  boş iadenin parasal etkisizliği, policy evaluation'ın Sales dışında
  tutulması, reversal'ın bağlı ters kayıt modeli.
- Kanıt: TBP-119…127 implementasyon paketlerinde — state machine
  kısıtları, atomik rollback testleri (yetersiz stok/kredi
  limiti/duplicate), idempotency replay kanıtları ve Golden Scenario.
- Figma izlenebilirliği: `4:2` POS ana, `7:609` ödeme/tamamlama
  (yöntem çipleri, parçalı tutarlar, depozito satırı, belge no),
  `8:169` yetersiz stok, `8:211` kredi limiti.
