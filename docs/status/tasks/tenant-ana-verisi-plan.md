# Tenant ana verisi: boş tenant'tan ilk satışa — iş paketi taslağı

> Durum: **TASLAK** (2026-12-25). Kararlar kullanıcıdan alındı (§3), paketler
> henüz onaylanmadı ve hiçbirine başlanmadı. İş seçimi `todo.md`'den yapılır;
> bu belge onun yerine geçmez.
> Kaynak: `../tupbayi-handoff.md`, "Tenant ana verisi olusturma akislari" QUESTION kaydı.

## 1. Hedef ve kabul ölçütü

Yeni açılan bir tenant'ta, veritabanına elle kayıt yazmadan ilk satış
tamamlanabilmeli. Zincirin kabul ölçütü şu Golden Scenario'dur. Beklenen
değerler defter kurallarından elle hesaplandı, koddan üretilmedi. Ölçüt HTTP
düzeyindedir (eksik ekranlar §7'de); ön koşulu, giriş yapabilen bir SaaS
operatörüdür (A1).

| Adım | Beklenen sonuç |
|---|---|
| Operatör tenant'ı ve ilk kullanıcıyı açar | Tenant DB migration'ları tamam; geçici parola bir kez görünür |
| Kullanıcı girer, parolasını değiştirir, ilk kurulumu yapar | 1 işletme, 1 şube, 1 kasa, 1 depo, 1 araç, 2 stok lokasyonu; kullanıcı Yönetici |
| Bir tüp türü tanımlar, araçta 10 dolu tüp sayar | Araç lokasyonu Dolu = 10; defterde +10 `SayimFarkDuzeltme` |
| Müşteri ekler | Müşterinin 1 aktif stok lokasyonu var |
| 1 tüpü 450,00 TL nakit satar, boş iade yok | Araç Dolu = 9, müşteri Dolu = 1, kasa +450,00, cari bakiye 0,00, belge no `SAT-<yıl>-000001` |
| Negatif: 10 dolu tüp varken 11 tüp satmayı dener | 422 `STOK_YETERSIZ`; araç Dolu = 10 kalır, kasa ve cari değişmez |

## 2. Bugünkü durum (2026-12-25, `main` 9bdcfa8, koddan okundu)

- `backend/src` içinde işletme, şube, depo, kasa, araç ve stok lokasyonu
  oluşturan çağrı yok. `KasaServisi.KasaTanimlaAsync` ile
  `StokLokasyon.{Depo,Arac,Musteri}IcinOlustur` yalnız testlerden çağrılıyor.
- Aynı boşluk `Kullanici`, `SaaSOperatoru`, `TupTuru`, `Urun` ve fiyat
  kayıtlarında da var. Satış için ilk üçü gerekli; ürün ve fiyat kaydı gerekli
  değil (POS birim fiyatı elle alır).
- **Provisioning (TBP-69/70) ana veri açmıyor.** `TenantVeritabaniBootstrapper`
  veritabanını ve boş `tup` şemasını kurar. Dört `/tenant-provisioning`
  operasyonu sözleşmede var, sunucuda bağlı değil. Bootstrapper'ı ve
  `TenantMigrationToplayici`'yı çalıştıran, tenant'lara migration işi açan kod
  da yok.
- **Kurulan veritabanına uygulama bağlanamaz.** Uygulama tenant'a kendi runtime
  rolü ve OpenBao'daki parolayla bağlanır. Bu rolü ve yetkilerini oluşturan,
  parolayı OpenBao'ya yazan kod yok; rol seçimi `tupbayi-review.md`'de "TBP-68+
  kararı" olarak açık kalmış.
- İşletme kaydı yokken `IsletmeIdAsync` kullanan uçlar ve müşteri ekleme
  `SingleAsync` yüzünden 500 döner.
- `stok_bakiye.miktar >= 0` kısıtı stoksuz araçtan satışı engeller. Stok sayımı
  servisi var, HTTP ucu yok. Sözleşmedeki `createStockCorrection` lokasyon
  taşımıyor ve `urunId` istiyor; açılış stoğu için kullanılamaz.
- Satış yalnız **araç** lokasyonundan çıkabilir (`AractanMusteriyeTeslim`). Bu
  yüzden araç, ilk satış için zorunlu ana veridir.
- `Kullanici` rol taşımıyor; `TenantOturumu` politikası her oturumu eşit sayar.
- Hiçbir istemcide müşteri ekleme veya kurulum ekranı yok.

## 3. Kararlar (kullanıcı, 2026-12-25)

| # | Konu | Karar | Gerekçe | Elenen seçenekler |
|---|---|---|---|---|
| K1 | Kapsam | Boş tenant'tan ilk satışa kadar zincirin tamamı | Yalnız beş kayıtla satış yine yapılamaz; ölçüt uçtan uca ölçülür | Yalnız beş kayıt |
| K2 | Yüzey | İlk kurulum tek işlemde, sonraki kayıtlar yönetim uçlarından | Unvan ve plaka sahibinden gelir, yarım kurulum kalmaz, operatör tenant verisine dokunmaz | Provisioning varsayılanı; yalnız yönetim uçları |
| K3 | Yetki | Önce TBP-78'den dar "Yönetici" rolü; ilk kurulumu yapan Yönetici olur | Uçlar baştan kapalı doğar | TBP-78'in tamamı; geçici olarak her oturum |
| K4 | Müşteri lokasyonu | Müşteriyle aynı transaction'da, Inventory sözleşmesiyle | Satış akışı aynı kalıbı kullanıyor; satılamayan müşteri oluşmaz | İlk satışta; olayla sonradan |
| K5 | Mevcut müşteriler | Tenant migration adımıyla tamamlanır | Tek seferlik, her tenant'ta aynı sonuç | Yapılmasın |
| K6 | A1 ilk SaaS operatörü | Bootstrap seed adımı: env'den ilk operatör eposta+parola, yalnız hiç operatör yoksa yazar | Üretimde kod var, tekrarlanabilir, elle SQL yok | Admin-web self-service; elle kayıt |
| K7 | A2 geçici parola geçerliliği | 24 saat; süresi dolarsa operatör yeni geçici parola üretir | Kriter 8 zaten yenilemeyi kapsıyor | 72 saat; ilk kullanıma kadar |
| K8 | A6 runtime rolü + OpenBao secret | Provisioning arka plan işi yazar; yönetim bağlantısı yalnız iş içinde kullanılır | Kriter 3 (artık kalmama) tek yerde sağlanır | Ayrı yetkili süreç |
| K6 | İlk kullanıcı | SaaS operatörü açar; geçici parola bir kez görünür, ilk girişte değişir | Mevcut giriş ve parola uçları yeter. Bedeli: operatör ilk girişe kadar parolayı bilir | Tek kullanımlık kurulum kodu |
| K7 | Başlangıç stoğu | Açılış sayımıyla (`SayimFarkDuzeltme`) | Servis hazır, gerçek miktar girilir, sahte alım kaydı oluşmaz | Tedarikçi kabulü + araç yükleme |
| K8 | Müşterisiz perakende satış | İleride desteklenecek, ayrı spec | Stok modeli kararı ister, ilk satışı engellemez | Hiç desteklenmesin; bu pakete dahil |
| K9 | Diğer kullanıcılar | Ayrı paket | Kullanıcı Master DB'de, rol tenant DB'de; iki veritabanına yazan ayrı tasarım gerekir | Bu taslağa dahil; operatör açsın |
| K10 | Zamanlama ve numara | Faz sırasına uyulur, mevcut TBP numaraları kullanılır | Gerçek pilot P17'de; mükerrer paket oluşmaz | Hepsini öne çek; hepsi P15'te; yeni numaralar |

## 4. Paketler ve bağımlılık sırası

```text
A  TBP-96 düzeltme  müşteri stok lokasyonu ───────────────────────────┐
B  TBP-78 dar dilim  Yönetici rolü ─────────┐                         │
C  TBP-187 ilk dilim provisioning + ilk     ├─> D  TBP-192 ─> E  TBP-193 ─> Golden
                     kullanıcı ─────────────┘   ilk kurulum   açılış stoğu    Scenario
```

| Paket | Faz | Ne zaman başlayabilir | Risk |
|---|---|---|---|
| A | P07 düzeltmesi | Kod şimdi (PR #155 merge oldu); migration adımı C'nin arka plan işiyle uygulanır | HIGH |
| B | P06'ya ertelenmiş P05 işi | Şimdi; ama ilk tüketicisi D (bkz. B notu) | HIGH |
| C | P14 | TBP-187 sırası gelince; A1, A2 ve A6 yanıtlanınca | CRITICAL, Human Gate |
| D | P15 | TBP-189 (P14-GATE) ve TBP-191 sonrası (TBP-177 onaylı); B ve C bitmiş, A5 ve A7 yanıtlanmış olmalı | HIGH |
| E | P15 | D sonrası; A5 ve A8 yanıtlanınca. Golden Scenario için A da bitmiş olmalı | HIGH |

Önerilen sıra: A → C → B → D → E. Paketler arasında geri faz bağımlılığı yok; tek
istisna A5'tir: karar öne alınmazsa P15'teki D ve E, P16'daki TBP-202'yi bekler ve
DAG politikası §4.3 bunu yasaklar.

A ve B, kapısı onaylanmış fazlara iş ekliyor. DAG politikası §5 bunun için ya
insan kararıyla change-request kaydı ya da kapının yeniden açılmasını ister. K10
bunu kapsamıyor; paket onayında kullanıcıya ayrıca sorulur.

### Paket A — TBP-96 düzeltme: müşteri stok lokasyonu

**Hedef:** Eklenen her müşteriye satış yapılabilsin.
**Kapsam:** Inventory `Sozlesmeler` içinde çağıranın bağlantı ve
transaction'ıyla çalışan "müşteri lokasyonu aç" komutu; `createCustomer`'ın bunu
aynı transaction'da çağırması; geriye dönük migration adımı; POS'un lokasyonu
ekran açıkken öğrenmesi.
**INV:** `INV-TEN-001`, `INV-TEN-004`, `INV-STK-001` (hareket yazılmaz, miktar
değişmez), `INV-STK-003`, `INV-AUD-004`. **SOT:** `SOT-CUS-001`, `SOT-INV-001`.

Kabul kriterleri:

1. Geçerli istekle müşteri eklenince 201 döner ve müşterinin tam bir aktif
   `Musteri` lokasyonu olur.
2. Lokasyon yazımı başarısız olursa müşteri de yazılmaz.
3. Aynı telefonla eşzamanlı iki istekten biri 201, diğeri 409
   `MUSTERI_TELEFON_TEKRAR` alır; bir müşteri ve bir lokasyon oluşur.
4. Önceki sürümde ve müşterisi olan bir tenant yükseltilince, aktif olup aktif
   lokasyonu bulunmayan her müşteriye bir lokasyon açılır. Pasif müşterilere ve
   mevcut lokasyonlara dokunulmaz; adımın SQL'i ikinci kez çalışınca kayıt sayısı
   değişmez.
5. **POS açıkken eklenen müşteri, ekran yeniden açılmadan satılabilir.**
6. A tenant'ında eklenen müşteri B tenant'ında kayıt oluşturmaz.
7. `createCustomer` istek ve yanıt şeması değişmez.

**Migration kısıtları:** Sürüm kimliği katalogdaki en yeni adımdan
(`20261231080000`) büyük olmalı; bugünün tarihi verilirse güncel tenant'lar
`TENANT_MIG_SURUM_GERI` ile reddeder. Kimlikler `uuidv7()` ile üretilir
(`ck_lokasyon_id_v7`).
**Yayın sırası:** Adım, eski uygulama örneklerinin tamamı kapandıktan sonra
çalışır; yoksa eski sürümün arada eklediği müşteriler lokasyonsuz kalır. Adım
şema değiştirmez. Üretimde uygulanması C'yi bekler (§2: migration işi açan yok).
**Geri alma:** Uygulama revert edilir; açılmış lokasyonlar zararsızdır, silinmez.
**Tasarım gerekli:** Hayır; yeni ekran veya görsel durum yok.

### Paket B — TBP-78 dar dilim: Yönetici rolü

**Hedef:** Yönetim uçları yalnız yetkili kullanıcıya açık doğsun.
**Kapsam:** Tenant DB'de Tenant Operations'ın sahibi olduğu rol kaydı, tek değer
(`Yonetici`), sunucu tarafı yetki kontrolü. Şube ve depo kapsamı ile rol atama
ucu kapsam dışı.
**INV:** `INV-TEN-002` (rol Master DB'ye yazılmaz), `INV-TEN-003`, `INV-TEN-004`,
`INV-AUD-004` (rol yazımının `INV-AUD-001` izi D'dedir). **SOT:** `SOT-OPS-003`
(rolün tenant tarafında durması Identity sözleşmesi §5'teki mevcut kayıttır),
`SOT-IDN-001` yalnız okunur.

Kabul kriterleri (yetki sözleşmesi üzerinden, gerçek PostgreSQL ile ölçülür;
Yönetici isteyen uç bu pakette yok, HTTP davranışı D'nin 5. kriterindedir):

1. Rol kaydı olan kullanıcı için sonuç "Yönetici", olmayan için "değil"dir.
2. Rol kaydı okunamazsa sonuç rettir; izin varsayılmaz.
3. A tenant'ındaki rol, B tenant'ında yetki vermez.
4. Aynı kullanıcıya aynı rol eşzamanlı iki kez yazılırsa tek aktif kayıt kalır.

**Not:** Paket şimdi başlayabilir; ama rolü ilk yazan ve ilk kullanan D'dir.
D'den önce yapılırsa kullanıcıya görünen bir etkisi olmaz, bu yüzden sırada D'nin
hemen önüne kondu. Fiyat onayındaki ertelenmiş rol doğrulaması bu pakete girmez:
bugünkü tenant'larda Yönetici olmadığından onaylı satışları durdururdu.
**Tasarım gerekli:** Hayır; yüzey yalnız sunucuda.

### Paket C — TBP-187 ilk dilim: provisioning uçları ve ilk kullanıcı

**Hedef:** Operatör, giriş yapılabilir ve şeması hazır bir tenant açabilsin.
**Kapsam:** Sözleşmedeki dört provisioning operasyonunun `OperatorOturumu`
politikasıyla bağlanması; bootstrap ve tenant migration'larını çalıştıran, mevcut
tenant'lara yeni sürüm işi de açan arka plan işi; en az yetkili runtime rolü,
`tup` şeması ve sonraki tablolar için yetkileri, parola üretimi ve OpenBao'ya
yazımı; ilk kullanıcıyı açan operatör ucu; masaüstünde parola değiştirme ekranı
(yoksa geçici parolalı kullanıcı istemcide ilerleyemez). Master DB'de iki migration gerekir:
Identity'de "parola değişimi zorunlu" alanı ve Audit'te yeni işlem türleriyle
operatör kimliği (tablo bugün yalnız `TENANT_SECRET_OKUMA_KARARI` kabul ediyor).
**Boyut:** Paket büyük. Başlarken iki dilime ayrılması önerilir: önce arka plan
işi, rol ve secret; sonra uçlar ve ilk kullanıcı.
**INV:** `INV-TEN-001`…`004`, `INV-AUD-001`, `INV-AUD-003`, `INV-AUD-004`,
`INV-AUD-005` (correlation arka plan işine taşınır), `INV-GOV-001`.
**SOT:** `SOT-TEN-001`, `SOT-PRV-001`, `SOT-IDN-001`, `SOT-AUD-001`.

Kabul kriterleri:

1. Operatör tenant açınca iş kuyruğa girer; arka plan işi veritabanını kurar ve
   güncel tenant migration'larını uygular.
2. Migration'lar bitmeden tenant "hazır" görünmez ve ilk kullanıcı açılamaz.
   Bugün iş, şema kurulur kurulmaz terminal `Tamamlandi` oluyor; hazır olma,
   provisioning işi ile hedef sürümün uygulanmış olmasından birlikte hesaplanır
   ve sözleşme etkisi paket başlarken yazılır.
3. İş yarıda kesilip yeniden çalışırsa ikinci veritabanı, yarım şema, sahipsiz rol
   veya secret kalmaz.
4. Uygulama yeni tenant'a kendi runtime rolüyle bağlanır; yönetim bağlantısı
   istek yolunda kullanılmaz ve runtime rolü başka tenant'ın veritabanına giremez.
5. Aynı `Idempotency-Key` ve aynı gövdeyle tenant açma aynı tenant'ı döndürür;
   farklı gövde `IDEMPOTENCY_CONFLICT` alır.
6. İlk kullanıcı açılınca geçici parola yalnız o yanıtta görünür; veritabanı, log,
   audit ve hata çıktısında düz parola bulunmaz.
7. Geçici parolayla giren kullanıcı, parolasını değiştirene kadar parola
   değiştirme ve çıkış dışındaki tenant uçlarından kararlı bir hata koduyla
   reddedilir.
8. Yanıt kaybolursa operatör yeni geçici parola üretebilir; eskisi geçersiz olur.
9. Tenant oturumu bu uçlarda 403 alır. Operatör oturumu tenant iş verisine
   erişemez.
10. Tenant açma, yeniden deneme, iptal, kullanıcı açma ve parola yenileme
   control-plane audit'e operatör kimliği ve correlation ile yazılır.

**Human Gate:** Gerekli (tenant izolasyonu ve kimlik doğrulama).
**Tasarım gerekli:** Uçlar için hayır, parola değiştirme ekranı için evet. Operatör
ekranı TBP-187'nin kendi tasarım kapsamındadır.

### Paket D — TBP-192: ilk kurulum ve yönetim uçları

**Hedef:** Bayi sahibi ana veriyi kendisi oluştursun.
**Kapsam:** (1) ilk kurulum komutu, (2) şube, kasa, depo ve araç için ekleme ve
listeleme uçları, (3) kurulum sihirbazı ekranı.
**INV:** `INV-TEN-001`…`004`, `INV-STK-003`, `INV-AUD-001`, `INV-AUD-004`.
**SOT:** `SOT-OPS-001`, `SOT-OPS-002`, `SOT-OPS-003`, `SOT-ACC-002`,
`SOT-FLT-001`, `SOT-INV-001`. Her kaydı sahibi olan modül kendi sözleşmesinden
yazar; hepsi aynı tenant DB'de olduğundan tek transaction yeterlidir.

Kabul kriterleri:

1. İlk kurulum tek transaction'da işletme, şube, kasa, depo, araç, depo ve araç
   lokasyonu ile çağıranın Yönetici rolünü yazar. Biri başarısız olursa hiçbiri
   yazılmaz.
2. Eşzamanlı iki kurulumdan yalnız biri başarılı olur (`ux_isletme_tek`); diğeri
   kararlı conflict alır.
3. Aynı `Idempotency-Key` ve aynı gövde ilk sonucu döndürür; farklı gövde
   `IDEMPOTENCY_CONFLICT` alır.
4. Kurulum yapılmamış tenant'ta diğer tenant uçları 500 yerine kararlı bir
   "kurulum gerekli" hatası döner.
5. Yönetim uçlarında Yönetici başarılı olur; Yönetici olmayan tenant oturumu ve
   operatör oturumu 403 `FORBIDDEN` alır, kayıt yazılmaz. İstemcinin gönderdiği
   rol beyanı sonucu değiştirmez.
6. Yeni depo ve araç, stok lokasyonuyla aynı transaction'da açılır.
7. Tekrarlı şube adı, aynı şubede tekrarlı kasa adı, aktif bir araçta kullanılan
   plaka ve geçersiz plaka veya kapasite kararlı hata döner; kısmi kayıt kalmaz.
8. Yeni kasa ve araç, POS'un mevcut listelerinde görünür.

**Tasarım gerekli:** Evet, sihirbaz için onaylı tasarım yok (A3). Tasarım
aracı artık Google Stitch — Figma'dan alım yapılmıyor (2026-12-30 kullanıcı
kararı). Uçlar tasarımı beklemeden yapılabilir.

### Paket E — TBP-193 ilk dilim: tüp türü ve açılış stoğu

**Hedef:** Araçta satılabilir dolu tüp olsun; zincir uçtan uca kanıtlansın.
**Kapsam:** Tüp türü ekleme ucu; mevcut stok sayımı akışını (kaydet, onaya
gönder, onayla, uygula) açan uçlar; Golden Scenario testi. Dosyadan toplu import
TBP-193'ün kalanıdır.
**INV:** `INV-STK-001`, `INV-STK-002`, `INV-STK-004`, `INV-STK-005`,
`INV-FIN-001`, `INV-FIN-003` ve `INV-FIN-004` (Golden Scenario satışı),
`INV-AUD-001`, `INV-AUD-004`.
**SOT:** `SOT-CYL-001`, `SOT-INV-002`, `SOT-INV-003`, `SOT-INV-004`; Golden Scenario
ayrıca `SOT-SAL-001`, `SOT-ACC-001`, `SOT-ACC-002` ve `SOT-CYL-003`'ü doğrular.

Kabul kriterleri:

1. Yönetici tüp türü ekler; tür POS'un `listTupTurleri` listesinde görünür.
2. Depo ve araç ayrı sayılır, Dolu ve Boş ayrı girilir. Uygulanan sayımın her
   farkı deftere bir `SayimFarkDuzeltme` hareketi yazar. Fark varken gerekçe
   zorunludur (bugünkü varsayılan politika).
3. Bakiye defterin toplamına eşittir; bakiyeye doğrudan yazan yol yoktur. İstemci
   yalnız saydığı miktarı gönderir, sistem miktarını sunucu okur (servis bunu
   bugün çağırandan alıyor).
4. Aynı sayım iki kez uygulanırsa ikinci stok etkisi oluşmaz.
5. Sayım kaydı, kimin onayladığını taşır (`StokSayim` bugün kullanıcı kimliği
   tutmuyor; migration gerekir).
6. §1'deki Golden Scenario, elle SQL kullanmadan yalnız HTTP uçlarıyla geçer.

**Tasarım gerekli:** Evet, sayım ekranı eklenirse. Uçlar tasarımı beklemez.

## 5. Yazarken yapılan tercihler (kullanıcı kararı değil, düzeltilebilir)

- İlk kurulumdaki depo `AnaDepo` türünde açılır; şubeye bağlı depo sonradan eklenir.
- Kurulum operasyon ayarı satırı yazmaz; satır yokken bugünkü kısıtlı
  varsayılanlar geçerlidir.
- Müşteri pasifleştirilince lokasyonu bugünkü gibi değişmez; müşteride kalan
  tüpün iadesi yazılabilir kalır.
- Açılış sayımını giren ve onaylayan aynı Yönetici olabilir; tek kullanıcılı
  tenant'ta başka yol yoktur.
- Yönetim uçları ilk sürümde yalnız ekler ve listeler (bkz. A4).

## 6. Açık sorular

| # | Soru | Neyi durdurur |
|---|---|---|
| A1 | İlk SaaS operatörünü kim, nasıl açar? Üretimde bunu yapan kod yok | C — **yanıtlandı (K6)** |
| A2 | Geçici parolanın geçerlilik süresi ne olmalı? | C — **yanıtlandı (K7: 24 saat)** |
| A3 | Kurulum sihirbazı hangi istemcide olacak, Stitch tasarımını kim onaylayacak? | D'nin ekranı |
| A4 | Stoklu depo, açık vardiyalı kasa veya görevdeki araç pasifleştirilebilir mi? | Yönetim uçlarında pasifleştirme |
| A5 | Tenant iş olaylarının audit hedefi TBP-202'yi (P16) bekliyor. D ve E öncesinde karar öne mi alınır, erteleme mi kabul edilir? | D ve E'nin `INV-AUD-001` kanıtı |
| A6 | Runtime rolünü ve OpenBao secret'ını kim yazar: uygulamanın arka plan işi mi, ayrı yetkili operatör süreci mi? Arka plan işi yönetim bağlantısını nereden alır? | C — **yanıtlandı (K8: arka plan işi)** |
| A7 | İşletme kaydı zaten olan tenant'ın ilk Yöneticisi nasıl atanır? Rolü yalnız ilk kurulum yazıyor ve bu tenant'ta kurulum reddedilir. Böyle bir tenant yoksa bu da kayda geçmeli | D |
| A8 | Sayım kaydedildikten sonra, uygulanmadan önce bakiye değişirse sayım reddedilir mi, yeniden mi hesaplanır? | E |

## 7. Kapsam dışı, backlog'a yazılacak işler (numara verilmedi)

- **Müşterisiz perakende satış** (K8): ortak "Perakende" müşterisi mi, tek uçlu
  çıkış hareketi mi kararı.
- **Diğer kullanıcılar ve rol atama** (K9): kasiyer ve kurye açma; Master DB ile
  tenant DB arasında yarım kalan işlemin yönetimi. Yönetici ayrımı ikinci
  kullanıcıyla anlam kazanır.
- **Eksik istemci ekranları:** müşteri ekleme, tüp türü ve sayım ekranı yok.
  Paketler bu işlemlerin yalnız uçlarını kapsar.
- **Günlük stok girişi:** tedarikçi kabulü ve araç yükleme için HTTP ucu yok.
  Açılış stoğu bitince araç, bu uçlar olmadan yalnız yeni bir sayımla dolar.

## 8. Başlamadan önce

Her paket, başlatılırken Definition of Ready'nin kalan alanlarıyla (state model,
failure, observability, test matrisi) tamamlanır. Bu belge o alanları doldurmuş
sayılmaz.
