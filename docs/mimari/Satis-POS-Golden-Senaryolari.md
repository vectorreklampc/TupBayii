# Satış ve POS Golden Senaryoları (TBP-127)

Bu belge, `TupBayiProje_Test_Oracle_ve_Golden_Scenario_Standardi.md` §10
şablonuyla P09 satış/POS dikey diliminin normatif Golden Scenario
kayıtlarıdır. Jira erişilemez olduğundan (2026-12-10 kararı) senaryolar
`todo.md` SOT kuralı gereği burada tutulur; senaryo kimlikleri
`GS-TBP-127-<sıra>` kararlılığındadır.

Oracle kaynakları:

- `docs/mimari/Satis-POS-Transaction-Contract-ve-Sahiplik-Sozlesmesi.md`
  (SOT-SAL-001/002; §2.3 tek commit sınırı, §2.6 idempotency, §3
  reversal/iptal, §4 yetki)
- `docs/standartlar/TupBayiProje_Global_Invariantlar.md`
  (INV-STK-*, INV-FIN-*)
- Figma `7:609` (ödeme/tamamlama), `8:169` (yetersiz stok), `8:211`
  (kredi limiti) — yalnız UI görünümü; business kural üretmez.

Kanıt eşlemesindeki test adları
`backend/tests/Entegrasyon/TupBayiProje.EntegrasyonTests/SatisVeritabaniTests.cs`
(`SVT` kısaltması) ve `SatisApiEntegrasyonTests.cs` (`SAT` kısaltması)
içindedir. Senaryolardaki fiyat/bakiye değerleri yalnız test
fixture'ıdır; üretim fiyatı veya kuralı tanımlamaz.

---

## Golden Scenario: GS-TBP-127-01 — Kanonik POS satışı (dolu + boş iade + depozito + parçalı ödeme)

### Amaç ve Risk

- Acceptance Criteria: P09 POS satış dilimi uçtan uca tek transaction'da
  satış belgesi, stok teslim/iade hareketleri, depozito emaneti ve cari
  posting üretir (todo.md P09; sözleşme §2.3 adım 1-7).
- Korunan Invariant: INV-STK (movement ledger otoritesi, FULL/EMPTY
  ayrımı), INV-FIN (atomik finansal etki), INV-TEN (tenant bağlamı).
- Risk: HIGH — para, stok ve belge aynı commit'te; kısmi etki sessiz
  veri bozulmasıdır.
- Oracle Kaynağı: SOT-SAL-001 §2.3-2.6, SOT-CYL-003.

### Given

- Tenant/Scope: doğrulanmış tenant bağlamı; isletme `Bayii`.
- Actor: POS operatörü (TenantOturumuPolitikasi).
- Başlangıç State/Version: satış tablosu boş; belge sayacı SAT/2026 = 0.
- Stok: araç lokasyonunda 5 Dolu `12 kg Ev Tüpü (Aygaz)`; müşteri
  lokasyonunda 0; tedarik+kabul hareketleri fixture kurulumunda yazılmış.
- Finans: müşteri cari bakiyesi 0,00; para birimi TRY, scale 2.
- Zaman: `2026-12-19T14:00:00Z` (sabit `Simdi`).
- Idempotency: `satis-gs01` (istemci üretimli UUID).

### When

`completeSale` — `kalemler=[{tupTuruId, miktar:2, bosIadeMiktari:1,
birimFiyat:500.00, depozitoBirimTutari:50.00}]`, `odemeler=[Nakit 600.00,
Cari 450.00]`, `aracLokasyonId`, `musteriLokasyonId` tek istekte.

### Then — etki matrisi

| Boyut | Önce | Beklenen sonra | Oracle | Kanıt |
|---|---|---|---|---|
| Domain state | 0 satış | 1 satış `Tamamlandi`, `belgeNo=SAT-2026-000001`, `genelToplam=1050.00` (2×500 − 0 + 50) | §2.3 | SVT `TamamlaAsync_UctanUca_TekCommitteSatisBelgeVeTeslimYazar`, `TamamlaAsync_DepozitoluSatis_EmanetVeDepozitoToplamiYazar` |
| Stok/movement | araç 5 Dolu / müşteri 0 | `AractanMusteriyeTeslim` 2 (`satis:{id}:1`) + `MusteridenBosAlim` 1 (`satis:{id}:1:iade`); araç 3 Dolu + 1 Bos, müşteri 1 Dolu | §2.3 adım 2 | SVT `TamamlaAsync_BosIadeliKalem_IadeHareketiVeBakiyeleriYazar` |
| Cari | 0 | Borç 1050.00 + Tahsilat 600.00 (Nakit ayağı); net cari 450.00 | §2.4 | SVT `TamamlaAsync_MusteriliSatis_BrutBorcVeTahsilatSatirlariYazar`, `TamamlaAsync_DepozitoluSatis_EmanetVeDepozitoToplamiYazar` |
| Payment | yok | `satis_odeme` 2 satır, toplam = genel toplam 1050.00 | §2.4 | SVT `TamamlaAsync_UctanUca_TekCommitteSatisBelgeVeTeslimYazar` (2 ödeme satırı), `TamamlaAsync_DepozitoluSatis_EmanetVeDepozitoToplamiYazar` |
| Emanet | yok | 1 `MusteriTupEmaneti` Aktif, `depozitoBirimTutari=50.00` | SOT-CYL-003 | SVT `TamamlaAsync_DepozitoluSatis_EmanetVeDepozitoToplamiYazar`, `TamamlaAsync_DepozitosuzMusteriliSatis_EmanetKaydiAcilir` |
| Outbox/event | N/A — satış slice'ında event henüz yok | N/A | §5 defer | — |
| Audit | N/A — tenant business audit hedefi kararsız (CLAUDE.md §11) | N/A | §5 defer | — |
| API sonucu | — | 201, `belgeNo`, `genelToplam`, `kalemler`, `odemeler`; GET detay aynı döner | openapi | SAT `SatisTamamlama_GecerliIstek_201BelgeVeDetayGetirilebilir` |
| Observability | N/A | N/A — telemetry ayrı iş paketi | — | — |

### Negatif ve Failure

- Boş iade satış adedini aşarsa domain reddeder (`ck_skalem_bos_sinir`
  DB savunması ayrıca kanıtlı) — hiçbir iz kalmaz: SVT
  `TamamlaAsync_BosIadeSatisAdediniAsarsa_DomainReddeder`.
- Ödeme satırları toplamı genel toplamı karşılamazsa
  `SATIS_ODEME`/422 — SAT `SatisTamamlama_OdemeToplamiUyusmaz_422SatisOdeme`.
- Depozitolu satış müşterisizse `SATIS_DEPOZITO` rollback — SVT
  `TamamlaAsync_DepozitoMusterisiz_SatisDepozitoHatasiylaRollbackOlur`.

### Concurrency ve Idempotency

GS-03/GS-04'e bakınız.

### Hassasiyet

- Currency/Scale: TRY, decimal(2); tam eşitlik, tolerans yok.
- Timezone/Clock: UTC `simdi` snapshot'ı; belge no `SAT-YYYY-NNNNNN`.
- Order: kalem/ödeme `sira` alanıyla deterministik.

---

## Golden Scenario: GS-TBP-127-02 — Atomik rollback (yetersiz stok)

### Amaç ve Risk

- Acceptance Criteria: tek commit sınırı — başarısızlıkta sıfır kısmi
  etki (sözleşme §2.3; INV-FIN).
- Risk: HIGH — kısmi commit = ledger/state ayrışması.
- Oracle Kaynağı: SOT-SAL-001 §2.3, INV-STK negatif stok yasağı.

### Given

- GS-01 fikstürü; araçta **2** Dolu.
- Idempotency: `satis-gs02`.

### When

`completeSale` — `miktar:5`, `Nakit 2500.00`.

### Then — etki matrisi

| Boyut | Önce | Beklenen sonra | Oracle | Kanıt |
|---|---|---|---|---|
| Domain state | 0 satış | 0 satış/kalem/ödeme satırı | §2.3 | SVT `TamamlaAsync_YetersizStok_TekIzBirakmadanRollbackOlur` |
| Stok/movement | araç 2 Dolu | 2 Dolu; 0 teslim hareketi | INV-STK | SVT `TamamlaAsync_YetersizStok_TekIzBirakmadanRollbackOlur` |
| Belge sayacı | 0 | 0 — rollback'te numara yanmaz | §2.3 | SVT `TamamlaAsync_YetersizStok_TekIzBirakmadanRollbackOlur` |
| Cari | 0 | 0 kayıt | §2.4 | SVT `TamamlaAsync_YetersizStok_TekIzBirakmadanRollbackOlur` |
| API sonucu | — | 422 `STOK_YETERSIZ`, satış izi yok | openapi | SAT `SatisTamamlama_YetersizStok_422StokYetersizVeIziYok` |

### Negatif ve Failure

Hata noktası: `ck_bakiye_miktar` (23514) — hareket yazımında; tüm tx
geri alınır.

### Concurrency ve Idempotency

Aynı anahtarla retry: reddedilen istek kayıt üretmediğinden yeni deneme
bağımsız işlenir.

### Hassasiyet

GS-01 ile aynı.

---

## Golden Scenario: GS-TBP-127-03 — Idempotency replay ve conflict

### Amaç ve Risk

- Acceptance Criteria: aynı anahtar + aynı istek tek mantıksal sonuç;
  aynı anahtar + farklı istek kararlı `IDEMPOTENCY_CONFLICT` (INV-FIN;
  sözleşme §2.6).
- Risk: HIGH — ağ retry'i çift satış/stok düşümü üretebilir.
- Oracle Kaynağı: §2.6, CLAUDE.md §9.

### Given

- GS-01 fikstürü, araç 10 Dolu.
- İlk `completeSale` commit'lenmiş: `satis-gs03`, 2×500 Nakit 1000.

### When

1. Aynı istek aynı anahtarla tekrarlanır (servis ve HTTP katmanı).
2. Farklı istek (`miktar:3`) aynı anahtarla gönderilir.
3. Header'sız completeSale isteği gönderilir.

### Then

| Eylem | Beklenen | Kanıt |
|---|---|---|
| Replay (servis) | aynı `Satis` döner; satış/hareket/sayac/cari cardinality 1 | SVT `TamamlaAsync_AyniAnahtarAyniIstek_MevcutSatisiReplayEder` |
| Replay (HTTP) | 201 aynı `belgeNo`; tek kayıt | SAT `SatisTamamlama_AyniAnahtarAyniIstek_ReplayVeTekKayit` |
| Conflict (servis) | `SATIS_IDEMPOTENCY_CONFLICT` | SVT `TamamlaAsync_AyniAnahtarFarkliIstek_KararliConflictVerir` |
| Conflict (HTTP) | 409 `IDEMPOTENCY_CONFLICT` | SAT `SatisTamamlama_AyniAnahtarFarkliIstek_409IdempotencyConflict` |
| Key eksik | 400 | SAT `SatisTamamlama_IdempotencyAnahtariYoksa_400` |
| UI anahtar üretimi | istemci-üretimli UUID, istekte taşınır | `pos_ekrani_test.dart` satış testi |

### Hassasiyet

`istek_ozeti` SHA-256 özeti payload determinizmine bağlıdır; alan
sırası sözleşmede sabit.

---

## Golden Scenario: GS-TBP-127-04 — Eşzamanlılık yarışları (gerçek paralel)

### Amaç ve Risk

- Acceptance Criteria: paylaşılan kaynaklarda (son stok, aynı taslak,
  aynı orijinal satış) deterministik tek kazanan; sessiz
  last-write-wins yok (CLAUDE.md §9; GS standardı §9.3 gerçek paralel
  yürütme şartı).
- Risk: HIGH — yarışta çift stok düşümü veya çift reversal.
- Oracle Kaynağı: SOT-SAL-001 §2.3/§3, INV-STK/INV-FIN.

### Yarış matrisi

| # | Given | Eşzamanlı eylem | Beklenen son | Kanıt |
|---|---|---|---|---|
| 04a | Araç 1 Dolu | 2 farklı anahtarla 1'er adet `completeSale` | tam 1 commit; kaybeden `ck_bakiye_miktar` rollback; araç 0, müşteri 1, 1 teslim hareketi, sayaç 1 | SVT `TamamlaAsync_FarkliAnahtarSonStokYarisi_TekKazanan` |
| 04b | 1 `Taslak` satış | 2 eşzamanlı `TaslagiTamamlaAsync` | 1 `Tamamlandi` + `SATIS_DURUM` red; tek hareket + 2 cari satır | SVT `TaslagiTamamlaAsync_EszamanliIkiCagri_TekTamamlanma` |
| 04c | Boş | 2 eşzamanlı **aynı anahtarlı** `completeSale` | kaybeden unique claim'de bloklanıp kazananı replay eder; 1 satış, 0 hareket kaybedenden, sayaç 1 | SVT `TamamlaAsync_EszamanliAyniAnahtar_KaybedenKazananiReplayEder` |
| 04d | 1 `Tamamlandi` satış | 2 eşzamanlı `TersSatisOlustur` | tek reversal belgesi; kaybeden replay/ret | SVT `TersSatisOlusturAsync_EszamanliIkiCagri_TekReversalUretir` |
| 04e | 1 `Tamamlandi` satış | 1 `IptalEt` + 1 `TersSatisOlustur` yarışı | tek kazanan (durum `Iptal` **xor** `Ters`); tek ters-etki seti (1 `TersKayit` stok + 2 ters cari) | SVT `IptalVeTers_Eszamanli_TekKazananTekTersEtkiUretir` |

### Then — tüm yarışlarda ortak

- Commit'lenen etki seti cardinality exact; kaybeden hiçbir ledger
  satırı yazmaz.
- Final `stok_bakiye` değerleri negatif değildir (`ck_bakiye_miktar`).
- `belge_numara_sayaci` yalnız kazanan kadar artar.

### Hassasiyet

Yarış sırası deterministik değildir; yalnız kazanan-sayısı, final
state ve cardinality oracle'ıdır (GS standardı §9.3).

---

## Golden Scenario: GS-TBP-127-05 — Reversal ve iptal (SOT-SAL-002)

### Amaç ve Risk

- Acceptance Criteria: reversal kendi `SAT-YYYY-NNNNNN` belgesiyle
  `Tamamlandi` doğar, orijinal `Ters`'e geçer; iptal aynı ters etkileri
  reversal belgesi üretmeden yazar; `ters_satis_id` tek aktif
  reversal'ı zorlar.
- Risk: HIGH — finansal düzeltme çift yazım veya izsiz silme
  üretebilir.
- Oracle Kaynağı: SOT-SAL-002 (sözleşme §3).

### Given

- GS-01 fikstürü; araç 5 Dolu, müşteride 1 Dolu (iade zinciri için).
- Commit'lenmiş orijinal: 2×500 + 1 boş iade + depozito 100,
  Nakit 1100, `SAT-2026-000001`.

### When

`reverseSale(orijinalId)` — tek command; taslak iptali ayrı varyant.

### Then — etki matrisi

| Boyut | Önce | Beklenen sonra | Oracle | Kanıt |
|---|---|---|---|---|
| Domain state | orijinal Tamamlandi | orijinal `Ters` + reversal `Tamamlandi` `SAT-2026-000002`, `ters_satis_id` çift yönlü bağ | §3 | SVT `TersSatisOlusturAsync_TamAkis_ReversalBelgeVeTersEtkilerYazar` |
| Stok/movement | teslim+iade | 2 `TersKayit` (`satis-ters:{orij}:1`, `:1:iade`); bakiyeler satış öncesine döner (araç 5D/0B, müşteri 1D/0B) | §3 | SVT aynı test |
| Cari | Borç 1100 + Tahsilat 1100 | +2 ters satır (Borç↔Alacak flip); net cari 0 | §3 | SVT aynı test |
| API sonucu | — | 201 reversal detayı; `GET /satislar/{orijinal}` `Ters` | openapi | SAT `SatisTers_ReversalBelgesiVeOrijinalTersOlur` |
| İptal varyantı | Tamamlandi | `Iptal` + aynı ters etkiler, reversal belgesi **yok** | §3 | SVT `IptalEtAsync_TamamlandiSatis_TersEtkilerVeIptalDurumuYazar`, SAT `SatisIptal_EtkileriGeriAlirVeReplay` |
| Taslak iptali | Taslak | `Iptal`, sıfır yan etki | §3 | SVT `IptalEtAsync_TaslakSatis_SadeceDurumDegisir` |
| Emanet | Aktif | Aktif kalır — yükümlülük ledger adedinden türemsel | §3 kararı | SVT reversal bakiye kanıtı |

### Negatif ve Failure

- `Taslak`/`Iptal` orijinalde reversal `SATIS_DURUM` — SVT
  `TersSatisOlusturAsync_TaslakVeyaIptalOrijinal_Reddeder`.
- Reversal replay'i aynı reversal'ı döndürür; ikinci etki yok — SVT
  `TersSatisOlusturAsync_TekrarCagri_AyniReversaliReplayEder`, `IptalEtAsync_TekrarCagri_IdempotentReplayIkinciEtkiUretmez`.

### Hassasiyet

Belge no sırası `SAT-2026-000001` → `SAT-2026-000002` exact;
`ters_satis_id` unique (`ux_satis_ters_tek`).

---

## Golden Scenario: GS-TBP-127-06 — Yetki ve limit reddi (failure yolları)

### Amaç ve Risk

- Acceptance Criteria: fiyat onayı politikası, kredi limiti ve
  cross-brand değişim kuralları fail-closed reddeder; red halinde
  sıfır kısmi etki.
- Risk: HIGH — yetkisiz fiyat/kredi kararı finansal sızıntı.
- Oracle Kaynağı: sözleşme §4, TBP-123/124 kararları, Figma `8:169`/`8:211`.

### Ret matrisi

| # | Given | Eylem | Beklenen | Kanıt |
|---|---|---|---|---|
| 06a | `fiyat_degisikligi_yonetici_onayi_zorunlu=true` | indirim veya override onaysız | `SATIS_FIYAT_YETKI` tam rollback (servis + P0001 trigger çift katman) | SVT `TamamlaAsync_IndirimOnaysizAyarAcik_SatisFiyatYetkiRollback`, `TamamlaAsync_FiyatOverrideOnaysiz_SatisFiyatYetkiRollback`, `Sema_Trigger_IndirimOnaysizTamamlama_P0001` |
| 06b | aynı | onaylı (`fiyatOnayKullaniciId`) | commit + onay snapshot | SVT `TamamlaAsync_IndirimliOnayli_GenelToplamVeKayitYazilir`, `TamamlaAsync_FiyatOverrideOnayli_CommitVeSnapshotYazilir` |
| 06c | kredi limiti aşımı + zorunlu | `completeSale` | `KREDI_LIMIT_ASIMI` tam rollback / 409 | SVT `TamamlaAsync_KrediLimitAsimi_PolitikaZorunluysaTamRollbackOlur`, SAT `SatisTamamlama_CariLimitAsimi_409KrediLimitAsimi` |
| 06d | `farkli_marka_degisimi_izinli=false` | çapraz marka iade | rollback `SATIS_DEGISIM` | SVT `TamamlaAsync_MarkaIzniKapali_CaprazTurKabuldeOlsaRollback`, `TamamlaAsync_CaprazTurMarkaKabuldeDegil_SatisDegisimRollback` |
| 06e | beltecsiz istek | herhangi satış ucu | 403 | SAT `SatisUclari_OperatorBelteci_403` |

### Concurrency ve Idempotency

Ret'ler kayıt üretmediğinden retry davranışı ilk denemeyle aynıdır.

### Hassasiyet

Hata kodları `UPPER_SNAKE_CASE` kararlı kümededir; HTTP eşlemesi
openapi `HATA_ZARFI` üzerinden.
