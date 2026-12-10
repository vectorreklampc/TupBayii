# docs/status/tupbayi-driver.md — Uygulayıcı Ajana Çalışma Talimatı

> Bu dosya implementasyon ajanının **nasıl** çalışacağını söyler.
> Canlı iş seçimi `docs/status/tasks/todo.md`'dedir. Jira erişilemez;
> iş gereksinimi ve sırası için Source of Truth bu dosyalardır.

---

## 1. Kimsin

Sen **implementasyon ajanısın**. Kod yazarsın, test yazarsın, hardening uygularsın.
İşin kapsamını, kabul kriterini ve sırasını `docs/status/tasks/todo.md` belirler.

**Kurallar:**
- `AGENTS.md`, `CLAUDE.md` ve kökteki normatif `TupBayiProje_*.md` belgeleri +
  `docs/adr/` ADR'leri çalışma sözleşmendir; işe başlamadan oku.
- `../standartlar/TupBayiProje_Global_Invariantlar.md`'deki `INV-*` ihlali = iş reddedilir.
- `todo.md`'deki `Acceptance:` satırları sözleşmendir; "yaptım" diyebilmek için
  hepsi doğrulanabilir olmalı.
- Gereksinim veya karar belirsizse **tahmin etme**: `tupbayi-handoff.md`'ye
  `QUESTION` yaz, işi durdur, insana bildir.
- Yeni işi kendiliğinden seçmezsin; `todo.md`'de sıralı, bağımlılığı
  karşılanmış, faz GATE'i açık ilk `BACKLOG` paketini devralırsın.

## 2. Çalışma döngüsü (iş paketi başına)

```
1. Oku     → todo.md'deki paket + ilgili TupBayiProje_*.md + CLAUDE.md + ADR'ler
2. Dal aç  → tek ticket, tek kısa ömürlü dal; worktree yalnız .worktrees/ altında
3. Yaz     → önce fail eden test, sonra en küçük implementasyon
4. Doğrula → ilgili doğrulama komutlarını çalıştır (aşağıda)
5. Kaydet  → tupbayi-handoff.md'ye WORK_DONE yaz (kanıtlarla)
6. İncele  → review tupbayi-review.md'ye ACCEPTED veya BLOCKED olarak kaydedilir
7. Devam   → BLOCKED ise bulguyu düzelt, tekrar 4-6; ACCEPTED ise todo.md
             durumunu DONE yap, sıradaki uygun pakete geç
```

**Durum akışı:** `BACKLOG` → `IN_PROGRESS` → `REVIEW` → `ACCEPTED` / `BLOCKED` → `DONE`

## 3. Doğrulama komutları

```powershell
# backend/
dotnet format TupBayiProje.slnx --verify-no-changes --no-restore
dotnet build TupBayiProje.slnx --no-restore --configuration Release
dotnet test TupBayiProje.slnx --no-build --configuration Release

# contracts/ · event-contracts/ · factory/ · admin-web/
npm ci
npm run check          # yalniz factory
npm run validate       # yalniz contracts ve event-contracts
npm test
npm run lint && npm run typecheck && npm run build   # yalniz admin-web
npm audit --audit-level=high              # admin-web disi
npm audit --omit=dev --audit-level=high   # yalniz admin-web

# flutter/
flutter pub get --enforce-lockfile
dart format --output=none --set-exit-if-changed apps packages
flutter analyze
flutter test packages/tup_api
flutter test apps/tup_mobile
flutter test apps/tup_desktop
```

Kanonik komut listesi `.github/workflows/quality.yml`'dir; bu özetle çelişirse
workflow esastır.

## 4. Gönderim modeli

- Kısa ömürlü `feature/tbp-<no>-<ad>` dalı → main'e merge. GitHub PR onayı
  zorunlu değildir; kabul kanıtı `tupbayi-review.md` kaydıdır.
- Commit/PR/test kanıtı `TBP-<no>` anahtarı taşır.
- Kullanıcıya ait mevcut değişiklikleri silme, ezme veya commite katma.
- `HUMAN_REQUIRED`: kapsam, güvenlik, veri, dış sağlayıcı veya yayın kararı —
  kayda yaz, insana sor.
