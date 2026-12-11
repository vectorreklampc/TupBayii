import { spawnSync } from "node:child_process";
import { isAbsolute } from "node:path";
import { DatabaseSync } from "node:sqlite";

import {
  GUVENLI_DEGER_BICIMLERI,
  izinListesiDisiAlaniBul,
} from "./gozlemlenebilirlik.mjs";

// Test kosusu ve Codex review sonucu icin depoda authoritative, commit'e bagli
// bir kanit kaynagi yoktur; cagiranin PASS/APPROVE beyani kaniti dogrulamaz.
// Bu nedenle "dogrulanmis" durum ve uygulanabilir oneri bilincli olarak yoktur;
// kaynak TBP-38 ve ayri Jira karariyla gelmeden eklenmez.
export const DENEYIM_DURUMLARI = Object.freeze({
  KANIT_DOGRULANMADI: "KANIT_DOGRULANMADI",
  GECERSIZ_KILINDI: "GECERSIZ_KILINDI",
});

export const ONERI_DURUMLARI = Object.freeze({
  KANIT_DOGRULANMADI: "KANIT_DOGRULANMADI",
  YENIDEN_DOGRULANMALI: "YENIDEN_DOGRULANMALI",
  GUNCELLIK_DOGRULANAMADI: "GUNCELLIK_DOGRULANAMADI",
  UST_KURAL_KONTROLU_GEREKLI: "UST_KURAL_KONTROLU_GEREKLI",
  UYGULANAMAZ: "UYGULANAMAZ",
});

const { JIRA_KIMLIGI } = GUVENLI_DEGER_BICIMLERI;
// Bicim veya depoda bulunma bir degerin sir olmadigini kanitlamaz (ornek:
// GIZLIPAROLA). Bu nedenle kalici ve ciktiya donen hicbir alan cagiranin serbest
// harfini tasimaz: kimlikler yalniz rakamli yapidir, kodlar ve INV/SOT kimlikleri
// asagidaki sonlu sozlukten gelir. Sozluk kod review'u ile denetlenir; yeni deger
// ayri Jira kaydiyla eklenir.
const DENEYIM_KIMLIGI = /^DENEYIM-TBP-[1-9][0-9]*-[0-9]{1,6}$/;
const CODEX_REVIEW_KIMLIGI = /^REVIEW-TBP-[1-9][0-9]*-[0-9]{1,12}$/;
const TEST_KIMLIGI = /^TEST-TBP-[1-9][0-9]*-[0-9]{1,6}$/;
// TupBayiProje_Global_Invariantlar.md kayit defteri.
const INVARIANT_KIMLIKLERI = new Set([
  "INV-TEN-001", "INV-TEN-002", "INV-TEN-003", "INV-TEN-004",
  "INV-STK-001", "INV-STK-002", "INV-STK-003", "INV-STK-004", "INV-STK-005",
  "INV-FIN-001", "INV-FIN-002", "INV-FIN-003", "INV-FIN-004",
  "INV-PAY-001", "INV-PAY-002", "INV-PAY-003",
  "INV-OFF-001", "INV-OFF-002", "INV-OFF-003", "INV-OFF-004",
  "INV-AUD-001", "INV-AUD-002", "INV-AUD-003", "INV-AUD-004", "INV-AUD-005",
  "INV-GOV-001", "INV-GOV-002", "INV-GOV-003",
]);
// TupBayiProje_Source_of_Truth_ve_Domain_Ownership.md kayit defteri.
const SOT_KIMLIKLERI = new Set([
  "SOT-IDN-001", "SOT-TEN-001", "SOT-LIC-001", "SOT-DEV-001", "SOT-BIL-001",
  "SOT-PRV-001", "SOT-AUD-001", "SOT-OPS-001", "SOT-OPS-002", "SOT-OPS-003",
  "SOT-OPS-004", "SOT-CUS-001", "SOT-CUS-002", "SOT-PRI-001", "SOT-ACC-001",
  "SOT-ACC-002", "SOT-CYL-001", "SOT-CYL-002", "SOT-CYL-003", "SOT-INV-001",
  "SOT-INV-002", "SOT-INV-003", "SOT-INV-004", "SOT-SAL-001", "SOT-SAL-002",
  "SOT-ORD-001", "SOT-ORD-002", "SOT-DEL-001", "SOT-DEL-002", "SOT-FLT-001",
  "SOT-FLT-002", "SOT-SYN-001", "SOT-OBS-001", "SOT-REP-001", "SOT-NOT-001",
]);
// Hata siniflari CLAUDE.md error modeli; kok neden, cozum ve kosullar
// transaction/concurrency/idempotency standardi ve yasak implementasyonlardir.
const HATA_KODLARI = new Set([
  "VALIDATION_FAILED",
  "AUTHENTICATION_FAILED",
  "AUTHORIZATION_DENIED",
  "BUSINESS_RULE_REJECTED",
  "CONCURRENCY_CONFLICT",
  "IDEMPOTENCY_CONFLICT",
  "INFRASTRUCTURE_FAILURE",
  "TENANT_CONTEXT_UNRESOLVED",
  "CONTRACT_MISMATCH",
  "TEST_FAILED",
]);
const KOK_NEDEN_KODLARI = new Set([
  "CHECK_THEN_ACT_IDEMPOTENCY",
  "SILENT_LAST_WRITE_WINS",
  "PROCESS_LOCAL_STATE",
  "UNBOUNDED_RETRY",
  "CLIENT_TENANT_ROUTING",
  "MISSING_TRANSACTION_BOUNDARY",
  "SENSITIVE_DATA_LOGGED",
  "CONTRACT_DRIFT",
]);
const COZUM_KODLARI = new Set([
  "ATOMIK_UNIQUE_CLAIM",
  "OPTIMISTIC_VERSION",
  "TEK_TRANSACTION_SINIRI",
  "DURABLE_OUTBOX",
  "BOUNDED_RETRY_BACKOFF",
  "SERVER_SIDE_TENANT_CONTEXT",
  "ALLOWLIST_REDACTION",
  "CONTRACT_TESTI",
]);
const KOSUL_KODLARI = new Set([
  "ESZAMANLI_RETRY",
  "UNKNOWN_COMMIT",
  "OUT_OF_ORDER_EVENT",
  "DUPLICATE_EVENT",
  "OFFLINE_SENKRON",
  "CROSS_DATABASE_ETKI",
]);
const COMMIT_KIMLIGI = /^[0-9a-f]{40}$/;
// Depo ici goreli POSIX yol segmenti. "." ve ".." segmenti, "-" ile baslayan git
// secenegi, surucu harfi, ters bolu ve pathspec magic karakterleri disarida kalir.
const YOL_SEGMENTI = /^(?!\.\.?$)[A-Za-z0-9._][A-Za-z0-9._-]*$/;
const KOD_UST_SINIRI = 64;
const YOL_UST_SINIRI = 256;
const DIZI_UST_SINIRI = 32;
const DEPO_KOKU_UST_SINIRI = 1024;
const GIT_ZAMAN_ASIMI_MS = 10_000;
const GIT_CIKTI_UST_SINIRI = 1024 * 1024;

const DENEYIM_ALANLARI = new Set([
  "deneyimKimligi",
  "kaynakIsAnahtari",
  "bagliJiraAnahtarlari",
  "hataKodlari",
  "invariantKimlikleri",
  "sotKimlikleri",
  "dosyaYollari",
  "kokNedenKodu",
  "cozumKodu",
  "kosulKodlari",
  "commitKimligi",
  "testKimlikleri",
  "testSonucu",
  "codexReviewKimligi",
  "codexReviewKarari",
  "dogrulamaZamani",
]);
const SORGU_ALANLARI = new Set([
  "isAnahtari",
  "bagliJiraAnahtarlari",
  "hataKodlari",
  "invariantKimlikleri",
  "sotKimlikleri",
  "dosyaYollari",
  "celiskiler",
  "ustKuralKontrolu",
  "depoKoku",
]);
const CELISKI_ALANLARI = new Set(["deneyimKimligi", "kaynakTuru"]);
const UST_KURAL_KAYNAKLARI = new Set(["JIRA", "AGENTS_MD", "CLAUDE_MD", "ADR", "INVARIANT"]);
const UST_KURAL_KONTROLU_ALANLARI = new Set(["isAnahtari", "kaynaklar", "kontrolZamani"]);
const UST_KURAL_KONTROLU_GECERLILIK_MS = 15 * 60 * 1000;
const SAAT_KAYMASI_MS = 60 * 1000;
const GECERSIZ_KILMA_ALANLARI = new Set(["deneyimKimligi", "jiraAnahtari"]);

export class DeneyimHafizasiHatasi extends Error {
  constructor(kod, mesaj) {
    super(mesaj);
    this.name = "DeneyimHafizasiHatasi";
    this.kod = kod;
  }
}

// Deneyim kaydi yalniz kanit referansli bir oneridir: Jira, AGENTS.md/CLAUDE.md,
// ADR veya invariant hukmu degistiren, komut calistiran ya da yeni is icin PASS
// ureten bir API bu sinifta bilincli olarak yoktur.
export class DeneyimHafizasi {
  #veritabani;

  constructor(veritabaniYolu) {
    if (typeof veritabaniYolu !== "string" || veritabaniYolu.trim() === "") {
      throw new TypeError("veritabaniYolu bos olmayan metin olmalidir.");
    }
    this.#veritabani = new DatabaseSync(veritabaniYolu);
    this.#veritabani.exec("PRAGMA busy_timeout = 1000; PRAGMA journal_mode = WAL;");
    this.#semayiOlustur();
  }

  kaydet(girdi, depoKoku) {
    const kayit = deneyimDogrula(girdi);
    if (!depoKokuBicimdeMi(depoKoku)) throw alanHatasi();
    depoKaynaginiDogrula(kayit, depoKoku);
    const kayitMetni = JSON.stringify(kayit);
    this.#veritabani.exec("BEGIN IMMEDIATE");
    try {
      const mevcut = this.#satirGetir(kayit.deneyimKimligi);
      if (!mevcut) {
        this.#veritabani.prepare(`
          INSERT INTO deneyim_kayitlari (deneyim_kimligi, kayit, durum)
          VALUES (?, ?, ?)
        `).run(kayit.deneyimKimligi, kayitMetni, DENEYIM_DURUMLARI.KANIT_DOGRULANMADI);
      } else if (mevcut.kayit !== kayitMetni) {
        throw new DeneyimHafizasiHatasi(
          "DENEYIM_IDEMPOTENCY_CONFLICT",
          "Ayni deneyim kimligi farkli kayitla kullanilamaz.",
        );
      }
      this.#veritabani.exec("COMMIT");
    } catch (hata) {
      if (this.#veritabani.isTransaction) this.#veritabani.exec("ROLLBACK");
      throw hata;
    }
    return this.getir(kayit.deneyimKimligi);
  }

  getir(deneyimKimligi) {
    if (!kodMu(deneyimKimligi, DENEYIM_KIMLIGI)) {
      throw alanHatasi();
    }
    const satir = this.#satirGetir(deneyimKimligi);
    if (!satir) {
      throw new DeneyimHafizasiHatasi("DENEYIM_BULUNAMADI", "Deneyim kaydi bulunamadi.");
    }
    return satirKaydi(satir);
  }

  gecersizKil(girdi) {
    if (!nesneMi(girdi)) throw alanHatasi();
    if (izinListesiDisiAlaniBul(girdi, GECERSIZ_KILMA_ALANLARI) !== undefined) {
      throw izinsizAlanHatasi();
    }
    // Gecersizlik gerekcesi serbest kod degil, karari tasiyan Jira anahtaridir.
    if (!kodMu(girdi.deneyimKimligi, DENEYIM_KIMLIGI) || !jiraMi(girdi.jiraAnahtari)) {
      throw alanHatasi();
    }
    this.#veritabani.exec("BEGIN IMMEDIATE");
    try {
      const satir = this.#satirGetir(girdi.deneyimKimligi);
      if (!satir) {
        throw new DeneyimHafizasiHatasi("DENEYIM_BULUNAMADI", "Deneyim kaydi bulunamadi.");
      }
      if (satir.durum === DENEYIM_DURUMLARI.KANIT_DOGRULANMADI) {
        this.#veritabani.prepare(`
          UPDATE deneyim_kayitlari
          SET durum = ?, gecersizlik_jira_anahtari = ?
          WHERE deneyim_kimligi = ?
        `).run(
          DENEYIM_DURUMLARI.GECERSIZ_KILINDI,
          girdi.jiraAnahtari,
          girdi.deneyimKimligi,
        );
      } else if (satir.gecersizlik_jira_anahtari !== girdi.jiraAnahtari) {
        throw new DeneyimHafizasiHatasi(
          "DENEYIM_DURUM_GECERSIZ",
          "Gecersiz kilinmis deneyim farkli gerekceyle yeniden islenemez.",
        );
      }
      this.#veritabani.exec("COMMIT");
    } catch (hata) {
      if (this.#veritabani.isTransaction) this.#veritabani.exec("ROLLBACK");
      throw hata;
    }
    return this.getir(girdi.deneyimKimligi);
  }

  geriCagir(sorgu) {
    const girdi = sorguDogrula(sorgu);
    const eslesenler = this.#veritabani
      .prepare("SELECT * FROM deneyim_kayitlari ORDER BY deneyim_kimligi")
      .all()
      .map((satir) => {
        const kayit = satirKaydi(satir);
        return { kayit, eslesmeNedenleri: eslesmeNedenleriniBul(kayit, girdi) };
      })
      .filter(({ eslesmeNedenleri }) => eslesmeNedenleri.length > 0)
      .sort((sol, sag) => sag.eslesmeNedenleri.length - sol.eslesmeNedenleri.length
        || metinKarsilastir(sol.kayit.deneyimKimligi, sag.kayit.deneyimKimligi));
    if (eslesenler.length === 0) return { sonuc: "KAYIT_YOK", adaylar: [] };

    let depoKokuHatasi;
    const depoKokuHatasiniGetir = () => {
      if (depoKokuHatasi === undefined) depoKokuHatasi = depoKokunuDogrula(girdi.depoKoku);
      return depoKokuHatasi;
    };
    return {
      sonuc: "ADAY_VAR",
      adaylar: eslesenler.map(({ kayit, eslesmeNedenleri }) => adayOlustur(
        kayit,
        eslesmeNedenleri,
        girdi,
        depoKokuHatasiniGetir,
      )),
    };
  }

  kapat() {
    this.#veritabani.close();
  }

  #satirGetir(deneyimKimligi) {
    return this.#veritabani
      .prepare("SELECT * FROM deneyim_kayitlari WHERE deneyim_kimligi = ?")
      .get(deneyimKimligi);
  }

  #semayiOlustur() {
    this.#veritabani.exec(`
      CREATE TABLE IF NOT EXISTS deneyim_kayitlari (
        deneyim_kimligi TEXT PRIMARY KEY,
        kayit TEXT NOT NULL,
        durum TEXT NOT NULL CHECK (durum IN ('KANIT_DOGRULANMADI', 'GECERSIZ_KILINDI')),
        gecersizlik_jira_anahtari TEXT,
        CHECK (
          (durum = 'KANIT_DOGRULANMADI' AND gecersizlik_jira_anahtari IS NULL)
          OR (durum = 'GECERSIZ_KILINDI' AND gecersizlik_jira_anahtari IS NOT NULL)
        )
      ) STRICT;

      CREATE TRIGGER IF NOT EXISTS deneyim_kaniti_degistirilemez
      BEFORE UPDATE OF deneyim_kimligi, kayit ON deneyim_kayitlari
      BEGIN SELECT RAISE(ABORT, 'DENEYIM_IMMUTABLE'); END;
      CREATE TRIGGER IF NOT EXISTS deneyim_gecersizligi_geri_alinamaz
      BEFORE UPDATE ON deneyim_kayitlari
      WHEN OLD.durum = 'GECERSIZ_KILINDI'
      BEGIN SELECT RAISE(ABORT, 'DENEYIM_IMMUTABLE'); END;
      CREATE TRIGGER IF NOT EXISTS deneyim_silinemez
      BEFORE DELETE ON deneyim_kayitlari
      BEGIN SELECT RAISE(ABORT, 'DENEYIM_IMMUTABLE'); END;
    `);
  }
}

// Hata mesajlari girdi degerini veya alan adini tasimaz; reddedilen secret/PII
// boylece hata ve test loguna sizmaz.
function deneyimDogrula(girdi) {
  if (!nesneMi(girdi)) throw alanHatasi();
  if (izinListesiDisiAlaniBul(girdi, DENEYIM_ALANLARI) !== undefined) {
    throw izinsizAlanHatasi();
  }

  // Beyan edilen FAIL/REQUEST_CHANGES reddedilir; PASS/APPROVE beyani ise kayit
  // durumunu KANIT_DOGRULANMADI'nin otesine tasimaz.
  const testKimlikleri = kimlikDizisi(girdi.testKimlikleri, (deger) => kodMu(deger, TEST_KIMLIGI), 1);
  if (
    !kodMu(girdi.commitKimligi, COMMIT_KIMLIGI)
    || testKimlikleri === null
    || girdi.testSonucu !== "PASS"
    || !kodMu(girdi.codexReviewKimligi, CODEX_REVIEW_KIMLIGI)
    || !girdi.codexReviewKimligi.startsWith(`REVIEW-${girdi.kaynakIsAnahtari}-`)
    || girdi.codexReviewKarari !== "APPROVE"
  ) {
    throw new DeneyimHafizasiHatasi(
      "DENEYIM_KANIT_GECERSIZ",
      "Deneyim yalniz commit, PASS test ve Codex APPROVE kanitiyla dogrulanir.",
    );
  }

  const kayit = {
    deneyimKimligi: girdi.deneyimKimligi,
    kaynakIsAnahtari: girdi.kaynakIsAnahtari,
    bagliJiraAnahtarlari: kimlikDizisi(girdi.bagliJiraAnahtarlari, jiraMi),
    hataKodlari: kimlikDizisi(girdi.hataKodlari, sozlukte(HATA_KODLARI)),
    invariantKimlikleri: kimlikDizisi(girdi.invariantKimlikleri, sozlukte(INVARIANT_KIMLIKLERI)),
    sotKimlikleri: kimlikDizisi(girdi.sotKimlikleri, sozlukte(SOT_KIMLIKLERI)),
    dosyaYollari: kimlikDizisi(girdi.dosyaYollari, guvenliYolMu, 1),
    kokNedenKodu: girdi.kokNedenKodu,
    cozumKodu: girdi.cozumKodu,
    kosulKodlari: kimlikDizisi(girdi.kosulKodlari, sozlukte(KOSUL_KODLARI)),
    commitKimligi: girdi.commitKimligi,
    testKimlikleri,
    testSonucu: "PASS",
    codexReviewKimligi: girdi.codexReviewKimligi,
    codexReviewKarari: "APPROVE",
    dogrulamaZamani: girdi.dogrulamaZamani,
  };
  if (
    !kodMu(kayit.deneyimKimligi, DENEYIM_KIMLIGI)
    || !jiraMi(kayit.kaynakIsAnahtari)
    || !kayit.deneyimKimligi.startsWith(`DENEYIM-${kayit.kaynakIsAnahtari}-`)
    || !KOK_NEDEN_KODLARI.has(kayit.kokNedenKodu)
    || !COZUM_KODLARI.has(kayit.cozumKodu)
    || !utcZamanMi(kayit.dogrulamaZamani)
    || Object.values(kayit).some((deger) => deger === null)
    || kayit.hataKodlari.length + kayit.invariantKimlikleri.length + kayit.sotKimlikleri.length === 0
  ) {
    throw alanHatasi();
  }
  return kayit;
}

// Commit ve yollarin depoda bulunmasi bayatlik kontrolunun dogrulugu icindir;
// gizlilik guvencesi degildir. Kodlarin guvenligi yalniz sonlu sozlukle saglanir.
function depoKaynaginiDogrula(kayit, depoKoku) {
  const dogrulanamadi = () => new DeneyimHafizasiHatasi(
    "DENEYIM_KAYNAK_DOGRULANAMADI",
    "Deneyim commit'i depoda dogrulanamadi.",
  );
  const kaynaksiz = () => new DeneyimHafizasiHatasi(
    "DENEYIM_ALAN_KAYNAKSIZ",
    "Deneyim yolu kayitli commit'teki depo agacinda bulunmuyor.",
  );
  if (
    depoKokunuDogrula(depoKoku) !== null
    || gitCalistir(depoKoku, ["cat-file", "-e", `${kayit.commitKimligi}^{commit}`]) === null
  ) {
    throw dogrulanamadi();
  }
  const agacCiktisi = gitCalistir(depoKoku, [
    "ls-tree", "-r", "--name-only", "-z", kayit.commitKimligi, "--", ...kayit.dosyaYollari,
  ]);
  if (agacCiktisi === null) throw dogrulanamadi();
  const agacYollari = new Set(agacCiktisi.split("\0"));
  if (!kayit.dosyaYollari.every((yol) => agacYollari.has(yol))) throw kaynaksiz();
}

function sorguDogrula(sorgu) {
  if (!nesneMi(sorgu) || izinListesiDisiAlaniBul(sorgu, SORGU_ALANLARI) !== undefined) {
    throw sorguHatasi();
  }
  const girdi = {
    isAnahtari: sorgu.isAnahtari,
    bagliJiraAnahtarlari: kimlikDizisi(sorgu.bagliJiraAnahtarlari, jiraMi),
    hataKodlari: kimlikDizisi(sorgu.hataKodlari, sozlukte(HATA_KODLARI)),
    invariantKimlikleri: kimlikDizisi(sorgu.invariantKimlikleri, sozlukte(INVARIANT_KIMLIKLERI)),
    sotKimlikleri: kimlikDizisi(sorgu.sotKimlikleri, sozlukte(SOT_KIMLIKLERI)),
    dosyaYollari: kimlikDizisi(sorgu.dosyaYollari, guvenliYolMu),
    celiskiler: celiskileriDogrula(sorgu.celiskiler),
    ustKuralKontroluNedeni: ustKuralKontrolunuDegerlendir(sorgu.ustKuralKontrolu, sorgu.isAnahtari),
    depoKoku: sorgu.depoKoku,
  };
  if (
    !jiraMi(girdi.isAnahtari)
    || Object.values(girdi).some((deger) => deger === null)
    || !depoKokuBicimdeMi(girdi.depoKoku)
  ) {
    throw sorguHatasi();
  }
  return girdi;
}

function depoKokuBicimdeMi(depoKoku) {
  return typeof depoKoku === "string"
    && depoKoku.length <= DEPO_KOKU_UST_SINIRI
    && !depoKoku.includes("\0")
    && isAbsolute(depoKoku);
}

// Celiski yalniz kaynak turuyle isaretlenir; serbest referans metni ciktiya
// donmemesi icin kabul edilmez. Ayrintili referans cagiranin Jira kaydindadir.
function celiskileriDogrula(celiskiler) {
  if (celiskiler === undefined) return [];
  if (!Array.isArray(celiskiler) || celiskiler.length > DIZI_UST_SINIRI) return null;
  const normal = [];
  for (const celiski of celiskiler) {
    if (
      !nesneMi(celiski)
      || izinListesiDisiAlaniBul(celiski, CELISKI_ALANLARI) !== undefined
      || !kodMu(celiski.deneyimKimligi, DENEYIM_KIMLIGI)
      || !UST_KURAL_KAYNAKLARI.has(celiski.kaynakTuru)
    ) {
      return null;
    }
    normal.push({ deneyimKimligi: celiski.deneyimKimligi, kaynakTuru: celiski.kaynakTuru });
  }
  return normal;
}

// Bu bilesen Jira'ya veya kural dosyalarina erismez; yalniz aday ve kanit
// referansi saglar. Canli Jira, AGENTS.md, CLAUDE.md, ADR ve invariant kontrolu
// cagiranin AGENTS.md dongusudur. Bu kontrolun bu is icin tum kaynaklarla ve
// yakin zamanda yapildigi bildirilmedikce hicbir aday uygulanabilir ONERI olmaz;
// bos celiski listesi kontrol yapildigi anlamina gelmez. Bozuk bildirim null,
// gecerli bildirim ise ONERI'yi engelleyen neden kodu veya "" doner.
function ustKuralKontrolunuDegerlendir(kontrol, isAnahtari) {
  if (kontrol === undefined) return "UST_KURAL_KONTROLU_YOK";
  if (!nesneMi(kontrol) || izinListesiDisiAlaniBul(kontrol, UST_KURAL_KONTROLU_ALANLARI) !== undefined) {
    return null;
  }
  const kaynaklar = kimlikDizisi(kontrol.kaynaklar, (deger) => UST_KURAL_KAYNAKLARI.has(deger), 1);
  if (
    kontrol.isAnahtari !== isAnahtari
    || kaynaklar === null
    || kaynaklar.length !== UST_KURAL_KAYNAKLARI.size
    || !utcZamanMi(kontrol.kontrolZamani)
  ) {
    return null;
  }
  const gecenSure = Date.now() - Date.parse(kontrol.kontrolZamani);
  return gecenSure < -SAAT_KAYMASI_MS || gecenSure > UST_KURAL_KONTROLU_GECERLILIK_MS
    ? "UST_KURAL_KONTROLU_BAYAT"
    : "";
}

function eslesmeNedenleriniBul(kayit, sorgu) {
  const nedenler = [];
  const tamEslesme = (tur, kayitDegerleri, sorguDegerleri) => {
    for (const deger of kayitDegerleri) {
      if (sorguDegerleri.includes(deger)) nedenler.push({ tur, deger });
    }
  };
  tamEslesme("HATA_KODU", kayit.hataKodlari, sorgu.hataKodlari);
  tamEslesme("INVARIANT", kayit.invariantKimlikleri, sorgu.invariantKimlikleri);
  tamEslesme("SOT", kayit.sotKimlikleri, sorgu.sotKimlikleri);
  tamEslesme("DOSYA_YOLU", kayit.dosyaYollari, sorgu.dosyaYollari);

  const jiraBaglantilari = new Set();
  if (
    sorgu.isAnahtari === kayit.kaynakIsAnahtari
    || sorgu.bagliJiraAnahtarlari.includes(kayit.kaynakIsAnahtari)
  ) {
    jiraBaglantilari.add(kayit.kaynakIsAnahtari);
  }
  if (kayit.bagliJiraAnahtarlari.includes(sorgu.isAnahtari)) {
    jiraBaglantilari.add(sorgu.isAnahtari);
  }
  for (const deger of [...jiraBaglantilari].sort(metinKarsilastir)) {
    nedenler.push({ tur: "JIRA_BAGLANTISI", deger });
  }
  return nedenler;
}

function adayOlustur(kayit, eslesmeNedenleri, sorgu, depoKokuHatasiniGetir) {
  const celiskiKaynaklari = tekilSirali(
    sorgu.celiskiler
      .filter(({ deneyimKimligi }) => deneyimKimligi === kayit.deneyimKimligi)
      .map(({ kaynakTuru }) => kaynakTuru),
  );
  const aday = {
    deneyimKimligi: kayit.deneyimKimligi,
    kaynakIsAnahtari: kayit.kaynakIsAnahtari,
    eslesmeNedenleri,
    kokNedenKodu: kayit.kokNedenKodu,
    cozumKodu: kayit.cozumKodu,
    kosulKodlari: kayit.kosulKodlari,
    kanitReferanslari: {
      commitKimligi: kayit.commitKimligi,
      testKimlikleri: kayit.testKimlikleri,
      codexReviewKimligi: kayit.codexReviewKimligi,
    },
    celiskiKaynaklari,
  };

  // Ust kural ve gecersizlik git sonucundan once gelir; guncel olsa bile
  // celiskili ders uygulanabilir oneri olamaz.
  const uygulanamazlikNedenleri = [];
  if (kayit.durum === DENEYIM_DURUMLARI.GECERSIZ_KILINDI) {
    uygulanamazlikNedenleri.push("DENEYIM_GECERSIZ_KILINDI");
  }
  if (celiskiKaynaklari.length > 0) uygulanamazlikNedenleri.push("UST_KURAL_CELISKISI");
  if (uygulanamazlikNedenleri.length > 0) {
    return {
      ...aday,
      oneriDurumu: ONERI_DURUMLARI.UYGULANAMAZ,
      durumNedenleri: uygulanamazlikNedenleri,
      degisenYollar: [],
    };
  }
  const guncellik = guncelligiDegerlendir(kayit, sorgu.depoKoku, depoKokuHatasiniGetir);
  if (guncellik !== null) return { ...aday, ...guncellik };
  if (sorgu.ustKuralKontroluNedeni !== "") {
    return {
      ...aday,
      oneriDurumu: ONERI_DURUMLARI.UST_KURAL_KONTROLU_GEREKLI,
      durumNedenleri: [sorgu.ustKuralKontroluNedeni],
      degisenYollar: [],
    };
  }
  // Guncel ve ust kural kontrolu bildirilmis aday da test/review kaniti
  // authoritative kaynaktan dogrulanmadikca uygulanabilir oneri olmaz.
  return {
    ...aday,
    oneriDurumu: ONERI_DURUMLARI.KANIT_DOGRULANMADI,
    durumNedenleri: ["TEST_REVIEW_KANIT_KAYNAGI_YOK"],
    degisenYollar: [],
  };
}

function guncelligiDegerlendir(kayit, depoKoku, depoKokuHatasiniGetir) {
  const dogrulanamadi = (nedenKodu) => ({
    oneriDurumu: ONERI_DURUMLARI.GUNCELLIK_DOGRULANAMADI,
    durumNedenleri: [nedenKodu],
    degisenYollar: [],
  });
  const depoKokuHatasi = depoKokuHatasiniGetir();
  if (depoKokuHatasi) return dogrulanamadi(depoKokuHatasi);
  if (
    !kodMu(kayit.commitKimligi, COMMIT_KIMLIGI)
    || gitCalistir(depoKoku, ["cat-file", "-e", `${kayit.commitKimligi}^{commit}`]) === null
  ) {
    return dogrulanamadi("COMMIT_ERISILEMEZ");
  }
  if (!kayit.dosyaYollari.every(guvenliYolMu)) return dogrulanamadi("YOL_GECERSIZ");

  const cikti = gitCalistir(depoKoku, [
    "diff",
    "--no-ext-diff",
    "--no-textconv",
    "--no-renames",
    "--name-only",
    "-z",
    `${kayit.commitKimligi}..HEAD`,
    "--",
    ...kayit.dosyaYollari,
  ]);
  if (cikti === null) return dogrulanamadi("GIT_KONTROLU_BASARISIZ");

  const degisenYollar = tekilSirali(cikti.split("\0").filter((yol) => yol !== ""));
  return degisenYollar.length > 0
    ? {
        oneriDurumu: ONERI_DURUMLARI.YENIDEN_DOGRULANMALI,
        durumNedenleri: ["KAYITLI_YOL_DEGISTI"],
        degisenYollar,
      }
    : null;
}

function depoKokunuDogrula(depoKoku) {
  const calismaAgaciMi = gitCalistir(depoKoku, ["rev-parse", "--is-inside-work-tree"]);
  if (calismaAgaciMi === null) return "GIT_KONTROLU_BASARISIZ";
  if (calismaAgaciMi.trim() !== "true") return "DEPO_KOKU_GECERSIZ";
  const onEk = gitCalistir(depoKoku, ["rev-parse", "--show-prefix"]);
  if (onEk === null) return "GIT_KONTROLU_BASARISIZ";
  return onEk.trim() === "" ? null : "DEPO_KOKU_GECERSIZ";
}

// Git yalniz sabit alt komut ve dogrulanmis kimlik/yol argumanlariyla, shell
// olmadan calisir. GIT_* ortam degiskenleri depo kokunu sorgu disina
// tasiyabilecegi icin aktarilmaz; stderr hicbir sonuca kopyalanmaz.
function gitCalistir(depoKoku, argumanlar, basariKodlari = [0]) {
  const sonuc = spawnSync(
    "git",
    ["--literal-pathspecs", "-c", "core.fsmonitor=false", ...argumanlar],
    {
      cwd: depoKoku,
      encoding: "utf8",
      env: Object.fromEntries(
        Object.entries(process.env).filter(([ad]) => !ad.toUpperCase().startsWith("GIT_")),
      ),
      timeout: GIT_ZAMAN_ASIMI_MS,
      maxBuffer: GIT_CIKTI_UST_SINIRI,
      windowsHide: true,
    },
  );
  return sonuc.error || !basariKodlari.includes(sonuc.status) ? null : sonuc.stdout;
}

function satirKaydi(satir) {
  let kayit;
  try {
    kayit = deneyimDogrula(JSON.parse(satir.kayit));
  } catch {
    throw new DeneyimHafizasiHatasi("DENEYIM_KAYIT_BOZUK", "Kalici deneyim kaydi dogrulanamadi.");
  }
  return {
    ...kayit,
    durum: satir.durum,
    gecersizlik: satir.durum === DENEYIM_DURUMLARI.GECERSIZ_KILINDI
      ? { jiraAnahtari: satir.gecersizlik_jira_anahtari }
      : null,
  };
}

function kimlikDizisi(deger, gecerliMi, enAz = 0) {
  if (deger === undefined && enAz === 0) return [];
  if (!Array.isArray(deger) || deger.length < enAz || deger.length > DIZI_UST_SINIRI) return null;
  if (!deger.every((oge) => gecerliMi(oge))) return null;
  return tekilSirali(deger);
}

function guvenliYolMu(yol) {
  return typeof yol === "string"
    && yol.length <= YOL_UST_SINIRI
    && yol.split("/").every((segment) => YOL_SEGMENTI.test(segment));
}

function kodMu(deger, bicim) {
  return typeof deger === "string" && deger.length <= KOD_UST_SINIRI && bicim.test(deger);
}

function jiraMi(deger) {
  return kodMu(deger, JIRA_KIMLIGI);
}

function sozlukte(sozluk) {
  return (deger) => sozluk.has(deger);
}

function utcZamanMi(deger) {
  if (typeof deger !== "string") return false;
  const zaman = new Date(deger);
  return !Number.isNaN(zaman.getTime()) && zaman.toISOString() === deger;
}

function tekilSirali(degerler) {
  return [...new Set(degerler)].sort(metinKarsilastir);
}

function metinKarsilastir(sol, sag) {
  if (sol < sag) return -1;
  return sol > sag ? 1 : 0;
}

function alanHatasi() {
  return new DeneyimHafizasiHatasi("DENEYIM_ALAN_GECERSIZ", "Deneyim alani guvenli bicimde degil.");
}

function izinsizAlanHatasi() {
  return new DeneyimHafizasiHatasi(
    "DENEYIM_ALAN_IZINSIZ",
    "Deneyim girdisinde izin listesi disi alan var.",
  );
}

function sorguHatasi() {
  return new DeneyimHafizasiHatasi(
    "DENEYIM_SORGU_GECERSIZ",
    "Geri cagirma sorgusu guvenli kimlik ve depo ici yol bicimiyle sinirlidir.",
  );
}

function nesneMi(deger) {
  return deger !== null && typeof deger === "object" && !Array.isArray(deger);
}
