# Sipariş, Teslimat ve Filo Golden Senaryoları (TBP-139)

Bu belge, `TupBayiProje_Test_Oracle_ve_Golden_Scenario_Standardi.md` §10
şablonuyla P10 sipariş/teslimat/filo dikey diliminin normatif Golden
Scenario kayıtlarıdır. Jira erişilemez olduğundan (2026-12-10 kararı)
senaryolar `todo.md` SOT kuralı gereği burada tutulur; senaryo
kimlikleri `GS-TBP-139-<sıra>` kararlılığındadır.

Oracle kaynakları:

- `docs/mimari/Siparis-Teslimat-Filo-Sahiplik-ve-Durum-Sozlesmesi.md`
  (SOT-DEL-001/002; §2.2 dispatch/atama, §2.3 deneme yaşam döngüsü,
  §2.4 teslimat tamamlama, §2.5 yükleme/iade, §4 yetki+idempotency,
  §6 doğrulama matrisi)
- `docs/standartlar/TupBayiProje_Global_Invariantlar.md`
  (INV-STK-*, INV-FIN-*, INV-TEN-*)
- `docs/mimari/Satis-POS-Golden-Senaryolari.md` (TBP-127 — format ve
  yarış matrisi emsali; POS bacaklı senaryolarda satış oracle'ı)

Kanıt eşlemesindeki test adları
`backend/tests/Entegrasyon/TupBayiProje.EntegrasyonTests/DispatchVeritabaniTests.cs`
(`DVT` kısaltması) ve `TeslimatVeritabaniTests.cs` (`TVT` kısaltması)
içindedir. Senaryolardaki fiyat/bakiye değerleri yalnız test
fixture'ıdır; üretim fiyatı veya kuralı tanımlamaz.

---

## Golden Scenario: GS-TBP-139-01 — Kanonik teslimat turu (görev → atama → yükle → yola çık → teslim + tahsilat → iade kapanışı)

### Amaç ve Risk

- Acceptance Criteria: P10 teslimat dilimi uçtan uca — her adım tek
  transaction'da durum + stok/finans etkisi yazar; tur kapanışı iade
  sayımıyla reconcile edilir (todo.md P10; sözleşme §2.2–2.5, §6).
- Korunan Invariant: INV-STK (movement ledger otoritesi, FULL/EMPTY
  ayrımı, tek-tx atomiklik), INV-FIN (atomik finansal etki), INV-TEN.
- Risk: HIGH — stok, cari ve üç aggregate'in durumu aynı commit'lerde;
  kısmi etki sessiz veri bozulmasıdır.
- Oracle Kaynağı: sözleşme §2.2–2.5, SOT-DEL-001/002.

### Given

- Tenant/Scope: doğrulanmış tenant bağlamı; isletme `Bayii`.
- Actor: dispatch operatörü + kurye (operasyon rolü).
- Başlangıç State/Version: sipariş `Olusturuldu` (`ORD-2026-000001`,
  2 adet `12 kg Ev Tüpü`, `tahmini_toplam=1000.00`); depo lokasyonunda
  5 Dolu; araç 0, müşteri 0.
- Zaman: `2026-12-23T11:00:00Z` tabanı; adımlar +1..+20 dk.
- Idempotency: türetilmiş anahtarlar — `teslimat:{siparisId}`,
  `yukle:{teslimatId}:{sira}`, `teslim:{teslimatId}:{sira}`,
  `tahsilat:{teslimatId}:borc|:{sira}`, `iade:{gorevId}:{sira}`.

### When

Sıralı adımlar (her biri ayrı tek-tx commit):

1. `GorevOlustur` + `GorevAta(kurye, arac)` — görev `Atandi`, sipariş
   `Atandi`, araç/kurye/lokasyon snapshot'ları.
2. `GorevYukle(depo)` — 2 `DepodanAraca` (Dolu); teslimat `Planlandi`→
   `Yuklendi`, ilk deneme `Acik`.
3. `GorevYolaCik` — teslimat `Yolda`, deneme `Yolda`, sipariş `Yolda`.
4. `GorevTeslimEt(kalem1: alinanBos=1, depozito=75.00; tahsilat:
   Nakit 1000.00)` — `AractanMusteriyeTeslim` 2 + `MusteridenBosAlim` 1;
   cari Borç 1000 + Alacak 1000; emanet Aktif (75.00); teslimat+deneme
   `TeslimEdildi` + kanıt; sipariş `TeslimEdildi`, görev `Tamamlandi`.
5. `GorevIadeKapat(depo, sayilan=[bos:1])` — sayım farksız (tutanak
   yok); 1 `AractanDepoya` (Bos); görev+teslimat `iade_kapanis_zamani`.

### Then — etki matrisi

| Boyut | Önce | Beklenen sonra | Oracle | Kanıt |
|---|---|---|---|---|
| Görev durumu | yok | Bekliyor→Atandi→Tamamlandi; `iade_kapanis_zamani` dolu | §2.2/2.5 | DVT `GorevAtaAsync_Gecerli_GorevVeSiparisAtandiTekCommit`; TVT `GorevIadeKapatAsync_FarksizDonus_HareketVeKapanisTekCommit` |
| Sipariş durumu | Olusturuldu | Atandi→Yolda→TeslimEdildi | §2.2/2.4 | TVT `GorevYolaCikAsync_YuklendiTeslimat_TeslimatDenemeSiparisYoldaTekCommit`, `GorevTeslimEtAsync_YoldaTeslimat_TumEtkiTekCommit` |
| Teslimat+deneme | yok | Planlandi→Yuklendi→Yolda→TeslimEdildi; deneme Acik→Yolda→TeslimEdildi + `alinan_bos_adet=1` | §2.3/2.4 | TVT `TeslimatiBaslatAsync_IlkDenemeyiAcikOlusturur`, `GorevTeslimEtAsync_YoldaTeslimat_TumEtkiTekCommit` |
| Stok/movement | depo 5 Dolu | `DepodanAraca` 2 + `AractanMusteriyeTeslim` 2 + `MusteridenBosAlim` 1 + `AractanDepoya` 1; final: depo 3 Dolu + 1 Bos, müşteri 2 Dolu, araç 0 | §2.5/2.4 | TVT `GorevYukleAsync_AtandiGorev_TeslimatYuklendiVeHareketlerTekCommit`, `GorevTeslimEtAsync_YoldaTeslimat_TumEtkiTekCommit`, `GorevIadeKapatAsync_FarksizDonus_HareketVeKapanisTekCommit` |
| Cari | 0 | Borç 1000 + Alacak 1000 (`tahsilat:{id}:borc`, `tahsilat:{id}:1`); net 0 | §2.4 | TVT `GorevTeslimEtAsync_Tahsilatli_BorcVeAlacakAyniCommit` |
| Emanet | yok | `MusteriTupEmaneti` Aktif, depozito birim 75.00 | SOT-CYL-003 | TVT `GorevTeslimEtAsync_YoldaTeslimat_TumEtkiTekCommit` |
| Outbox/event | N/A — teslimat slice'ında event yok | N/A | §5 defer | — |
| Audit | N/A — tenant business audit hedefi kararsız | N/A | CLAUDE.md §11 | — |
| Observability | N/A | N/A — telemetry ayrı iş paketi | — | — |

### Negatif ve Failure

Her adımın ret yolları ayrı GS'lerde (GS-02 negatifleri); sıfır kısmi
etki oracle'ı TVT `*_TumTxGeriAlinir` testleriyle kanıtlı.

### Hassasiyet

- Currency/Scale: TRY, decimal(2); exact.
- Timezone/Clock: UTC `simdi` snapshot'ı; `olusturma <= guncelleme <=
  kapanis <= iade_kapanis` zinciri `ck_teslimat_zamanlar` +
  `ck_gorev_zamanlar` ile korunur.
- Order: kalem `sira` ve hareket anahtarı `{adim}:{id}:{sira}`
  deterministik.

---

## Golden Scenario: GS-TBP-139-02 — Duplicate ve replay oracle'ları

### Amaç ve Risk

- Acceptance Criteria: her yazma adımı türetilmiş/doğal anahtarla tek
  mantıksal sonuç üretir; replay ikinci etki yazmaz (sözleşme §4;
  INV-FIN).
- Risk: HIGH — ağ retry'i çift stok/finans etkisi üretebilir.
- Oracle Kaynağı: sözleşme §4 idempotency tablosu, CLAUDE.md §9.

### Replay matrisi

| # | Adım | Replay beklentisi | Kanıt |
|---|---|---|---|
| 02a | `GorevOlustur` | mevcut aktif görev döner, yeni satır yok | DVT `GorevOlusturAsync_IkinciCagri_AktifGoreviReplayEder` |
| 02b | `GorevAta` aynı girdi | tek atama; `Atandi` replay'i no-op | DVT `GorevAtaAsync_AyniGirdiTekrar_ReplayTekAtama` |
| 02c | `GorevYukle` | Yuklendi bariyeri — ikinci hareket yok | TVT `GorevYukleAsync_TekrarCagri_ReplayIkinciHareketYazmaz` |
| 02d | `GorevBosalt` aynı `bosaltmaNo` | `BOSALT_CAKISMA` kararlı ret | TVT `GorevBosaltAsync_TekrarAyniBosaltma_BosaltCakisma` |
| 02e | `TeslimatiBaslat` | aynı teslimat döner (`teslimat:{siparisId}`) | TVT `TeslimatiBaslatAsync_IkinciCagri_AyniTeslimatiReplayEder` |
| 02f | `GorevYolaCik` | ikinci yazım yok (Yolda bariyeri) | TVT `GorevYolaCikAsync_TekrarCagri_ReplayIkinciYazimYok` |
| 02g | `GorevTeslimEt` | `Tamamlandi` görevde sahip özet döner; hareket/cari/emanet cardinality 1 | TVT `GorevTeslimEtAsync_TekrarCagri_ReplayIkinciHareketYazmaz`, `GorevTeslimEtAsync_EszamanliIkiCagri_TekKazanan` |
| 02h | `BasarisizBildir` aynı neden | ikinci etki yok | TVT `GorevBasarisizBildirAsync_TekrarAyniNeden_ReplayIkinciEtkiYok` |
| 02i | `DenemeTekrarla` aktif denemeyle | `DENEME_AKTIF` ret | TVT `GorevDenemeTekrarlaAsync_AktifDenemeVarken_DenemeAktifRed` |
| 02j | `TeslimatiKapat` | üç taraf terminalde replay | TVT `GorevTeslimatiKapatAsync_TekrarCagri_ReplayIkinciEtkiYok` |
| 02k | `GorevIadeKapat` | `iade_kapanis_zamani` dolu → kararlı replay; hareket/sayım cardinality değişmez | TVT `GorevIadeKapatAsync_IkinciCagri_KararliReplay` |

### Hassasiyet

Replay sonucu ilk sonucun sahip kaydıdır; ikinci ledger/hareket satırı
yazılmaz. `BOSALT_CAKISMA` ve `DENEME_AKTIF` ret'leri sessiz no-op
değil kararlı business red'dir (§4 "replay ayni aggregate'i ikinci kez
etkilemez; durum bariyeri replay olarak okunur").

---

## Golden Scenario: GS-TBP-139-03 — Görev ve atama yarışları (gerçek paralel)

### Amaç ve Risk

- Acceptance Criteria: aynı siparişe görev açma ve görev atama
  yarışlarında deterministik tek kazanan; sessiz last-write-wins yok
  (sözleşme §4; GS standardı §9.3 gerçek paralel yürütme).
- Risk: HIGH — çift aktif görev = çift teslimat/stok zinciri.
- Oracle Kaynağı: §4 (`atama:{teslimatGorevId}` doğal anahtar, aktif
  unique claim'ler), `ux_gorev_siparis_aktif`/`ux_gorev_kurye_aktif`/
  `ux_gorev_arac_aktif` partial unique index'leri.

### Yarış matrisi

| # | Given | Eşzamanlı eylem | Beklenen son | Kanıt |
|---|---|---|---|---|
| 03a | 1 `Bekliyor` görev | 2 paralel `GorevAta` (farklı kurye) | tam 1 commit; kaybeden `ATAMA_CAKISMA`; görev `Atandi` | DVT `GorevAtaAsync_EszamanliFarkliKurye_TekKazananDigeriCakisma` |
| 03b | kurye 1 aktif görevde | aynı kuryeyi 2. göreve ata | `ATAMA_CAKISMA` (`ux_gorev_kurye_aktif`) | DVT `GorevAtaAsync_KuryeBaskaGorevde_AtamaCakisma` |
| 03c | araç 1 aktif görevde | aynı aracı 2. göreve ata | `ATAMA_CAKISMA` (`ux_gorev_arac_aktif`) | DVT `GorevAtaAsync_AracBaskaGorevde_AtamaCakisma` |
| 03d | sipariş `Olusturuldu`, görev yok | 2 paralel `GorevOlustur` | tek görev satırı; unique-kaybeden kazananı replay eder; iki çağrı aynı `gorevId` döner | DVT `GorevOlusturAsync_EszamanliIkiCagri_TekAktifGorevReplay` |

### Then — tüm yarışlarda ortak

- Sipariş başına en çok 1 aktif görev; kurye/araç başına en çok 1 aktif
  atama (partial unique index'ler — DB katmanı son savunma).
- Kaybeden hiçbir aggregate satırı yazmaz.

### Hassasiyet

Yarış sırası deterministik değildir; yalnız kazanan-sayısı, final state
ve cardinality oracle'ıdır (GS standardı §9.3).

---

## Golden Scenario: GS-TBP-139-04 — Vehicle-stock concurrency

### Amaç ve Risk

- Acceptance Criteria: araç lokasyonundaki son stoğu aynı anda isteyen
  akıslar (teslimat, POS satış) `stok_bakiye` satır kilidiyle
  serileşir; toplam talep bakiyeyi aşarsa tam bir commit kalır —
  negatif bakiye veya yarım teslimat olmaz (INV-STK, sözleşme §4
  "Inventory FOR UPDATE lokasyon kilitleri").
- Risk: HIGH — yarışta çift stok düşümü = ledger/state ayrışması.
- Oracle Kaynağı: sözleşme §4, TBP-127 GS-04 emsali, `ck_bakiye_miktar`.

### Given

- GS-01 fikstürü; görev `Atandi`, depo 5 Dolu → yükleme sonrası araç
  2 Dolu, sipariş `Yolda`, deneme `Yolda`.

### Yarış matrisi

| # | Eşzamanlı eylem | Beklenen son | Kanıt |
|---|---|---|---|
| 04a | `GorevTeslimEt` (2 Dolu) + `SatisServisi.Tamamla` (2 Dolu, Nakit 1000) — aynı araç lokasyonu, toplam talep 4 > 2 | tam 1 commit; kaybeden `ck_bakiye_miktar` rollback; final araç Dolu=0, müşteri Dolu=2, tam 1 `AractanMusteriyeTeslim` hareketi | TVT `TeslimEtVePosSatis_EszamanliSonStokYarisi_TekKazanan` |
| 04b | 2 paralel `GorevTeslimEt` aynı görev | görev FOR UPDATE serileştirir; kaybeden `Tamamlandi` bariyerini görüp replay döner; 1 hareket + 1 cari borç | TVT `GorevTeslimEtAsync_EszamanliIkiCagri_TekKazanan` |

### Then — ortak

- Final `stok_bakiye` değerleri negatif değildir (`ck_bakiye_miktar`).
- Kaybeden tarafın hiçbir ledger/hareket/durum satırı commit'lenmez.
- İade kapanışı yarışı GS-05b'dedir.

### Hassasiyet

Yarış sırası deterministik değildir; kazanan-sayısı ve final state
oracle'dır. POS bacağının politikası fixture'da
`isletme_operasyon_ayarlari` ile sabitlenir (fail-closed okuma).

---

## Golden Scenario: GS-TBP-139-05 — Retry ve iade kapanış yarışları (gerçek paralel)

### Amaç ve Risk

- Acceptance Criteria: `DenemeTekrarla` ve `IadeKapat` yarışlarında tek
  aktif deneme ve tek iade kapanış kaydı (SOT-DEL-002 tek-aktif-deneme
  index'i; `iade_kapanis_zamani` write-once).
- Risk: HIGH — çift deneme = çift YolaCik/TeslimEt zinciri; çift iade
  kapanışı = çift sayım tutanağı ve stok düzeltme.
- Oracle Kaynağı: sözleşme §2.3/§2.5, SOT-DEL-002.

### Given

- 05a: GS-01 fikstürü, teslimat `Yolda`, deneme `Basarisiz`
  (`MUSTERI_YOK`), aktif deneme yok.
- 05b: GS-01 fikstürü, görev `Tamamlandi`, araç bakiyesi 1 Bos,
  `iade_kapanis_zamani` NULL.

### Yarış matrisi

| # | Eşzamanlı eylem | Beklenen son | Kanıt |
|---|---|---|---|
| 05a | 2 paralel `GorevDenemeTekrarla` | tam 1 yeni deneme `Acik` (sira 2); kaybeden `DENEME_AKTIF`; eski deneme `Basarisiz` kalır | TVT `GorevDenemeTekrarlaAsync_EszamanliIkiCagri_TekYeniDeneme` |
| 05b | 2 paralel `GorevIadeKapat` aynı girdi | iki çağrı da görevle döner; `iade_kapanis_zamani` tek yazım; 1 `AractanDepoya`, 0 sayım tutanağı (sayilan=sistem) | TVT `GorevIadeKapatAsync_EszamanliIkiCagri_TekKapanis` |

### Then — ortak

- Aktif (`Acik`/`Yolda`) deneme sayısı exact 1 (partial unique index
  `ux_deneme_teslimat_aktif` son savunma).
- `iade_kapanis_zamani` write-once: ikinci yazım `trg_teslimat_kilit`/
  `trg_gorev_kilit` katmanında da reddedilir — TVT
  `IadeKapanisKisitlari_AktifGoreveIadeVeIkinciYazim_Reddedilir`.

### Hassasiyet

Deneme `sira` exact (2); iade hareket anahtarı `iade:{gorevId}:{sira}`
deterministik.
