# TupBayiProje Agent Kurallari

## Zorunlu Calisma Dongusu (Dosya-Bazli, Jira'siz)

Jira erisilemez durumdadir (2026-12-10 karari — VectorPos modeli). Is
gereksinimlerinin ve siradaki is seciminin Source of Truth'u repo dosyalaridir:

- `docs/status/tasks/todo.md` — is paketi sirasi, tekil durum, backlog
- `docs/status/tupbayi-driver.md` — uygulayici ajanin calisma dongusu ve
  dogrulama komutlari
- `docs/status/tupbayi-handoff.md` — teslim (WORK_DONE) ve soru (QUESTION)
  kayitlari
- `docs/status/tupbayi-review.md` — bagimsiz inceleme kaydi
  (`ACCEPTED` / `BLOCKED`); kabul kaniti GitHub PR onayi degil bu dosyadir

Her proje isine baslamadan, bir sonraki ise gecmeden ve herhangi bir dosyayi
degistirmeden once:

1. `docs/status/tupbayi-driver.md` ve `docs/status/tasks/todo.md`'yi oku.
2. Kullanici belirli bir ticket vermediyse `todo.md`'deki sirali,
   bagimliligi karsilanmis, faz GATE'i acik ilk `BACKLOG` paketini devral.
3. Paketin kabul kriterlerini (`Acceptance:`) ilgili normatif belge, kod ve
   testlerle karsilastir; isi bu sinirla yap.
4. Is tamamlaninca `tupbayi-handoff.md`'ye `WORK_DONE` yaz; inceleme
   `tupbayi-review.md`'ye kaydedilir; `todo.md` durumu guncellenir.

`docs/jira/TupBayiProje_Jira_Projesi.md` ve diger yerel ticket listeleri backlog
kaynağıdır; `todo.md` ile celisirse `todo.md` esas alinir ve celiski
`tupbayi-review.md`'ye yazilir. Gereksinim veya karar belirsizse tahminle
ilerleme; `QUESTION` kaydi ac, engeli bildir ve insan kararini iste.

## Worktree Konum Kurali

Yeni git worktree'leri yalnizca repository kokundeki `.worktrees/` dizini altinda acilir. `C:/Temp`, `Desktop` veya baska bir konuma worktree acilmaz. `.worktrees/` git tarafindan ignore edilir; worktree silindiginde dizini de birlikte kaldirilir.

## Soru Sorma Kurali

Kullaniciya soru sorulacagi zaman serbest metin yerine her zaman secenekli
(multiple-choice) soru sorulur. Seceneklerden biri onerilen cevap olarak
isaretlenir (or. "Onerilen:" etiketiyle); kullanici baska bir secenegi veya
serbest cevabi yine secebilir.
