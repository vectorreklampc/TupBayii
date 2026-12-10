# tupbayi-review.md — Bağımsız İnceleme Kaydı

> Review'lar `ACCEPTED` veya `BLOCKED` olarak kaydedilir. WORK_DONE teslimdir,
> kabul değildir. İnceleme kanıtı: yeniden koşulan doğrulama + bulgu listesi.

## Format

```
### REVIEW | TBP-<no> | <tarih> | ACCEPTED/BLOCKED
- Kanıt: <yeniden koşulan komutlar + sonuçlar>
- Bulgular: <varsa; BLOCKED için somut, düzeltilebilir madde>
- Karar gerekçesi: ...
```

---

### REVIEW | TBP-249 | 2026-12-10 | ACCEPTED
- Kanıt: build 0/0, format temiz, Birim 30/30, Mimari 61/61, Entegrasyon 127/127
- Bulgular: teslim öncesi düzeltildi — stale admin-web client regen,
  eksik pubspec.lock `listen` girdisi
- Not: `feature/tbp-60`'in bu dalın ucundan dallandığı doğrulandı (merge sırası
  doğru uygulandı)

### REVIEW | TBP-60 | 2026-12-10 | ACCEPTED
- Kanıt: build 0/0, format temiz, Birim 30/30, Mimari 66/66, Entegrasyon 523/523
- Bulgular: main ile merge çakışmasız

### REVIEW | repo-model | 2026-12-10 | ACCEPTED
- Kapsam: Jira-bağımlı döngü → dosya-bazlı VectorPos modeli geçişi
- Kanıt: main branch protection kaldırıldı, PR #34/35/36/37 sırayla merge,
  `docs/status/` yapısı kuruldu
