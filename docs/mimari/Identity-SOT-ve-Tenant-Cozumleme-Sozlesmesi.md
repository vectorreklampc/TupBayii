# Identity Source of Truth ve Tenant Çözümleme Sözleşmesi

**Jira:** `TBP-74`
**Durum:** Önerildi — implementasyon kanıtları mevcut (bkz. §6); Codex/insan onayı bekliyor
**Normatif dayanaklar:** ADR-001, ADR-002, ADR-015, `INV-TEN-001`–`004`, `INV-GOV`,
`../standartlar/TupBayiProje_Source_of_Truth_ve_Domain_Ownership.md` (`SOT-IDN-001`),
`Master-DB-Sema-Sozlesmesi.md`, `../../contracts/openapi.json` (`oturumlar` operasyonları)

Bu belge Identity domain'inin authoritative kapsamını ve doğrulanmış kimlikten tenant
bağlamının nasıl türetildiğini kapalı bir sözleşme olarak tanımlar. Yeni business rule
getirmez; mevcut SOT kayıtlarını, TBP-249 yorum 11167 kararını ve koşan implementasyonu
bağlar.

## 1. Identity source of truth kapsamı

`SOT-IDN-001` uyarınca Identity'nin sahibi olduğu authoritative state:

| Veri | Entity | Tablo (master) | Not |
|---|---|---|---|
| Kullanıcı kimliği | `Kullanici` | `kullanici` | `kullanici_adi` küresel tekildir; login tenant değeri almaz |
| Credential | `Kullanici.ParolaOzeti` | `kullanici.parola_ozeti` | Yalnız tuzlu hash; düz parola hiçbir yerde tutulmaz |
| R0.1 kullanıcı–tenant bağı | `Kullanici.TenantId` | `kullanici.tenant_id` | Tek tenant bağı; çoklu üyelik entity'si yok (§5) |
| Session/revoke state | `KullaniciOturumu` | `kullanici_oturumu` | Belirteç yalnız özet olarak; iptal ilk zamanı korur |
| Login koruması | `Kullanici` kilit alanları | `kullanici` | `AzamiBasarisizGiris` = 5, `GirisKilidiSuresi` = 15 dk |
| Kullanıcı revoke | `Kullanici.PasiflestirmeZamani` | `kullanici` | İlk zaman korunur; pasifleştirme tüm açık oturumları kapatır (TBP-79) |

Identity dışında hiçbir modül session oluşturamaz, iptal edemez veya revoke state
yazamaz (SOT §son: "Identity dışından session/revoke state değiştirmek" yasak).

## 2. Tenant çözümleme zinciri

Request tenant bağlamı yalnız şu kapalı zincirle üretilir; her halka tek sahiplidir:

```text
HTTP Bearer belirteci
  -> OturumServisi.DogrulaAsync            (Identity.Altyapi)
       belirteç özeti + süre + iptal kontrolü; kullanıcıya join'lenir
  -> DogrulanmisOturum                      (Identity.Sozlesmeler; internal ctor)
       OturumId + KullaniciId + TenantId + SonaErmeZamani
  -> OturumTenantBaglamiCozucusu.CozAsync  (Tenancy.Altyapi)
       TenantId'yi Master'daki tenant kaydıyla doğrular
  -> DogrulanmisTenantBaglami              (Tenancy.Sozlesmeler; internal ctor)
       modüllerin aldığı tek tenant authority tipi
```

1. `DogrulanmisOturum` ve `DogrulanmisTenantBaglami` `internal` constructor'ludur;
   istemciden veya başka modülden üretilemez (TBP-249 yorum 11167).
2. İstemcinin `TenantId`, header, query, body veya connection string beyanı bu zincire
   hiçbir noktada girmez (`OturumTenantBaglamiCozucusu` yorumu, INV-TEN-001).
3. Zincirin herhangi bir halkası `null` dönerse işlem fail-closed reddedilir;
   "tenant çözülemedi ama devam" diye bir yol yoktur (INV-TEN-003).
4. `OturumServisi.DogrulaAsync` tenant kaydının varlığını denetlemez; bu yalnız
   Tenancy resolver'ının görevidir. Login sırasında ise
   `ITenantKaydiDogrulayici.TenantKaydiVarMiAsync` ile tenant kaydı doğrulanır —
   var olmayan tenant'a bağlı kullanıcı girişi açamaz.
5. `DogrulanmisTenantBaglami`'nin dışarıdan üretilebilen paralel karşılığı
   tanımlanmaz; `SentetikTenantBaglamiCozucu` yalnız `Uygulama` katmanındaki
   test/devir kapsamındadır, request yolunda kullanılmaz.
6. Yetkilendirilmiş uçlar tenant bağlamını yalnız
   `OturumKimlikDogrulamaIsleyicisi.TenantBaglami(baglam)` (feature üzerinden)
   okur; özellik yoksa erişici fail-fast fırlatır (TBP-76).

## 3. Session ve belirteç kuralları

- Belirteç `POST /api/v1/oturumlar` (`login`) ile üretilir; `security: []` —
  login'in kendisi anonimdir; kullanıcı adı + parola gövdedir.
- `GET`/`DELETE /api/v1/oturumlar/mevcut` `bearerAuth` gerektirir; belirteç
  base64url, sabit uzunluk ve yalnız `BelirtecOzeti` karşılaştırmasıyla doğrulanır
  (düz belirteç depolanmaz, loglanmaz).
- Oturum iptali ilk `IptalZamani`'nı korur; tekrar çağrı ek etki üretmez
  (idempotent). Süresi dolmuş veya iptal edilmiş oturum `DogrulaAsync`'te
  `null` döner — ayırt edici hata kodu istemciye dönmez.
- Pilot kapsamında yalnız çağıranın kendi oturumu sonlandırılabilir; başka
  kullanıcı/tenant oturumlarına erişim yoktur.
- Kullanıcı revoke yayılımı (TBP-79): `OturumServisi.KullaniciPasiflestirAsync`
  pasifleştirme ve açık tüm oturumların fiziksel iptalini tek işlemde yapar;
  `DogrulaAsync` ayrıca `pasiflestirme_zamani` filtresi taşır — eşzamanlı
  açılmış oturumlar da reddedilir. Pasif kullanıcı login'de genel 401 alır.
  Cihaz revoke yarısı Licensing `Cihaz` entity'si ve oturum–cihaz bağı
  gerektirir; TBP-81 + P08'e ertelidir.

## 4. SaaS operatör oturumu (TBP-77)

- Control-plane kimliği `SaaSOperatoru` + `SaaSOperatoruOturumu`'dur; tenant
  `Kullanici` tablosundan ayrıdır ve hiçbir tenant bağlantı alanı taşımaz
  (2026-12-11 insan kararı — ayrı operatör kimliği).
- Giriş `POST /api/v1/operator-oturumlar` (`operatorLogin`, `security: []`);
  mevcut oturum `GET`/`DELETE /api/v1/operator-oturumlar/mevcut`. Login abuse
  kuralları kullanıcı oturumuyla aynıdır (atomik hak ayırma, sahte özet,
  5 deneme/15 dk kilit).
- Bearer zinciri: handler önce tenant oturumunu, bulamazsa operatör oturumunu
  dener; `DogrulanmisOperator` `HttpContext.Features`'a yazılır ve
  `OturumKimlikDogrulamaIsleyicisi.Operator(HttpContext)` fail-fast erişicisiyle
  okunur. Principal `oturum_tipi` claim'i taşır (`tenant` | `operator`).
- Politika ayrımı: tenant uçları `TenantOturumu`, control-plane uçları
  `OperatorOturumu` politikası ister; yanlış token tipi 401 değil `403
  FORBIDDEN` zarfı üretir. Operatör token'ı `DogrulanmisTenantBaglami`
  üretemez — özelliklerin hiçbiri yazılmaz, INV-TEN hava geçirmez kalır.
- Pasifleştirilen operatörün oturumları `DogrulaAsync`'te reddedilir;
  pasifleştirme tüm oturumları kapatır.

## 5. Login abuse koruması

- Ardışık `AzamiBasarisizGiris` (5) hatalı denemeden sonra `GirisKilidiSuresi`
  (15 dk) kilit; eşzamanlı hatalı denemeler kilidi korur — sıfırlama yalnız
  hesap hâlâ kilitliyken ertelenir.
- Parola doğrulaması bulunamayan kullanıcı için de sahte özetle çalıştırılır
  (`SahteParolaOzeti`) — kullanıcı varlığı zamanlamayla sızamaz.

## 5. Kapsam dışı (defer kayıtları)

| Konu | Durum | Gerekçe |
|---|---|---|
| Çoklu kullanıcı–tenant üyeliği | Kapalı | R0.1 pilotta tek `tenant_id`; SOT §Identity ve Tenancy notu TBP-62'nin tam üyelik kapsamını tamamlanmış saymaz |
| Tenant tarafı kullanıcı–rol–şube ataması | Tenant Ops (P06) | `SOT-OPS-003`; tenant tarafı rol modeli ayrı contract'tır |
| Şube/depo scope | TBP-78 | Ayrı contract |
| Operatör yetkilendirme grupları (okuma/yazma ayrımı) | TBP-69 devamı | Pilot: tek operatör rolü; provisioning uçları contract'ta bekliyor |
| Cihaz bağlama/revoke yayılımı | TBP-79/81 | Session revoke Identity'dedir; cihaz Licensing'dedir |
| Desktop/mobile secure storage | TBP-81 | İstemci tarafı |

## 6. Doğrulama

| Kural | Kanıt |
|---|---|
| İç ctor / üretilemez authority | `MimariKuralMotoru` katman kuralları; `internal` ctor tanımı |
| Client tenant beyanı reddi | `TenantBaglantiCozucusu`/`OturumTenantBaglamiCozucusu` testleri; `INV-TEN` Mimari testleri |
| Belirteç özetli saklanır | `KullaniciOturumu.BelirtecOzetiHesapla` + `kullanici_oturumu` şeması |
| Kilit + sahte özet | `OturumServisi` birim/entegrasyon testleri (`IdentityGirisKilidi` migration) |
| Login'de tenant kaydı zorunlu | `ITenantKaydiDogrulayici` çağrısı `OturumServisi` login akışında |
| Contract | `contracts/openapi.json` `oturumlar` operasyonları + generated client |

Bu sözleşmeye aykırı genişletme (ör. istemciye tenant seçim alanı açmak,
`DogrulanmisTenantBaglami`'yi public ctor'la üretmek) `BLOCKED` sonucudur.
