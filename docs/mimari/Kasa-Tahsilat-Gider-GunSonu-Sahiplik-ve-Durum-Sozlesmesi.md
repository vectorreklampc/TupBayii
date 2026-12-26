# Kasa / Tahsilat / Gider / Gun Sonu — Sahiplik ve Durum Sozlesmesi (TBP-142)

P11 dikey diliminin normatif belgesi. Accounting modulunun `SOT-ACC-002`
kapsamini (kasa, vardiya, tahsilat, gider ve gun sonu ledger'i) rafine eder;
kapali durum kumeleri, transaction sinirlari, idempotency kurallari ve
sonraki ticket'larin (TBP-143…151) dayanacagi contract yuzeyleri burada
tanimlanir. P10 sozlesmesiyle
(`docs/mimari/Siparis-Teslimat-Filo-Sahiplik-ve-Durum-Sozlesmesi.md`) ve
P09 Satis-POS sozlesmesiyle ayni sablon ve ayni owner-call modeli gecerlidir.

Kanonik dayanak: `docs/standartlar/TupBayiProje_Source_of_Truth_ve_Domain_Ownership.md`
(SOT-ACC-001/002) + `docs/standartlar/TupBayiProje_Global_Invariantlar.md`
(`INV-FIN-001`–`004`) + `Musteri-Pricing-Cari-SOT-ve-Sahiplik-Sozlesmesi.md`
(SOT-ACC-001 cari cekirdek, TBP-100…103) + `Satis-POS-Transaction-Contract-
ve-Sahiplik-Sozlesmesi.md` (OdemeTuru kapali kumesi, brut borc + tahsilat
ayrimi) + R0-1 pilot matrisi kasa satirlari (Figma `31:166`, `61:35`,
`221:90`, `221:125`, `221:153`, `221:179`).

## 1. SOT kapsami — sahiplik ve contract yuzeyi

`SOT-ACC-002` tek sahiplik kimligi altinda bes ayri gercegi kapsar; her biri
P11'de kendi aggregate/ledger yuzeyiyle acilir:

| Alt gercek | Sahip | Tanimladigi gercek | Saglayan contract (P11'de acilacak) |
| --- | --- | --- | --- |
| Kasa + vardiya | Accounting | `kasa` tanimi (sube/isletmeye bagli kasa kimligi) ve `vardiya` acilis-kapanis oturumu | `IKasaSozlesmesi` — KasaTanimla, KasaAcis (vardiya ac), VardiyaKapat, AktifVardiya |
| Kasa hareket ledger'i | Accounting | `kasa_hareket` append-only defter — acilis devri, tahsilat girisleri, gider cikislari, sayim farki ve duzeltme satirlari | `IKasaHareketSozlesmesi` — HareketYaz (conn+tx owner-call), TersKayitYaz, HareketListele |
| Musteri tahsilati | Accounting | `tahsilat` kaydi + `TAH-*` makbuz no; cari `Alacak` etkisi ve kasa giris etkisi ayni logical operation'a bagli | `IMusteriTahsilatSozlesmesi` — TahsilatYaz (intent-key), TahsilatTersYaz |
| Operasyonel gider | Accounting | `gider` kaydi + kasa cikis hareketi; yetki/onay baglantisi | `IGiderSozlesmesi` — GiderYaz (intent-key), GiderTersYaz |
| Gun sonu kapanisi | Accounting | `gun_sonu` kapanis kaydi — beklenen kasa, gercek sayim, fark, onay ve gun kilidi | `IGunSonuSozlesmesi` — SayimYaz, FarkOnayla, GunKapat, BeklenenKasa |

Cari ledger (`SOT-ACC-001`) P08'de kapatildi ve bu sozlesmenin kapsami
disindadir; buradaki her cari etki mevcut `CariHareket` append-only
defterine mevcut kalip ile yazilir.

Tuketiciler ve tuketim sekli (owner-call: cagiran tenant-DB baglanti + tx'i
acar, sahip contract'i o tx icinde cagirir; cross-DB tx yok):

| Cagiran | Cagrilan | Amac |
| --- | --- | --- |
| API/sunum (kasa ekranlari) | `IKasaSozlesmesi`, `IGunSonuSozlesmesi` | Kasa acilis, gunluk ozet, gun sonu sayim/fark/onay akisi |
| API/sunum (tahsilat/gider) | `IMusteriTahsilatSozlesmesi`, `IGiderSozlesmesi` | Musteri makbuzu ve operasyonel gider girisi |
| Sales | `IKasaHareketSozlesmesi` | `satis_odeme` `Nakit`/`Kart`/`Banka` satirlarinin kasa etkisi — satis tamamlama tx'i icinde (§2.5) |
| Accounting (kendi icinde) | `CariHareket` posting kalibi | Tahsilat/gider kaydinin cari etkisi ayni tx'te |
| Tenant Operations | `IBelgeNumaraSozlesmesi` | `TAH-*` tahsilat makbuzu numarasi (BelgeTuru.Tahsilat) |
| Tenant Operations | `IsletmeOperasyonAyarlari` | Fark onay zorunlulugu/yetki politikasi — satir yoksa fail-closed (P09/P10 kalibi) |

Yasaklar:

- Accounting disinda hicbir modul `kasa_hareket`, `gider`, `tahsilat`,
  `gun_sonu` veya `vardiya` tablosuna yazamaz (SOT sozlesmesi §132:
  "Accounting disinda cari, kasa, tahsilat veya gun sonu ledger kaydi
  uretmek" BLOCKED).
- Kasa bakiyesi ledger disinda set edilemez; beklenen kasa ledger'dan
  turetilir (INV-FIN-001).
- Tamamlanmis kasa/tahsilat/gider/gun-sonu kaydi update/delete edilemez;
  duzeltme bagli ters kayitla yapilir (INV-FIN-002).
- Baska modulun finansal etkisi (satis odemesi, teslimat tahsilati) kasa
  ledger'ina dogrudan degil sahip contract cagrisiyla yansir.

## 2. Durum makineleri ve transaction sinirlari

### 2.1 Kasa ve vardiya (TBP-143)

`kasa` — sube bazli kasa kimligi (`kasa`, `isletme_id`, `sube_id` referansi,
ad, durum). Durum kumesi:

```text
Aktif -> Pasif        (Pasif kasaya yeni vardiya/hareket yazilmaz)
```

`vardiya` — kasa uzerinde acilis-kapanis oturumu (`vardiya`, `kasa_id`,
`acilis_zamani`, `acilis_devir_tutari`, `acan_kullanici`, `kapanis_zamani`,
`kapatan_kullanici`). Durum kumesi:

```text
Acik -> Kapali
```

- Bir kasada ayni anda en fazla **bir acik vardiya** bulunur (unique partial
  index); `KasaAcis` concurrent cagrisi kaybedene kararli `VARDIYA_ACIK`
  kodu dondurur — check-then-act degil unique claim.
- `acilis_devir_tutari` kasa acilisinda sayilan/girilen nakit devirdir;
  kasa hareket defterine `AcilisDevir` turuyle ilk satir olarak ayni tx'te
  yazilir. Devir >= 0; negatif devir reddedilir.
- Kasa hareketi bir vardiyaya aittir (`vardiya_id` referansi). Acik vardiya
  olmayan kasaya kasa-hareketi yazimi `VARDIYA_YOK` ret koduyla reddedilir.
  Bu kuralin tek tanimli istisnasi §2.5'teki satis-odeme kopusudur; onun
  disinda "vardiyasiz kasa etkisi" uretilemez.
- Vardiya acildigi `is_gunu`'ne aittir; acik vardiya gece yarisini asarsa
  gun degistirmez — vardiyanin hareketleri acilis gunune yazilir.
- Ayni gunde onceki vardiya `Kapali`'ysa yeni vardiya acilabilir (birden
  fazla vardiya/gun serbest); engelleyici olan tek sey acik vardiya claim'i
  ve kapali gun kilididir.
- `VardiyaKapat` tek tx'te vardiyayi `Kapali` yapar ve vardiya kapanis
  ozetini (defter turetimli beklenen tutar) kayda yazar; tekrar cagirisi
  replay sonucudur. Vardiya kapanisi gun sonu kapanisindan bagimsiz
  yapilabilir; gun sonu kapanisi acik vardiyalari ayni gun icin kapatir
  (§2.6).

### 2.2 Kasa hareket ledger'i (TBP-143/146)

`kasa_hareket` — append-only defter (cari_hareket kalibi). Kolonlar:
`isletme_id`, `kasa_id`, `vardiya_id`, `yon` (`Giris`/`Cikis` kapali
kumesi), `tutar` (>0, numeric(19,4)), `kasa_hareket_turu` (kapali kume,
varchar), `odeme_turu` (varchar, nullable — asagida), `belge_no`,
`aciklama`, `idempotency_anahtari` (tenant icinde tekil, partial
unique), `ters_kayit_id`, `kayit_zamani`.

`odeme_turu` — odeme-tasiyan turlerde (`SatisTahsilat`,
`MusteriTahsilat` ve bunlarin `TersKayit` satirlari) kapali kume
`Nakit`/`Kart`/`Banka`; diger turlerde NULL'dir. Beklenen **fiziksel
kasa** yalniz nakit-etkili satirlari sayar: `odeme_turu IS NULL OR
odeme_turu = 'Nakit'`. `Kart`/`Banka` satirlari defterde mutabakat ve
odeme-yontemi kirilimi icin durur ama cekmece beklenenine katilmaz —
POS'ta kartla tahsil edilen tutar kasaya fiziksel girmez (banka
uzlasmasina gider). Ters satir orijinalin `odeme_turu`'sunu kopyalar;
boylece kart tahsilatin iptali kart kirilimini de dogru geri alir.

`KasaHareketTuru` kapali kumesi bu sozlesmede kapanir:

```text
AcilisDevir        — vardiya acilis devri (Giris)
SatisTahsilat      — satis_odeme Nakit/Kart/Banka satirinin kasa etkisi (Giris)
MusteriTahsilat    — musteri makbuzu girisi (Giris)
GiderOdemesi       — operasyonel gider cikisi (Cikis)
KasadanCikis       — aciklanabilir diger manuel cikis (Cikis, yetki ister)
KasayaGiris        — aciklanabilir diger manuel giris (Giris, yetki ister)
SayimFarki         — gun sonu sayim farkinin defter etkisi (yon farka gore)
TersKayit          — duzeltme ters satiri (yon terslenen kaydin karsitidir)
```

- `yon` + `tutar>0`: isaret semantigi `CariHareket` kalibinin aynisidir;
  negatif/sifir tutar `TUTAR_GECERSIZ` ret.
- Beklenen-kasa turetimi iki filtre tasir: `SayimFarki` turu ve
  `odeme_turu <> 'Nakit'` satirlari disarida birakilir. `SayimFarki`
  satirlarini yalniz `IGunSonuSozlesmesi` yazar; manuel cagri bu turu
  kabul etmez ve satirlar beklenen turetimine **dahil degildir**
  (§2.6 adim 1): fark kaydi mutabakat belgesidir, fiziksel nakit akisi
  degildir; aksi halde beklenen tutar sayim sonucuna kayar ve cift
  sayim olusur. `Kart`/`Banka` odeme_turu'lu satirlar da beklenen-
  fiziksel disidir — tutar cekmeceye degil banka uzlasmasina gider.
  `TersKayit` satirlari beklenen turetime dahildir — tersledigi
  fiziksel etkiyi geri alir (orijinali nakit-disiyysa tersi de
  nakit-disidir, `odeme_turu` kopyasiyla).
- `kasa_hareket.is_gunu` istemci beyani degildir: server tarafinda
  `kayit_zamani`'nin tenant yerel gununden (isletme saat dilimi) turetilir
  ve insert aninda yazilir.
- `TersKayit` satirlari yalniz `TersKayitYaz` ile, terslenen kayda
  `ters_kayit_id` ile bagli yazilir (bir kayda en fazla bir ters —
  `ux_kasa_ters_tek`, INV-FIN-002).
- `kasa_hareket` kaydi gun kilidini kontrol eder: ilgili (kasa, is_gunu)
  icin `Kapali` `gun_sonu` kaydi varsa yeni satir `GUN_KAPALI` ret koduyla
  reddedilir (DB trigger — §3). Trigger `gun_sonu` satirini
  `SELECT ... FOR UPDATE` ile kilitler: baska bir tx'in henuz
  commit'lenmemis `gun_sonu` iddiasi yazimi bekletir; iddia commit'lenirse
  `GUN_KAPALI`, rollback olursa yazim gecer — boylece kapanisla yaris
  eden hareket sessizce kapali gune dusmez. Ayni kilit kurali `vardiya`
  insert'ine de uygulanir: kapali gune yeni vardiya acilmaz.

### 2.3 Musteri tahsilati (TBP-144)

`TahsilatYaz(musteriId, tutar, odemeTuru, kasaId, intentKey)` — tek tx:

1. `odemeTuru` icin kapali kume `Nakit`/`Kart`/`Banka`'dir; `Cari`
   `TAHSILAT_TUR` ret koduyla reddedilir — musteri borc-alacak mahsup
   akisi bu fazda tanimli degildir (§5).
2. `TAH-*` belge no `IBelgeNumaraSozlesmesi`'nden ayni tx'te uretilir
   (BelgeTuru.Tahsilat — mevcut enum degeri). Belge metin biçimi
   `BelgeNumaraSayaci.NumaraMetni`'nin kanonik kalibidir:
   `{onek}-{yil:D4}-{sira:D6}` (or. `TAH-2026-000001`); `DUZ-*` icin de
   ayni bicim gecerlidir.
3. Cari `Alacak` kaydi `cari_hareket`'e yazilir (`tahsilat:{tahsilatId}`
   anahtari; musteri advisory lock P09/P10 kalibi). Bu alacak mevcut
   borcu azaltir — `Alacak` tureti bakiye isaretinin P08 kurali
   aynidir; tahsilat ozel isaret semantigi icat etmez.
4. Kasa hareketi yazilir (`MusteriTahsilat`; yon `Giris`; `kasaId` ve
   acik vardiya zorunlu — §2.1). Satir `odeme_turu`'yu tasir — `Kart`/
   `Banka` tahsilat beklenen fiziksel kasanin disinda kalir (§2.2).
5. `tahsilat` kaydi (makbuz) ayni tx'te yazilir.

Herhangi bir adim duserse tum tx rollback olur: yarim tahsilat, kasasiz
cari alacak veya carisiz kasa girisi kalamaz (INV-FIN-003). Ayni logical
operation kimligi cari ve kasa satirlarini baglar (Transaction standardi
§5).

`TahsilatTersYaz(tahsilatId)` — ters cari kayit + ters kasa hareketi +
tahsilat `IptalEdildi` isareti tek tx'te (INV-FIN-002); tamamlanmis
tahsilat silinmez/guncellenmez.

### 2.4 Operasyonel gider (TBP-145)

`GiderYaz(giderTuru, tutar, aciklama, kasaId, intentKey)` — tek tx:

1. `gider` kaydi yazilir: `GiderTuru` kapali kumedir (bu sozlesme kapatir —
   asagida); serbest metin tur yoktur. `tutar > 0`.
2. Kasa cikis hareketi `GiderOdemesi` turuyle ayni tx'te yazilir.

`GiderTuru` kapali kumesi: `Personel`, `Yakit`, `Bakim`, `Kira`,
`VergiResmi`, `Nakliye`, `Diger`. Kume genisletmesi sozlesme degisikligidir.

Gider kaydi yetki ister: operasyon rolu disinda gider yazimi `YETKI` ret
koduyla reddedilir; yetki politikasi `IsletmeOperasyonAyarlari`'ndan
okunur ve satir yoksa fail-closed davranir (P09/P10 kalibi). `Diger`
turu `aciklama` zorunludur.

`GiderTersYaz` — bagli ters kasa hareketi + gider iptal kaydi tek tx'te.

### 2.5 Satis-odeme → kasa koprusu (TBP-146)

`Satis-Tahsilat` koprusu: satis `Tamamlandi`'ya gectiginde `satis_odeme`
satirlari `Nakit`/`Kart`/`Banka` icin kasa hareketleri `SatisTahsilat`
turuyle yazilir — satisin kendi tx'inin icinde, sahip-call ile
(Sales → `IKasaHareketSozlesmesi`, conn+tx). `Cari` satir kasa etkisi
uretmez (P09 §2.4 kurali aynen gecerli).

- `kasaId` cagiranin POS/kasa context'inden acik verilir (P09/P10 lokasyon
  kuraliyla ayni: sahip lokasyon/aktiflik/sube uyumunu dogrular, secimi
  yapmaz). Hedef kasa `Pasif` ise veya satisin subesiyle uyumsuzsa
  `KASA_UYGUNSUZ` ret kodu doner.
- Bu yazim P11'de mevcut `SatisServisi.Tamamla` akisina eklenir; eklenen
  adim ayni tenant-DB tx'indedir, ayri commit uretmez.
- Vardiya istisnasi (§2.1): satis odemesi yazilirken kasada acik vardiya
  yoksa hareket **vardiyasiz** yazilir (`vardiya_id = null`); satis
  tx'i vardiya yoklugundan dolayi bloklanmaz. Vardiyasiz satis
  hareketleri beklenen-kasa turetimine aynen dahildir; gun sonu
  kapanisinda vardiya kapanis ozeti yalniz vardiyali satirlari baglar.
  Bu istisna yalniz `SatisTahsilat` turune taninmistir.
- Idempotency: `kasa-satis:{satisId}:{odemeSira}` turetilmis anahtar —
  satis replay'i ikinci kasa etkisi uretmez.
- Kopru satiri `satis_odeme`'nin odeme turunu `odeme_turu` kolonuna
  yazar (§2.2): `Nakit` satirlari beklenen fiziksel kasaya dahildir;
  `Kart`/`Banka` satirlari yalniz mutabakat ve odeme-yontemi kirilimi
  icindir — cekmece beklenenine katilmaz.

### 2.6 Gun sonu kapanisi (TBP-146/147/148)

`gun_sonu` — (kasa, is_gunu) basina tek kapanis kaydi (`ux_gunsonu_kasa_gun`
unique). Durum kumesi:

```text
Acik -> Kapali
     (fark != 0 ve onay politikasi zorunluysa: FarkOnayiBekliyor -> Kapali)
```

Tek-tx akisi (`SayimYaz`):

1. `SayimYaz(kasaId, isGunu, sayilanTutar)` — (kasa, is_gunu) icin
   `gun_sonu` claim'i insert edilir (unique); beklenen **fiziksel**
   kasa hesaplanir: `sum(Giris) - sum(Cikis)` — kasa_hareket + §2.5
   kopru satirlari dahil, tum vardiyali + vardiyasiz, **`SayimFarki`
   turu ve `odeme_turu <> 'Nakit'` satirlari haric** (§2.2).
   `AcilisDevir` zaten bir `Giris` satiridir — ayri toplam terimi
   eklenmez (cift sayim). `Kart`/`Banka` etkisi cekmeceye degil banka
   uzlasmasina gider; gun sonu ozeti bu tutarlari odeme-yontemi
   kirilimi olarak beklenen'den **ayri** raporlar.
   `fark = sayilan - beklenen`.

   Kabul senaryosu: 100 TL acilis devri + 30 TL nakit satis + 70 TL
   kart satis + 50 TL banka satis - 20 TL nakit gider → beklenen
   fiziksel kasa **110 TL**; kart (70 TL) ve banka (50 TL) ayri
   kirilimda raporlanir. Kasada 110 TL sayilirsa `fark = 0` —
   kart/banka tutarlari beklenen'i sisiremez.
2. `fark != 0` ve fark onayi politikasi zorunluysa kayit
   `FarkOnayiBekliyor` yazilir; `FarkOnayla` ayni kaydi `Kapali`'ya ceker
   — fark onayi sayimi yapandan farkli yetki ister (yalniz operasyon/yonetici).
   `fark == 0` ise (veya politika onaysizsa) `GunKapat` tek adimda
   `Kapali`'ya ceker.
3. Kapanis aninda (durum `Kapali`'ya cekilmeden **once**, ayni tx
   icinde): fark `SayimFarki` kasa hareketiyle deftere yazilir (yon
   farka gore; fark sifirsa satir yazilmaz); o (kasa, is_gunu) icin hala
   acik vardiya varsa ayni tx'te `Kapali`'ya cekilir. Yazim sirasi bu
   sekilde tanimlidir — gun kilidi trigger'i mevcut (gorunur) durumu
   sorguladigindan ayni tx'in kendi fark satiri kilide takilmaz.
4. `Kapali` kaydindan sonra o (kasa, is_gunu)'ne `kasa_hareket` ve
   `vardiya` satiri `GUN_KAPALI` ile reddedilir (DB trigger — §2.2 FOR
   UPDATE kilidi).

- Concurrent close: (kasa, is_gunu) unique claim'i tek kazanan uretir;
  kaybeden `GUN_SONU_ACIK` yerine kazanan kaydini replay eder.
- `SayimYaz` tekrari (aynı kasa+gun, henuz `Kapali` degil): ayni
  `sayilanTutar` replay'dir; farkli `sayilanTutar` `IDEMPOTENCY_CONFLICT`
  ret koduyla reddedilir — sayim alanlari write-once'tur, sayim
  duzeltmesi kapanis sonrasi correction yoluna aittir (§3).
- `SayimYaz`'in `Kapali` gun uzerine cagrisi: ayni `sayilanTutar` ile
  gelen istek kapanmis kaydin replay sonucudur (kayit doner); farkli
  `sayilanTutar` `GUN_KAPALI` ret koduyla reddedilir — kapali gun
  sayimi degismez, duzeltme §3 correction yoluna aittir.
- Beklenen kasa sorgusu (`BeklenenKasa`) read-model'dir; ledger
  turetimlidir, ayri saklanmaz.
- `is_gunu` tanimi: tenant yerel takvim gunu (isletme saat dilimine gore);
  saat-dilimi dilimi `isletme` kaydindan okunur — bu fazda tek dilim
  `Europe/Istanbul` varsayimiyla is_gunu `tarih` kolonunda tutulur; genis
  saat-dilimi destegi §5 defer'idir.

### 2.7 Kasa kayitlari icin terminal/append-only kurallari

- `kasa_hareket`, `tahsilat`, `gider`, `gun_sonu` ve `vardiya` kayitlari
  append-only'dir; "duzeltme" her zaman yeni bagli kayittir. `gun_sonu`
  kaydinda yalniz `durum` ve `fark_onay` alanlari tanimli tek yonlu
  gecislerle guncellenir (Acik→FarkOnayiBekliyor→Kapali); aksi update
  trigger ile reddedilir.
- `ters_kayit_id` hicbir zincirleme degismez; tersin tersi orijinal kayda
  degil yeni bir islem kaydina tekabul eder.

### 2.8 Denetim izi, rapor projection ve event yuzeyi (TBP-149)

Denetim izi (audit hedefi tenant DB — INV-TEN zorunlu karari,
`stok_bakiye`/TBP-115 emsali):

- `tup.denetim_iz` append-only'dir: `kasa_hareket`, `cari_hareket`,
  `tahsilat`, `gider` ve `gun_sonu` tablolarinin her INSERT/UPDATE'i
  ayni tx'te `denetim_iz_yaz()` trigger'iyla `(kaynak_tablo, kaynak_id,
  islem, ozet=NEW jsonb, kayit_zamani)` kaydi uretir. UPDATE/DELETE/
  TRUNCATE trigger ile reddedilir. Denetim izi authoritative business
  state degildir ve sessizce degistirilemez.

Rapor projection'lari (authoritative degil — ledger'dan turetilir):

- `tup.rapor_kasa_gun`: `(isletme, kasa, is_gunu)` bazinda nakit
  giris/cikis (beklenen filtresiyle ayni kural: Nakit-etkili ve
  SayimFarki olmayan satirlar), yone gore net kart/banka kirilimi
  (§2.6 gun sonu kirilimiyla ayni kural: Giris +tutar, Cikis -tutar;
  kapali gun duzeltmesinin dustugu gunde negatif olabilir — TBP-183),
  isaretli sayim farki, satir sayisi ve `gun_sonu` snapshot'i. `kasa_hareket`
  ve `gun_sonu` trigger'lariyla ayni tx'te beslenir.
- `tup.rapor_cari_bakiye`: `(isletme, musteri)` bazinda borc/alacak
  toplami, satir sayisi ve son kayit zamani. `cari_hareket` INSERT
  trigger'iyla beslenir.
- Dogrudan yazim guard'lari deger denetimidir: derinlik 0'da ancak
  ledger'dan turetilmis satirla birebir ayni yazim gecer; drift
  uretebilecek her yazim ve anahtar tasiymasi reddedilir. DELETE ancak
  kaynak satiri kalmayan kovada serbesttir; TRUNCATE her zaman
  reddedilir.
- `tup.rapor_kasa_gun_rebuild(isletme)` ve
  `tup.rapor_cari_bakiye_rebuild(isletme)` deterministiktir: kaynak
  tablolari SHARE ROW EXCLUSIVE kilitler, ayni ledger'dan ayni
  projection'i uretir (zaman damgasi kaynak satirlardan turetilir).
- `KasaCariRaporUyumlastirici` ledger'dan bagimsiz hesap yapip
  projection'la karsilastirir; her calisma `tup.rapor_uyum`'a
  (append-only) iz birakir. Drift sessizce duzeltilemez — onarim
  yalnizca rebuild fonksiyonlariyladir.

Event yuzeyi:

- `CashMovementPosted`, `AccountMovementPosted` ve
  `DayCloseCompleted` event contract'lari `event-contracts/`
  registry'sinde sema+ornek payload ile tanimlidir; payload
  metadata-only'dir (tutar/state degil kimlik+surum+zaman tasir).
- `DayCloseDifferenceDetected` (TBP-185): sayim farki 0 degilse sayimla ayni
  transaction'da `tup.gun_sonu_olay` outbox'ina yazilir; `kaynakId` gun sonu
  kaydidir, tutar tasinmaz. Replay ikinci olay uretmez.
- Yukaridaki ilk uc olayin runtime emission'i tuketicisi baglanana kadar
  dokümante defer'dir; contract'lar o zamana kadarki dondurma noktasidir.

## 3. Reversal / correction ve kapali-donem kilidi (TBP-148)

- Tek reversal mekanizmasi: bagli `TersKayit` satiri (cari `TersKayit`
  kalibi). Kasa hareketi, tahsilat ve gider icin ayri reversal yolu
  icat edilmez.
- Kapali gun sonrasinda o gune yazilamayacagi icin (§2.6 adim 4)
  gecmisteki hatanin duzeltmesi **acik gune** bagli `TersKayit`/
  `DUZ-*` belgeli correction kaydiyla yapilir; orijinal kayit
  degistirilmez (INV-FIN-002).
- `DUZ-*` belge turu (`BelgeTuru.Duzeltme`) mevcut enum'da tanimlidir;
  correction belge no'su Tenant Operations'tan ayni tx'te uretilir.
- Kapali gunu yeniden acma / gun sonu "unclose" akisi bu fazda
  tanimlanmaz — duzeltme yolu yeterlidir (§5 defer).

## 4. Yetkilendirme, idempotency ve concurrency

Yetki (roller `TenantOturumuPolitikasi` altinda; kesin rol adlari ilgili
ticket'ta):

- Kasa acilis/kapanis ve sayim: kasa operasyon rolu ("yetkili acilis" —
  pilot matris `221:125`).
- Fark onayi: sayimi yapandan bagimsiz operasyon/yonetici yetkisi.
- Gider yazimi ve `KasadanCikis`/`KasayaGiris` manuel turler: operasyon
  yetkisi; `IsletmeOperasyonAyarlari` fail-closed.

Idempotency anahtarlari:

| Komut | Anahtar |
| --- | --- |
| `TahsilatYaz` | intent key (client uretir; retry yeni key uretmez) + `TAH-*`; ayni key + farkli payload = `IDEMPOTENCY_CONFLICT` |
| `GiderYaz` | intent key; ayni kural |
| `KasaAcis` | intent key (client uretir); ayni key + ayni payload replay, ayni key + farkli payload `IDEMPOTENCY_CONFLICT`. Ayri: tek acik vardiya unique claim'i — kaybeden `VARDIYA_ACIK`; kapali gune acilis `GUN_KAPALI` |
| `SayimYaz`/`GunKapat`/`FarkOnayla` | `gun-sonu:{kasaId}:{isGunu}` turetilmis — unique (kasa,gun) claim; farkli sayilanTutar ile tekrar `IDEMPOTENCY_CONFLICT` |
| `SatisTahsilat` kopru | `kasa-satis:{satisId}:{odemeSira}` turetilmis |
| Ters kayitlar | `ters:{kayitId}` turetilmis + `ux_*_ters_tek` (bir kayda tek ters) |

- HTTP yuzeyinde tekrar edilebilir yazmalar `Idempotency-Key` tasir
  (CLAUDE.md §10).
- Kasa bakiyesi/expected-cash icin silent last-write-wins yasaktir; tum
  yarislar unique claim, FOR UPDATE aggregate kilidi veya tek atomik
  insert ile cozulur (INV-FIN-003/004).

Concurrency bariyerleri (TBP-150 GS paketinin oracle kaynagi):

- Ayni tahsilat intent key'i iki kez: tek mantiksal sonuc + `TAH-*` ayni.
- Ayni (kasa, is_gunu) icin iki `GunKapat`: unique claim tek kazanan;
  kaybeden replay.
- `GunKapat` ile ayni kasaya `KasaAcis`/`HareketYaz` yarisi: gun kilidi
  ve acik-vardiya claim'i kazanani belirler; kaybeden kararli kod
  (`GUN_KAPALI`/`VARDIYA_ACIK`) alir.
- Sayim onayi yalniz `FarkOnayiBekliyor` durumunda gecerlidir; durum
  bariyeri gecmis cagri replay'dir.

## 5. Ertelenenler / kapsam disi

| Konu | Neden defer | Ilgili karar |
| --- | --- | --- |
| Kurye nakit zimmet/teslim akisi | Teslimat tahsilati (TBP-136) yalniz cari yazar; kurye elindeki nakit kasa girisi degildir ve kurye-kasaya teslim akisi P11 is listesinde yok | Ayri ticket/karar |
| Kart provizyon/banka mutabakati | P09 defer'i aynen gecerli | — |
| Coklu saat dilimli is_gunu | Tek-tenant tek-dilim pilot varsayimi | — |
| Kapali gunun yeniden acilmasi | Duzeltme yolu (§3) yeterli; unclose akisi is karari | — |
| Offline kasa/zarf komutlari | `SOT-SYN-001`/`INV-OFF` fazina ait | — |
| Gider belge no'su | Gider kaydina `GID-*` benzeri belge prefixi uretilmez; BelgeTuru'nde karsiligi yok — ihtiyac dogarsa BelgeTuru genisletme ayri karar | — |
| Rapor/audit projection event emission | Tablolar, guard'lar, rebuild ve uyumlastirici §2.8'de kuruldu; runtime event emission (outbox) tuketici baglanmadan defer; istisna: `DayCloseDifferenceDetected` (TBP-185) | TBP-149 |
| Musteri borc-alacak mahsup akisi | `odemeTuru = Cari` tahsilat `TAHSILAT_TUR` ile reddedilir (§2.3); mahsup/odenmis-alacak karsilastirma akisi is karari | — |
| Banka hesap ledger'i | `Banka` odeme kasa kaydina Giris yazilir (P09 kurali); banka hesap ayrimi bu fazda yok | — |

## 6. Dogrulama — P11 ticket ↔ sozlesme maddesi

| Ticket | Sozlesme maddesi | Kanit beklentisi |
| --- | --- | --- |
| TBP-143 kasa/vardiya acilis | §2.1, §2.2 | KasaTanimla + KasaAcis (tek acik vardiya claim) + AcilisDevir satiri + VardiyaKapat; negatif devir/vardiya yok ret testleri |
| TBP-144 musteri tahsilat | §2.3 | Tek-tx cari Alacak + kasa Giris + `TAH-*`; reversal; intent-key replay/conflict; tutar<=0 ret |
| TBP-145 gider | §2.4 | GiderTuru kapali kume; yetki ret; gider+kasa cikisi tek-tx; ters kayit |
| TBP-146 beklenen kasa mutabakat | §2.2, §2.5 | `SatisTahsilat` kopru satirlari + beklenen kasa turetimi (vardiyali+vardiyasiz); satis replay'i ikinci etki uretmez |
| TBP-147 gun sonu sayim/fark/onay | §2.6 | Sayim→fark→onay zinciri; fark sifir tek-adim kapanis; onay yetkisi; acik vardiyalarin kapanisi |
| TBP-148 kapali-donem kilidi | §2.6 adim 4, §3 | `GUN_KAPALI` trigger ret'i; acik gune DUZ correction; orijinal kayit degismez |
| TBP-149 audit/rapor projection | §2.8 | denetim_iz append-only kaniti; rapor_kasa_gun/rapor_cari_bakiye trigger beslemesi; deger-denetimli guard ret'leri; rebuild determinizmi; rapor_uyum drift tespit/onarim; 3 event contract'i registry'de |
| TBP-150 test paketi | §4 | `docs/mimari/Kasa-GunSonu-Golden-Senaryolari.md` (GS-TBP-150-01..05): duplicate tahsilat, concurrent gun-kapat, kasa-acis yarisi, gun kilidi, sayim-onay bariyeri ve reconciliation oracle'lari |
| TBP-151 P11-GATE | butun | §5.2 kriterleri |

## 7. Onay ve durum

- Olusturan: TBP-142 (P11 contract faz baslangici).
- Durum: `Taslak` — PR incelemesi + review.md kaydi ile `Kabul` olur.
- Uygulama kurali: sonraki P11 ticket'lari bu sozlesmeyle celisemez;
  celiski varsa implementasyon durur ve `SPEC_REQUIRED`/`BLOCKED` olarak
  raporlanir.
