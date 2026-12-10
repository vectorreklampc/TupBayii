# tupbayi-handoff.md — Teslim ve İletişim Kaydı

> Uygulayıcı ajan her iş paketi tesliminde `WORK_DONE` kaydı, durdurulmuş
> kararlarda `QUESTION` kaydı yazar. Yeni kayıtlar en alta eklenir.

## Format

```
### WORK_DONE | TBP-<no> | <tarih>
- Dal/commit: ...
- Kapsam: ...
- Acceptance kanıtı: <test adı + çıkış kodu + kanıt özeti>
- Çalıştırılan doğrulamalar: <komutlar + sonuçlar>
- Atlanan/koşamayan: ...
- Açık riskler / insan onayı gerekenler: ...
```

---

### WORK_DONE | TBP-249 | 2026-12-10
- Dal/commit: `feature/tbp-249-pilot-auth` → PR #35 merge
- Kapsam: Identity modülü (pilot kullanıcı + session kalıcılığı, login abuse
  kontrolleri), doğrulanmış session'dan tenant çözümleme (fail-closed),
  Flutter güvenli session çekirdeği + pilot login shell
- Acceptance kanıtı: BirimTests 30/30, MimariTests 61/61, EntegrasyonTests
  (Testcontainers Postgres) 127/127
- Doğrulamalar: `dotnet build` 0/0, `dotnet format --verify` temiz
- Ek düzeltmeler: regen admin-web client (MevcutOturum), pubspec.lock `listen`

### WORK_DONE | TBP-60 | 2026-12-10
- Dal/commit: `feature/tbp-60-metadata-secret` → PR #37 merge
- Kapsam: OpenBao entegrasyonu (AppRole giriş, wrapped secret-id teslimi,
  tenant secret okuyucu), compose.openbao.yaml, Dockerfile.api/operator,
  Flutter tup_auth paketi
- Acceptance kanıtı: BirimTests 30/30, MimariTests 66/66, EntegrasyonTests
  523/523

### WORK_DONE | infra | 2026-12-10
- Kapsam: main koruması kaldırıldı (VectorPos modeli), CI güvenlik kapıları
  onarıldı (braces istisnası + undici + next 16.5.1), PR #36 merge
- Kayıt: bu status dosya seti oluşturuldu (driver/todo/handoff/review)
