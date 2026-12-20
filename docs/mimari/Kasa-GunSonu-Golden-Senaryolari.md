# Kasa, Tahsilat ve Gün Sonu Golden Senaryoları (TBP-150)

Bu belge, `TupBayiProje_Test_Oracle_ve_Golden_Scenario_Standardi.md` §10
şablonuyla P11 kasa/tahsilat/gider/gün-sonu dikey diliminin concurrency
ve reconciliation Golden Scenario kayıtlarıdır. Jira erişilemez
olduğundan (2026-12-10 kararı) senaryolar `todo.md` SOT kuralı gereği
burada tutulur; senaryo kimlikleri `GS-TBP-150-<sıra>` kararlılığındadır.

Oracle kaynakları:

- `docs/mimari/Kasa-Tahsilat-Gider-GunSonu-Sahiplik-ve-Durum-Sozlesmesi.md`
  (SOT-ACC-002; §2.3 tahsilat, §2.6 gün sonu, §3 correction, §4
  concurrency bariyerleri, §6 doğrulama matrisi)
- `docs/standartlar/TupBayiProje_Global_Invariantlar.md`
  (INV-FIN-*, INV-AUD-*)
- `docs/mimari/Siparis-Teslimat-Golden-Senaryolari.md` (TBP-139 —
  format ve etki matrisi emsali)

Kanıt eşlemesindeki test adları
`backend/tests/Entegrasyon/TupBayiProje.EntegrasyonTests/AccountingVeritabaniTests.cs`
(`AVT` kısaltması) ve `KasaRaporUyumTests.cs` (`KRU` kısaltması)
içindedir. Senaryolardaki tutar/tarih değerleri yalnız test
fixture'ıdır; üretim kuralı tanımlamaz.

---

## Golden Scenario: GS-TBP-150-01 — Duplicate collection (aynı tahsilat intent key'i iki kez)

### Amaç ve Risk

- Acceptance Criteria: aynı tahsilat intent key'i ikinci kez geldiğinde
  tek mantıksal sonuç üretilir; `TAH-*` belge no aynı kalır, cari/kasa
  çift yazılmaz (sözleşme §4 bariyer 1, INV-FIN-004).
- Korunan Invariant: INV-FIN-003/004 (atomik claim, silent LWW yasağı).
- Risk: HIGH — finansal ledger'da çift tahsilat sessiz kasa şişkinliğidir.
- Oracle Kaynağı: sözleşme §2.3, §4 bariyer 1.

### Given

- Tenant/Scope: doğrulanmış tenant bağlamı; isletme `Bayii`, müşteri
  `Kara Market`, açık kasa + vardiya.
- Actor: kasa operatörü.
- Başlangıç State/Version: müşteri cari Borç 1000.00; kasa 0.
- Idempotency: intent key `tahsilat:dup-01`.

### When

`TahsilatYaz(musteri, Nakit, 500.00, "tahsilat:dup-01")` iki kez —
ikinci çağrı sıralı retry ve eşzamanlı varyantta.

### Then — etki matrisi

| Boyut | Önce | Beklenen sonra | Oracle | Kanıt |
|---|---|---|---|---|
| Tahsilat kaydı | yok | tek satır, `TAH-2026-000001`; ikinci çağrı aynı kaydı replay eder | §2.3, §4 | AVT `TahsilatYazAsync_ReplayAyniBelgeNo_ConflictFarkliIcerik`, `TahsilatYazAsync_EszamanliAyniAnahtar_KazananinMakbuzuReplayEdilir` |
| Cari | Borç 1000 | Borç 1000 + tek Alacak 500 | §2.3 | aynı testler — `cari_hareket` sayısı 1 |
| Kasa | 0 | tek Giris 500 | §2.3 | aynı testler — `kasa_hareket` sayısı 1 |
| Conflict | — | aynı key + farklı içerik → `IDEMPOTENCY_CONFLICT` varyantı | §4 | AVT `TahsilatYazAsync_ReplayAyniBelgeNo_ConflictFarkliIcerik` |

### Negatif ve Failure

- Aynı intent key + farklı tutar → `IDEMPOTENCY_CONFLICT`; yeni satır
  yazılmaz (sıfır kısmi etki).

### Concurrency ve Idempotency

- Eşzamanlı iki çağrı: unique claim tek kazanan; kaybeden kazananın
  commit'li kaydını replay eder (aynı `Id`, aynı `TAH-*`).

### Hassasiyet

- Currency/Scale: TRY, numeric(19,4) — yuvarlama test fixture'ı kapsamı
  dışında.

---

## Golden Scenario: GS-TBP-150-02 — Concurrent close (iki eşzamanlı GunKapat)

### Amaç ve Risk

- Acceptance Criteria: aynı `(kasa, is_gunu)` için iki `GunKapat`
  çağrısı — tek kazanan; kaybeden kaybeden değil replay'dir (sözleşme
  §4 bariyer 2).
- Korunan Invariant: INV-FIN-003 (tek atomik claim), durum makinesi
  tek-yönlülüğü.
- Risk: HIGH — çift kapanış etkisi (ikinci SayimFarki/vardiya kapanışı)
  ledger'ı bozar.
- Oracle Kaynağı: sözleşme §2.6, §4 bariyer 2.

### Given

- Tenant/Scope: açık kasa + vardiya; `gun_sonu` satırı `Acik`
  (sayım commit'li).
- Actor: iki eşzamanlı kapanış çağrısı.
- Idempotency: `(isletme, kasa, is_gunu)` doğal anahtarı —
  `ux_gunsonu_kasa_gun`.

### When

tx1 `GunKapat` (commit'siz bekletilir); tx2 aynı `GunKapat` — kasa +
gun_sonu satır kilitlerinde tx1'i bekler; tx1 commit'ler.

### Then — etki matrisi

| Boyut | Önce | Beklenen sonra | Oracle | Kanıt |
|---|---|---|---|---|
| gun_sonu | Acik | tek satır Kapali; tx2 aynı `Id` + Kapali replay | §2.6, §4 | AVT `GunKapatAsync_EszamanliIkiKapanis_TekKazananDigeriReplay` |
| Kapanış yan etkisi | — | tek kapanış etkisi (SayimFarki/vardiya kapanışı bir kez) | §2.6 | aynı test — `gun_sonu` sayısı 1 |
| Kilit semantiği | — | tx2 tx1 commit'ine dek döner (bekleme kanıtı) | §4 | aynı test — `Task.WhenAny` kontrolü |

### Negatif ve Failure

- `FarkOnayiBekliyor` durumunda `GunKapat` → `GUN_SONU_ONAY_GEREKLI`
  (AVT `GunKapatVeFarkOnayla_DurumBariyerleri`).

---

## Golden Scenario: GS-TBP-150-03 — Kapanış yarışı ve gün kilidi (GunKapat vs HareketYaz/KasaAcis)

### Amaç ve Risk

- Acceptance Criteria: `GunKapat` ile aynı kasaya hareket yazımı/vardiya
  açılışı yarışı — gün kilidi kazananı belirler; kaybeden kararlı kod
  alır, sessizce kapalı güne düşmez (sözleşme §4 bariyer 3, §2.6 adım 4).
- Korunan Invariant: INV-FIN (kapalı dönem bütünlüğü).
- Risk: HIGH — kapalı güne yazım, dönem mutabakatını geçersiz kılar.
- Oracle Kaynağı: sözleşme §2.6 adım 4, §4 bariyer 3.

### Given

- Tenant/Scope: `gun_sonu` satırı `Acik` (commit'li); kapanan tx
  commit'siz bekletiliyor.
- Actor: kapanış operatörü + eşzamanlı kasa yazarı.

### When

tx1 `GunKapat` (commit'siz); tx2 aynı güne `kasa_hareket` INSERT veya
vardiya açılışı — trigger `gun_sonu` satırını FOR UPDATE kilitler,
tx1'i bekler; tx1 commit'ler.

### Then — etki matrisi

| Boyut | Önce | Beklenen sonra | Oracle | Kanıt |
|---|---|---|---|---|
| Hareket yazımı | — | tx1 commit'ine dek bekler → `GUN_KAPALI` (PostgresException) | §2.6 adım 4 | AVT `GunKilit_KapanisYarisi_KilitBeklerVeCommitSonrasiReddeder` |
| Vardiya açılışı | — | kapalı güne açılan vardiya → `GUN_KAPALI` trigger ret'i | §2.6 adım 4 | AVT `GunKilit_KapaliGuneHareketVeVardiya_GunKapaliReddeder` |
| Kasa açılış yarışı | — | `KasaAcis` eşzamanlı aynı anahtar → kazananın vardiyası replay | §4 | AVT `KasaAcisAsync_EszamanliAyniAnahtar_KazananinVardiyasiReplayEdilir`, `KasaAcisAsync_EszamanliFarkliIcerik_TekKazananDigeriConflict` |
| Değişmemesi gereken | — | kapalı gün ledger'ı değişmez; kısmi etki yok | §4 | aynı testler |

### Negatif ve Failure

- Kapalı güne hareket/vardiya → `GUN_KAPALI`; satır yazılmaz.
- Farklı içerikli eşzamanlı `KasaAcis` → `IDEMPOTENCY_CONFLICT`.

---

## Golden Scenario: GS-TBP-150-04 — Sayım-onay durum bariyeri (FarkOnayla yalnız FarkOnayiBekliyor'da)

### Amaç ve Risk

- Acceptance Criteria: sayım onayı yalnız `FarkOnayiBekliyor` durumunda
  geçerlidir; durum bariyerini geçmiş çağrı replay'dir — geçersiz
  geçişte kısmi etki yok (sözleşme §4 bariyer 4, §2.6 adım 3).
- Korunan Invariant: durum makinesi tek-yönlülüğü, FARK_ONAY_YETKI
  (onaylayan ≠ sayımcı).
- Risk: HIGH — onaysız farklı kapanış kasa mutabakatını atlar.
- Oracle Kaynağı: sözleşme §2.6 adım 3, §4 bariyer 4.

### Given

- Tenant/Scope: fark politikası açık (`gun_sonu_fark_onayi_zorunlu`);
  sayım farkı ≠ 0 → `FarkOnayiBekliyor`.
- Actor: sayımcı + ayrı onaylayıcı.

### When

Sıra: `SayimYaz(≠0)` → `FarkOnayla(sayımcı)` ret →
`FarkOnayla(onaylayıcı)` → `GunKapat`; her adımda replay.

### Then — etki matrisi

| Boyut | Önce | Beklenen sonra | Oracle | Kanıt |
|---|---|---|---|---|
| Durum geçişi | Acik | Acik→FarkOnayiBekliyor→Kapali tek yönlü | §2.6 | AVT `SayimVeOnay_FarkOnayiZorunlu_ZincirVeDefter` |
| FARK_ONAY_YETKI | — | sayımcı kendi farkını onaylayamaz | §2.6 | aynı test + `GunKapatVeFarkOnayla_DurumBariyerleri` |
| Durum bariyeri | — | Acik'ta FarkOnayla → `GUN_SONU_DURUM`; Kapali'da çağrılar replay/ret | §4 | AVT `GunKapatVeFarkOnayla_DurumBariyerleri`, `SayimYazAsync_ReplayConflictVeKapaliGunKurallari` |
| Write-once | — | `gun_sonu` trigger'ı sayim/beklenen/fark alanlarının üzerine yazımı ret'ler | §2.7 | AVT `GunSonuKilit_KapaliKayitVeWriteOnceAlanlariKorur` |

### Negatif ve Failure

- Sayım yokken `GunKapat`/`FarkOnayla` → `GUN_SONU_YOK`.
- Ayar satırı yokken `SayimYaz` → `GUN_SONU_YETKI` (fail-closed).

---

## Golden Scenario: GS-TBP-150-05 — Reconciliation (projection drift tespiti ve onarımı)

### Amaç ve Risk

- Acceptance Criteria: `KasaCariRaporUyumlastirici` ledger'dan bağımsız
  hesaplar, projection'la kıyaslar, her çalışmada `rapor_uyum`'a iz
  bırakır; drift `onar=true` ile rebuild'le onarılır ve iz kanıtlanır
  (sözleşme §2.8, §6 TBP-149/150 satırları).
- Korunan Invariant: INV-AUD (audit bütünlüğü), projection
  authoritative-değil kuralı.
- Risk: HIGH — sessiz drift, raporların ledger'la çelişmesi demektir.
- Oracle Kaynağı: sözleşme §2.8, §4 (drift sessizce düzeltilemez).

### Given

- Tenant/Scope: kasa_hareket + gun_sonu + cari_hareket verili sahne;
  projection'lar trigger'la dolu.
- Actor: reconciliation işi/operatörü.

### When

1. Uyum (driftsiz) → `drift_var=false` kaydı.
2. Projection'da yapay drift (trigger kapatılıp bozulan satır + hayalet
   satır) → uyum `drift_var=true` + `onar=true` → rebuild onarır.
3. Rebuild determinizmi — aynı ledger aynı görüntü.

### Then — etki matrisi

| Boyut | Önce | Beklenen sonra | Oracle | Kanıt |
|---|---|---|---|---|
| Uyum kaydı | yok | her çalışmada append-only `rapor_uyum` satırı | §2.8 | KRU `Uyum_DriftsizLedgerlaUyumlu_KayitYazarDriftYok`, `Uyum_DriftiTespitEder_OnarimRebuildIleDuzeltir` |
| Drift tespiti | bozuk projection | fark listesi (satir yok/var, alan uyumsuzlukları, timestamp drift) | §2.8 | aynı test + `Kisit_DogrudanRaporYazimi_TutarsizDegerleReddedilir` |
| Onarım | drift | `onarildi=true`; rebuild sonrası projection = ledger | §2.8 | aynı test |
| Rebuild determinizmi | — | iki rebuild aynı `RaporGoruntusu` üretir | §2.8 | KRU `Rebuild_AyniLedgerdanAyniProjectionIkiKezUretir` |
| Backfill | tarihsel ledger | migration sonunda projection dolu | §2.8 | KRU `UygulaAsync_TarihselKayitli_MigrationBackfillDoldurur` |
| denetim_iz | — | kaynak yazımlar append-only iz bırakır; UPDATE/DELETE ret | §2.8 | KRU `DenetimIz_KaynakYazimVeGuncelleme_IzUretirVeAppendOnlyKalir` |

### Negatif ve Failure

- Geçersiz kaynak → `ArgumentException` (tx öncesi doğrulama).
- Direct-write guard: derinlik-0 yazımı ancak ledger-türetilmiş değerle
  geçer; aksi ret.

---

## Kanıt özeti

| GS | Testler | Durum |
|---|---|---|
| GS-TBP-150-01 | AVT `TahsilatYazAsync_ReplayAyniBelgeNo_ConflictFarkliIcerik`, `TahsilatYazAsync_EszamanliAyniAnahtar_KazananinMakbuzuReplayEdilir` | PASS |
| GS-TBP-150-02 | AVT `GunKapatAsync_EszamanliIkiKapanis_TekKazananDigeriReplay` (yeni) | PASS |
| GS-TBP-150-03 | AVT `GunKilit_KapanisYarisi_KilitBeklerVeCommitSonrasiReddeder`, `GunKilit_KapaliGuneHareketVeVardiya_GunKapaliReddeder`, `KasaAcisAsync_Eszamanli*` | PASS |
| GS-TBP-150-04 | AVT `SayimVeOnay_FarkOnayiZorunlu_ZincirVeDefter`, `GunKapatVeFarkOnayla_DurumBariyerleri`, `SayimYazAsync_ReplayConflictVeKapaliGunKurallari`, `GunSonuKilit_KapaliKayitVeWriteOnceAlanlariKorur` | PASS |
| GS-TBP-150-05 | KRU `Uyum_DriftsizLedgerlaUyumlu_KayitYazarDriftYok`, `Uyum_DriftiTespitEder_OnarimRebuildIleDuzeltir`, `Uyum_TespitOnarmazsaProjectionDegismez`, `Rebuild_AyniLedgerdanAyniProjectionIkiKezUretir`, `Rebuild_HareketsizGunSonu_SatiriVeSnapshotKorur`, `UygulaAsync_TarihselKayitli_MigrationBackfillDoldurur`, `Uyum_GecersizKaynak_ArgumentHatasiVerir`, `DenetimIz_KaynakYazimVeGuncelleme_IzUretirVeAppendOnlyKalir`, `Kisit_DogrudanRaporYazimi_TutarsizDegerleReddedilir` | PASS |
