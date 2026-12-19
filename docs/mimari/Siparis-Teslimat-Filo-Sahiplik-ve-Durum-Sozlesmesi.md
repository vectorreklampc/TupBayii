# Siparis / Teslimat / Filo — Sahiplik ve Durum Sozlesmesi (TBP-130)

P10 dikey diliminin normatif belgesi. Orders (siparis + dispatch), Delivery
(teslimat + denemeler + basarisizlik) ve Fleet (arac kimligi + uygunluk)
modullerinin sahiplik sinirlari, kapali durum kumeleri, transaction sinirlari,
idempotency kurallari ve sonraki ticket'larin (TBP-131…139) dayanacagi
contract yuzeyleri burada tanimlanir. P09 Satis-POS sozlesmesiyle
(`docs/mimari/Satis-POS-Transaction-Contract-ve-Sahiplik-Sozlesmesi.md`) ayni
sablon ve ayni owner-call modeli gecerlidir.

Kanonik dayanak: `docs/standartlar/TupBayiProje_Source_of_Truth_ve_Domain_Ownership.md`
(SOT-ORD-001/002, SOT-DEL-001/002, SOT-FLT-001/002) +
`docs/standartlar/TupBayiProje_Global_Invariantlar.md` + HareketTuru kapali
kumesi (`backend/src/Moduller/Cylinders/Sozlesmeler/HareketTuru.cs`).

## 1. SOT kapsami — sahiplik ve contract yuzeyi

| SOT | Sahip | Tanimladigi gercek | Saglayan contract (P10'da acilacak) |
| --- | --- | --- | --- |
| SOT-ORD-001 | Orders | Siparis aggregate'i (baslik + kalemler), fiyat/lokasyon snapshot'i, `ORD-*` belge no, kapali durum kumesi | `ISiparisSozlesmesi` — Olustur (intent-key), IptalEt, DurumSorgula |
| SOT-ORD-002 | Orders | Dispatch kuyrugu ve atama istegi (`teslimat_gorev`) | `IDispatchSozlesmesi` — GorevOlustur, GorevAta (atomic claim), GorevIptal |
| SOT-DEL-001 | Delivery | Teslimat aggregate'i, teslimat denemeleri, teslim kaniti, basarisizlik nedenleri, cift-kayit reconcile | `ITeslimatSozlesmesi` — TeslimatiBaslat, YuklemeyiTamamla, YolaCik, TeslimEt, BasarisizBildir, DenemeTekrarla, TeslimatiKapat, IadeKapat |
| SOT-DEL-002 | Delivery | Kurye/teslimat akisinin reconciliation'i | ayni sozlesmenin DenemeTekrarla + IadeKapat adimlari |
| SOT-FLT-001 | Fleet | Arac kimligi, arac durumu, kapasite profili | `IFiloSozlesmesi` — AracKaydet, AracDurum, AktifAracListesi |
| SOT-FLT-002 | Fleet | Kurye + arac atama uygunluk sonucu | `IAracUygunlukSozlesmesi` — UygunlukSorgula(kuryeId, aracId, gerekliKapasite) |

Tuketiciler ve tuketim sekli (owner-call: cagiran tenant-DB baglanti + tx'i
acar, sahip contract'i o tx icinde cagirir; cross-DB tx yok — P09 ile ayni):

| Cagiran | Cagrilan | Amac |
| --- | --- | --- |
| Delivery | Orders `ISiparisSozlesmesi.DurumSorgula` | Teslimata baslamadan once siparisin gecerli durumda oldugunu dogrula |
| Delivery | Orders `TeslimSonucuBildir` (§2.4) | Teslimat sonucu Orders'a tanimli komutla bildirilir — Orders state'i Delivery tarafindan dogrudan yazilmaz |
| Delivery | Inventory `IStokHareketSozlesmesi` | `DepodanAraca` / `AractanDepoya` / `AractanMusteriyeTeslim` / `MusteridenBosAlim` hareketleri (SOT-INV-002: yalniz Inventory ledger yazar) |
| Delivery | Accounting tahsilat komutu | Teslimatta tahsilat (TBP-136) — ayni tenant-DB tx'i (§2.4) |
| Orders | Fleet `IAracUygunlukSozlesmesi` | Atama oncesi kurye+arac uygunlugu (SOT-FLT-002) |
| Orders | Inventory lokasyon cozumleme | `arac`/`musteri`/`depo` lokasyon id'lerini snapshot'e yazar (P09 ile ayni kural: cagiran lokasyonu acik verir) |
| Orders | Pricing `AktifFiyat` | Telefonla sipariste kalem fiyat snapshot'i (P09 kurali) |
| Customers | — | Orders/Delivery musteri+adres kaydina salt-okur snapshot alir (SOT-CUS-002) |

Yasaklar (P09 ile ayni, burada genisletilmis):

- Fleet/Delivery, `Vehicle Stock` lokasyonundaki stok kaydina dogrudan yazamaz;
  tek yol Inventory `IStokHareketSozlesmesi` (SOT-INV-001/002).
- Delivery, Orders'in siparis tablosuna veya durum alanina yazamaz; sonuc
  `TeslimSonucuBildir` komutuyla bildirilir.
- Orders, teslimatin fiziksel sonucunu kendi tablosunda tutamaz; teslimat
  gercegi yalniz Delivery aggregate'indedir (SOT-DEL-001).
- Hicbir modul `HareketTuru` disi yerel hareket turu uretemez.

## 2. Durum makineleri ve transaction sinirlari

### 2.1 Siparis (Orders, SOT-ORD-001)

Kapali durum kumesi:

```text
Olusturuldu -> Atandi -> Yolda -> TeslimEdildi
                              -> Basarisiz
Olusturuldu -> Iptal
Atandi      -> Iptal   (gorev iptali + arac/kurye serbest kalir)
```

- Telefonla hizli siparis (TBP-131) **taslak durumu tasimaz**: tek atomik
  cagri, kalemler + fiyat snapshot'i + lokasyon snapshot'i + `ORD-*` belge no
  ayni tx'te yazar; sonuc `Olusturuldu`.
- `Yolda`'ya gecis Delivery'nin `YolaCik` adimindan `TeslimSonucuBildir`
  komutuyla olur; siparis Yolda'dayken iptal edilemez — once teslimat
  basarisiz kapanir veya iade akisi isletilir.
- `Basarisiz`'a gecis yalniz teslimat terminal kapanisiyla olur
  (`TeslimSonucuBildir(Basarisiz)` — §2.3); tek basarisiz **deneme**
  siparisi Basarisiz yapmaz, siparis `Yolda`'da kalir ve teslimat yeni
  denemeyle ilerleyebilir.
- Terminal durumlar: `TeslimEdildi`, `Basarisiz`, `Iptal`.
  `Basarisiz`'den siparisi yeniden acma/aktive etme kurali bu fazda
  tanimlanmaz — TBP-137 kapsaminda ayri karar (§5); o karara kadar
  Basarisiz siparis icin tek yol yeni siparis kaydidir.
- Gecersiz gecis: `SATIS_DURUM` kalibinin siparis karsiligi kararli hata
  kodu (or. `SIPARIS_DURUM`) ve `currentState` doner; yan etki birakmaz.

### 2.2 Dispatch gorevi (Orders, SOT-ORD-002)

`teslimat_gorev` — siparis basina en fazla **bir aktif** gorev (unique partial
index). Durum kumesi:

```text
Bekliyor -> Atandi -> (Tamamlandi | Iptal | Basarisiz)
```

- `GorevAta(kuryeId, aracId)` atomic claim'dir: check-then-act yok; aktif
  gorev unique kisiti + kurye/arac uzerinde aktif gorev kisiti ayni anda
  korunur. Atama yarisi kaybedeni kararli `ATAMA_CAKISMA` kodu alir.
- Atama oncesi `IAracUygunlukSozlesmesi.UygunlukSorgula` sonucu `uygun=false`
  ise `FILO_UYGUNSUZ` ret kodu; uygunluk sonucu atama kaydina snapshot'lanir.
- Gorev `Atandi`'ya gecince siparis de `Atandi` olur — ayni tx.

### 2.3 Teslimat + denemeler (Delivery, SOT-DEL-001/002)

Teslimat aggregate'i bir siparise aittir; icinde `teslimat_denemesi`
koleksiyonu tutar. Teslimat durumu:

```text
Planlandi -> Yuklendi -> Yolda -> TeslimEdildi
                              -> Basarisiz   (TeslimatiKapat — is karariyla terminal kapanis)
```

Deneme durumu:

```text
Acik -> Yolda -> TeslimEdildi | Basarisiz | IptalEdildi
```

- Iki farkli kapanis birbirine karistirilmaz:
  - `BasarisizBildir(nedenKodu)` yalniz aktif **denemeyi** `Basarisiz`
    yapar (deneme icin terminal). Teslimat `Yolda`'da kalir — Orders'a
    sonuc bildirilmez, siparis `Yolda`'da kalir.
  - `TeslimatiKapat(Basarisiz)` teslimati terminal kapatir ve ayni tx'te
    `TeslimSonucuBildir(Basarisiz)` ile siparisi `Basarisiz`'e ceker.
    Basarisiz denemeden sonra "vazgec/tekrar denenmeyecek" is kararidir.
- Retry (TBP-137): basarisiz denemeyi yeniden acmak yerine ayni teslimat
  altinda **yeni deneme** acilir (SOT-DEL-002: cift/duplicate courier
  kayitlari tekil teslimat altinda reconcile edilir). `DenemeTekrarla`
  **yalniz teslimat `Yolda`'dayken** gecerlidir ve yeni deneme `Acik`
  acilarak `YolaCik`/`TeslimEt`/`BasarisizBildir` akisini bastan izler —
  boylece `Basarisiz` deneme terminal kalirken ayni teslimat basariyla
  tamamlanabilir. `TeslimatiKapat`'tan sonra (teslimat `Basarisiz` veya
  `TeslimEdildi`) `DenemeTekrarla` ve diger tum deneme adimlari kararli
  `TESLIMAT_DURUM` ret kodu + `currentState` ile reddedilir; terminal
  teslimatta retry yoktur, terminal siparis icin tek yol yeni siparistir
  (§2.1). Bir teslimatta ayni anda en fazla bir `Acik|Yolda` denemesi
  bulunur (unique partial index).
- Basarisizlik neden kodu kapali kumedir (or. `MUSTERI_YOK`, `ADRES_HATALI`,
  `ODEME_REDDI`, `DIGER`); serbest metin state degildir. `Basarisiz` duruma
  gecis neden kodu olmadan mumkun degildir.
- Teslim kaniti (proof of delivery) teslimat aggregate'ine aittir (SOT-DEL-001).

### 2.4 Teslimat tamamlama — tek-tx orchestration (TBP-135/136)

`TeslimEt` cagrisi Delivery uygulamasinda tenant-DB'de tek transaction acar
ve asagidaki adimlari **ayni tx** icinde siralar:

1. Siparisi `DurumSorgula` ile dogrula (`Yolda` beklenir).
2. Inventory'ye hareketleri yazdir (conn+tx, owner-call):
   her dolu kalem icin `AractanMusteriyeTeslim`; alinan her bos icin
   `MusteridenBosAlim`. Lokasyon id'leri teslimat/gorev snapshot'indan gelir.
3. Depozito/emanet doguran satirlar icin Cylinders `IEmanetSozlesmesi`
   (satis ile ayni kurallar).
4. Tahsilat varsa (TBP-136) Accounting'e tahsilat komutu (conn+tx);
   idempotency `tahsilat:{deliveryId}` turetilmis anahtar.
5. Teslimat + deneme durumunu `TeslimEdildi` yazar, teslim kanitini saklar.
6. Orders'a `TeslimSonucuBildir(deliveryId, TeslimEdildi, ...)` — ayni tx;
   siparis `TeslimEdildi` olur, gorev `Tamamlandi` olur.

Herhangi bir adim duserse tum tx rollback olur: kismi teslimat, kismi stok
veya kismi tahsilat kalamaz. `BasarisizBildir` tek tx'te yalniz deneme
durumunu + neden kodunu yazar (stok hareketi uretmez, sonuc bildirmez).
`TeslimatiKapat(Basarisiz)` tek tx'te teslimat durumu +
`TeslimSonucuBildir(Basarisiz)` yazar; fiziksel ters hareket ancak
iade/arac-iade akisinda yazilir.

### 2.5 Arac yukleme/bosaltma ve iade-kapanis (TBP-133/138)

- `Yukle` adimi: gorev icin depodan araca fiziksel yukleme — tek tx: gorev
  `Atandi`'da kalir, teslimat `Yuklendi` olur, her kalem icin
  `DepodanAraca` hareketi + `arac` lokasyonu yeterli stok dogrulamasi.
- `IadeKapat` (TBP-138): arac-turu donus/sayim kapanisi — tek tx:
  `AractanDepoya` hareketleri + gorev/teslimat kapanis kaydi.
  Reconciliation farki varsa `SayimFarkDuzeltme` (SOT-INV-004) ile ayri
  giderilir; teslimat kaydina degil Inventory ledger'ina yazilir.
- Fleet, `arac` lokasyonundaki stok gercegini Inventory projection'indan
  salt-okur alir; kendi tablosunda stok sayimi tutmaz.

## 3. Reversal / iade

- Fiziksel reversal tek kuraldir: mevcut hareketin bagli `TersKayit` kaydi
  (INV-STK-004) — stok hareketi update/delete edilmez.
- Siparis iptali `Yolda`'dan once serbest; `Iptal` tek tx'te gorev
  `Iptal`'e cekilir ve (varsa) acik teslimat denemesi `IptalEdildi` olur.
- `TeslimEdildi`'den sonra duzeltme ancak yeni business kaydiyla (iade
  belgesi `IA-*`, mahsup, sayim farki) — teslimat aggregate'i geri acilmaz.

## 4. Yetkilendirme ve idempotency

- Tum uclar `TenantOturumuPolitikasi` (P09 kalibi). Rol kararlari ilgili
  ticket'ta; sozlesme en az dispatch/atama icin operasyon rol gerektirdigini
  kaydeder.
- Idempotency anahtarlari:
  - `SiparisOlustur`: intent'ten gelen client anahtar (P09 kurali — retry
    katmani yeni key uretmez). Ayni key + farkli payload = conflict.
  - `GorevAta`: turetilmis `atama:{teslimatGorevId}` — dogal anahtar
    tek mantiksal sonuc uretir.
  - `Yukle`/`TeslimEt`/`Basarisiz`/`DenemeTekrarla`/`IadeKapat`: turetilmis
    `{adim}:{teslimatId|denemeId}` — replay ayni aggregate'i ikinci kez
    etkilemez; durum bariyeri (`Yolda` beklerken `TeslimEdildi` gorur) replay
    olarak okunur, ikinci yazim no-op degil kararli replay sonucudur.
  - HTTP yuzeyinde kritik tekrar edilebilir yazmalar `Idempotency-Key`
    tasir (CLAUDE.md §10; P09 pilot-matris kurali aynen gecerli).
- Concurrency: aktif gorev/atama/deneme unique kisitlar + Inventory
  `FOR UPDATE` lokasyon kilitleri (satis kaniti TBP-127'de); silent
  last-write-wins yasaktir.

## 5. Ertelenenler / kapsam disi (bu fazi kapatmadan once karar gerektirmez)

| Konu | Neden defer | Ilgili ticket |
| --- | --- | --- |
| Dispatch/kurye Figma UI node'lari | R0.1 pilot kapsaminda siparis/dispatch/kurye ekrani yok; "filo/kurye" UI R0.3'e ertelenmis. UI implementasyon kapisi ilgili ticket'ta node dogrulamasiyla acilir | TBP-134, TBP-139 |
| Rota optimizasyonu / siralama | Business kural degil; gorev kuyrugu FIFO+oncelik yeterli | TBP-132 ici detay |
| GPS/canli konum takibi | Kapsam disi altyapi | — |
| Offline kurye komut zarfi | `SOT-SYN-001`/`INV-OFF` fazina ait | — |
| e-Fatura entegrasyonu | R1.0 | — |
| Teslimat belge no'su | Teslimat `ORD-*` siparis belgesine referans verir; ayri `TES-*` prefixi uretilmez (BelgeTuru'nde karsiligi yok — ihtiyac dogarsa BelgeTuru genisletme ayrı karar) | — |
| Kurye komisyon/prim muhasebesi | Teslimat tahsilati musteri borcudur; kurye primi ayri paket | — |
| `Basarisiz` siparisin yeniden acilmasi | Siparis `Basarisiz` terminal; yeniden teslimat icin yeni siparis. Siparis seviyesinde reaktivasyon is kurali TBP-137'de ayri karar | TBP-137 |
| Depozito iade/mahsup kapanis akisi | SOT-CYL-003 P09 defer'i — teslimatta alinan boslerin mahsup akisi ayni karara bagli | TBP-131+ |

## 6. Dogrulama — P10 ticket ↔ sozlesme maddesi

| Ticket | Sozlesme maddesi | Kanit beklentisi |
| --- | --- | --- |
| TBP-131 hizli siparis | §1 `ISiparisSozlesmesi`, §2.1, §4 | Olustur tek-tx; fiyat/lokasyon snapshot; `ORD-*`; intent-key replay/conflict testleri |
| TBP-132 dispatch/atama | §2.2, §4 | Aktif-gorev unique claim; atama yarisi testi; `FILO_UYGUNSUZ` ret |
| TBP-133 arac yukleme/bosaltma | §2.5 | `DepodanAraca`/`AractanDepoya` tek-tx + yeterli stok; rollback testi |
| TBP-134 kurye mobil | §5 UI defer'i | UI kapisi node dogrulamasina bagli |
| TBP-135 teslimat tamamlama | §2.4 adim 1-3,5-6 | Tek-tx teslimat: hareketler + durumlar + `TeslimSonucuBildir`; dusme durumunda sifir kismi etki |
| TBP-136 teslimat tahsilat | §2.4 adim 4 | `tahsilat:{deliveryId}` idempotency; cari posting kaniti |
| TBP-137 basarisizlik/retry/iptal | §2.1, §2.3 | Neden kodu kapali kume; yeni-deneme retry; tek aktif deneme; iptal agaci |
| TBP-138 arac iade/reconciliation | §2.5 `IadeKapat` | `AractanDepoya` + farkta `SayimFarkDuzeltme`; iade kapanis idempotency |
| TBP-139 test paketi | §4 + TBP-127 GS formati | Delivery GS belgesi: duplicate, atama yarisi, vehicle-stock concurrency oraclari |
| TBP-140 P10-GATE | butun | §5 kriterleri |

## 7. Onay ve durum

- Olusturan: TBP-130 (P10 contract faz baslangici).
- Durum: `Taslak` — PR incelemesi + review.md kaydi ile `Kabul` olur.
- Uygulama kurali: sonraki P10 ticket'lari bu sozlesmeyle celisemez; celiski
  varsa implementasyon durur ve `SPEC_REQUIRED`/`BLOCKED` olarak raporlanir.
