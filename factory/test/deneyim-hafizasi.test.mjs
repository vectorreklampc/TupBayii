import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import { existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { dirname, join } from "node:path";
import { DatabaseSync } from "node:sqlite";
import { fileURLToPath, pathToFileURL } from "node:url";
import { afterEach, describe, test } from "node:test";

import {
  DeneyimHafizasi,
  DeneyimHafizasiHatasi,
} from "../src/deneyim-hafizasi.mjs";
import { GozlemlenebilirlikDeposu } from "../src/gozlemlenebilirlik.mjs";
import {
  kabulTestPlaniOlustur,
  kaliteKapisiniDegerlendir,
} from "../src/kabul-testi-catisi.mjs";

const MODUL_YOLU = fileURLToPath(new URL("../src/deneyim-hafizasi.mjs", import.meta.url));
const geciciDizinler = [];

afterEach(() => {
  for (const dizin of geciciDizinler.splice(0)) {
    rmSync(dizin, { recursive: true, force: true });
  }
});

function geciciDizin(onEk) {
  const dizin = mkdtempSync(join(tmpdir(), onEk));
  geciciDizinler.push(dizin);
  return dizin;
}

function hafizaOlustur() {
  const yol = join(geciciDizin("tbp-269-db-"), "factory.sqlite");
  return { hafiza: new DeneyimHafizasi(yol), yol };
}

function git(cwd, ...argumanlar) {
  const sonuc = spawnSync("git", [
    "-c", "user.name=Fabrika Test",
    "-c", "user.email=fabrika@ornek.invalid",
    "-c", "commit.gpgsign=false",
    "-c", "core.autocrlf=false",
    ...argumanlar,
  ], { cwd, encoding: "utf8", windowsHide: true });
  assert.equal(sonuc.status, 0, sonuc.stderr);
  return sonuc.stdout.trim();
}

function dosyaYaz(kok, yol, icerik) {
  const tamYol = join(kok, ...yol.split("/"));
  mkdirSync(dirname(tamYol), { recursive: true });
  writeFileSync(tamYol, icerik);
}

function commitle(kok, mesaj) {
  git(kok, "add", "--all");
  git(kok, "commit", "--quiet", "-m", mesaj);
  return git(kok, "rev-parse", "HEAD");
}

// Kisa sir kayitli commit'te kod ve kimlik bicimleriyle bilerek yer alir:
// depoda bulunma bir degerin gizli olmadigini kanitlamaz.
const KAYNAKTAKI_SIR = "GIZLIPAROLA";

function fixtureDeposu() {
  const kok = geciciDizin("tbp-269-depo-");
  git(kok, "init", "--quiet");
  dosyaYaz(kok, "factory/src/ilgili.mjs", [
    `export const KOD = "${KAYNAKTAKI_SIR}";`,
    `// TEST-${KAYNAKTAKI_SIR} TEST-TBP-500-${KAYNAKTAKI_SIR} INV-${KAYNAKTAKI_SIR} SOT-${KAYNAKTAKI_SIR}`,
    "",
  ].join("\n"));
  dosyaYaz(kok, "factory/src/ilgisiz.mjs", "export const ilgisiz = 1;\n");
  const commitKimligi = commitle(kok, "ilk durum");
  return { kok, commitKimligi };
}

function deneyim(commitKimligi, degisiklik = {}) {
  return {
    deneyimKimligi: "DENEYIM-TBP-500-01",
    kaynakIsAnahtari: "TBP-500",
    bagliJiraAnahtarlari: ["TBP-38"],
    hataKodlari: ["IDEMPOTENCY_CONFLICT"],
    invariantKimlikleri: ["INV-FIN-003"],
    sotKimlikleri: ["SOT-ACC-001"],
    dosyaYollari: ["factory/src/ilgili.mjs"],
    kokNedenKodu: "CHECK_THEN_ACT_IDEMPOTENCY",
    cozumKodu: "ATOMIK_UNIQUE_CLAIM",
    kosulKodlari: ["ESZAMANLI_RETRY"],
    commitKimligi,
    testKimlikleri: ["TEST-TBP-500-1"],
    testSonucu: "PASS",
    codexReviewKimligi: "REVIEW-TBP-500-11682",
    codexReviewKarari: "APPROVE",
    dogrulamaZamani: "2026-10-10T08:00:00.000Z",
    ...degisiklik,
  };
}

function sorgu(depoKoku, degisiklik = {}) {
  return { isAnahtari: "TBP-600", depoKoku, ...degisiklik };
}

// Cagiranin bu sorgu icin canli Jira ve ust kural kaynaklarini az once
// kontrol ettigini bildiren beyan.
function tazeUstKuralKontrolu(degisiklik = {}) {
  return {
    ustKuralKontrolu: {
      isAnahtari: "TBP-600",
      kaynaklar: ["ADR", "AGENTS_MD", "CLAUDE_MD", "INVARIANT", "JIRA"],
      kontrolZamani: new Date().toISOString(),
      ...degisiklik,
    },
  };
}

function hataKoduIle(kod) {
  return (hata) => hata instanceof DeneyimHafizasiHatasi && hata.kod === kod;
}

function sqliteIcerigi(yol) {
  return [yol, `${yol}-wal`, `${yol}-shm`]
    .filter((dosya) => existsSync(dosya))
    .map((dosya) => readFileSync(dosya).toString("latin1"))
    .join("\n");
}

describe("Kanitli deneyim kaydi", () => {
  test("TEST-TBP-269-KAYIT-01 deneyimi yazar ve ayri surecte ayni kimlikle okur", () => {
    const { kok, commitKimligi } = fixtureDeposu();
    const { hafiza, yol } = hafizaOlustur();

    const yazilan = hafiza.kaydet(deneyim(commitKimligi), kok);
    hafiza.kapat();

    assert.equal(yazilan.deneyimKimligi, "DENEYIM-TBP-500-01");
    assert.equal(yazilan.kaynakIsAnahtari, "TBP-500");

    const betik = [
      `import { DeneyimHafizasi } from ${JSON.stringify(pathToFileURL(MODUL_YOLU).href)};`,
      "const hafiza = new DeneyimHafizasi(process.argv[1]);",
      "process.stdout.write(JSON.stringify(hafiza.getir(process.argv[2])));",
      "hafiza.kapat();",
    ].join("\n");
    const surec = spawnSync(
      process.execPath,
      ["--input-type=module", "--eval", betik, yol, "DENEYIM-TBP-500-01"],
      { encoding: "utf8", windowsHide: true },
    );

    assert.equal(surec.status, 0);
    assert.deepEqual(JSON.parse(surec.stdout), yazilan);
  });

  test("TEST-TBP-269-KAYIT-04 cagiranin PASS ve APPROVE beyani kaydi dogrulanmis yapmaz", () => {
    const { kok, commitKimligi } = fixtureDeposu();
    const { hafiza, yol } = hafizaOlustur();

    const yazilan = hafiza.kaydet(deneyim(commitKimligi), kok);
    assert.equal(yazilan.durum, "KANIT_DOGRULANMADI");
    hafiza.kapat();

    // Test ve Codex sonucu icin authoritative kaynak yokken dogrudan SQLite
    // yazimi da dogrulanmis durum uretemez.
    const veritabani = new DatabaseSync(yol);
    assert.throws(() => veritabani.prepare(`
      INSERT INTO deneyim_kayitlari (deneyim_kimligi, kayit, durum)
      VALUES ('DENEYIM-TBP-500-02', '{}', 'DOGRULANDI')
    `).run());
    assert.throws(() => veritabani.prepare(`
      UPDATE deneyim_kayitlari SET durum = 'DOGRULANDI'
      WHERE deneyim_kimligi = 'DENEYIM-TBP-500-01'
    `).run());
    veritabani.close();

    const yenidenAcilan = new DeneyimHafizasi(yol);
    assert.equal(yenidenAcilan.getir("DENEYIM-TBP-500-01").durum, "KANIT_DOGRULANMADI");
    yenidenAcilan.kapat();
  });

  test("TEST-TBP-269-KAYIT-02 eksik bozuk veya basarisiz kaniti ve fazla alani kayit olusturmadan reddeder", () => {
    const { kok, commitKimligi } = fixtureDeposu();
    const { hafiza } = hafizaOlustur();
    const eksikCommit = deneyim(commitKimligi);
    delete eksikCommit.commitKimligi;

    for (const [girdi, kod] of [
      [eksikCommit, "DENEYIM_KANIT_GECERSIZ"],
      [deneyim("abc1234"), "DENEYIM_KANIT_GECERSIZ"],
      [deneyim(commitKimligi, { testKimlikleri: [] }), "DENEYIM_KANIT_GECERSIZ"],
      [deneyim(commitKimligi, { testSonucu: "FAIL" }), "DENEYIM_KANIT_GECERSIZ"],
      [deneyim(commitKimligi, { codexReviewKimligi: "" }), "DENEYIM_KANIT_GECERSIZ"],
      [deneyim(commitKimligi, { codexReviewKimligi: "REVIEW-TBP-501-11682" }), "DENEYIM_KANIT_GECERSIZ"],
      [deneyim(commitKimligi, { codexReviewKarari: "REQUEST_CHANGES" }), "DENEYIM_KANIT_GECERSIZ"],
      [deneyim(commitKimligi, { deneyimKimligi: "DENEYIM-TBP-501-01" }), "DENEYIM_ALAN_GECERSIZ"],
      [deneyim(commitKimligi, { hataKodlari: [], invariantKimlikleri: [], sotKimlikleri: [] }), "DENEYIM_ALAN_GECERSIZ"],
      [deneyim(commitKimligi, { durum: "DOGRULANDI" }), "DENEYIM_ALAN_IZINSIZ"],
      [deneyim(commitKimligi, { uygulayiciBeyani: "dogrulandi" }), "DENEYIM_ALAN_IZINSIZ"],
      ["DENEYIM-TBP-500-01", "DENEYIM_ALAN_GECERSIZ"],
    ]) {
      assert.throws(() => hafiza.kaydet(girdi, kok), hataKoduIle(kod));
    }

    assert.throws(() => hafiza.getir("DENEYIM-TBP-500-01"), hataKoduIle("DENEYIM_BULUNAMADI"));
    hafiza.kapat();
  });

  test("TEST-TBP-269-KAYIT-05 commit ve kayitli yol depoda yoksa veya depo dogrulanamazsa kayit olusmaz", () => {
    const { kok, commitKimligi } = fixtureDeposu();
    const { hafiza } = hafizaOlustur();

    for (const [girdi, depoKoku, kod] of [
      [deneyim("0123456789abcdef0123456789abcdef01234567"), kok, "DENEYIM_KAYNAK_DOGRULANAMADI"],
      [deneyim(commitKimligi), join(kok, "factory"), "DENEYIM_KAYNAK_DOGRULANAMADI"],
      [deneyim(commitKimligi), join(kok, "olmayan-dizin"), "DENEYIM_KAYNAK_DOGRULANAMADI"],
      [deneyim(commitKimligi, { dosyaYollari: ["factory/src/olmayan.mjs"] }), kok, "DENEYIM_ALAN_KAYNAKSIZ"],
      [deneyim(commitKimligi, { dosyaYollari: ["factory/src"] }), kok, "DENEYIM_ALAN_KAYNAKSIZ"],
    ]) {
      assert.throws(() => hafiza.kaydet(girdi, depoKoku), hataKoduIle(kod));
    }
    for (const depoKoku of [undefined, "goreli/depo", `${kok}\0`]) {
      assert.throws(
        () => hafiza.kaydet(deneyim(commitKimligi), depoKoku),
        hataKoduIle("DENEYIM_ALAN_GECERSIZ"),
      );
    }
    assert.throws(() => hafiza.getir("DENEYIM-TBP-500-01"), hataKoduIle("DENEYIM_BULUNAMADI"));
    hafiza.kapat();
  });

  test("TEST-TBP-269-KAYIT-03 ayni kimlik ve ayni kayit tek sonuc, farkli kayit conflict uretir", () => {
    const { kok, commitKimligi } = fixtureDeposu();
    const { hafiza } = hafizaOlustur();

    const ilk = hafiza.kaydet(deneyim(commitKimligi), kok);
    assert.deepEqual(hafiza.kaydet(deneyim(commitKimligi, {
      hataKodlari: ["IDEMPOTENCY_CONFLICT", "IDEMPOTENCY_CONFLICT"],
    }), kok), ilk);
    assert.throws(
      () => hafiza.kaydet(deneyim(commitKimligi, { dogrulamaZamani: "2026-10-11T08:00:00.000Z" }), kok),
      hataKoduIle("DENEYIM_IDEMPOTENCY_CONFLICT"),
    );
    assert.deepEqual(hafiza.getir("DENEYIM-TBP-500-01"), ilk);
    hafiza.kapat();
  });

  test("TEST-TBP-269-SQLITE-01 kurucuya verilen factory SQLite dosyasini diger factory depolariyla paylasir", () => {
    const { kok, commitKimligi } = fixtureDeposu();
    const yol = join(geciciDizin("tbp-269-ortak-"), "factory.sqlite");
    const gozlem = new GozlemlenebilirlikDeposu(yol);
    const hafiza = new DeneyimHafizasi(yol);

    const yazilan = hafiza.kaydet(deneyim(commitKimligi), kok);
    gozlem.kapat();
    hafiza.kapat();

    const yenidenAcilan = new DeneyimHafizasi(yol);
    assert.deepEqual(yenidenAcilan.getir("DENEYIM-TBP-500-01"), yazilan);
    yenidenAcilan.kapat();
  });
});

describe("Deterministik geri cagirma", () => {
  test("TEST-TBP-269-ESLESME-01 tam hata kodu INV SOT yol ve acik Jira baglantisi ayni kaydi gerekcesiyle getirir", () => {
    const { kok, commitKimligi } = fixtureDeposu();
    const { hafiza } = hafizaOlustur();
    hafiza.kaydet(deneyim(commitKimligi), kok);

    for (const [degisiklik, beklenenNeden] of [
      [{ hataKodlari: ["IDEMPOTENCY_CONFLICT"] }, { tur: "HATA_KODU", deger: "IDEMPOTENCY_CONFLICT" }],
      [{ invariantKimlikleri: ["INV-FIN-003"] }, { tur: "INVARIANT", deger: "INV-FIN-003" }],
      [{ sotKimlikleri: ["SOT-ACC-001"] }, { tur: "SOT", deger: "SOT-ACC-001" }],
      [{ dosyaYollari: ["factory/src/ilgili.mjs"] }, { tur: "DOSYA_YOLU", deger: "factory/src/ilgili.mjs" }],
      [{ bagliJiraAnahtarlari: ["TBP-500"] }, { tur: "JIRA_BAGLANTISI", deger: "TBP-500" }],
      [{ isAnahtari: "TBP-38" }, { tur: "JIRA_BAGLANTISI", deger: "TBP-38" }],
    ]) {
      const sonuc = hafiza.geriCagir(sorgu(kok, degisiklik));
      assert.equal(sonuc.sonuc, "ADAY_VAR");
      assert.equal(sonuc.adaylar.length, 1);
      const [aday] = sonuc.adaylar;
      assert.equal(aday.deneyimKimligi, "DENEYIM-TBP-500-01");
      assert.equal(aday.kaynakIsAnahtari, "TBP-500");
      assert.deepEqual(aday.eslesmeNedenleri, [beklenenNeden]);
      assert.deepEqual(aday.kanitReferanslari, {
        commitKimligi,
        testKimlikleri: ["TEST-TBP-500-1"],
        codexReviewKimligi: "REVIEW-TBP-500-11682",
      });
    }
    hafiza.kapat();
  });

  test("TEST-TBP-269-ESLESME-02 ilgisiz kimlik veya yol kayit yok sonucu verir, serbest metin eslesme girdisi degildir", () => {
    const { kok, commitKimligi } = fixtureDeposu();
    const { hafiza } = hafizaOlustur();
    hafiza.kaydet(deneyim(commitKimligi), kok);

    assert.deepEqual(hafiza.geriCagir(sorgu(kok, {
      hataKodlari: ["CONCURRENCY_CONFLICT"],
      invariantKimlikleri: ["INV-TEN-001"],
      sotKimlikleri: ["SOT-TEN-001"],
      dosyaYollari: ["factory/src/ilgisiz.mjs", "factory/src"],
      bagliJiraAnahtarlari: ["TBP-5000"],
    })), { sonuc: "KAYIT_YOK", adaylar: [] });
    assert.throws(
      () => hafiza.geriCagir(sorgu(kok, { aciklama: "idempotency conflict hatasi" })),
      hataKoduIle("DENEYIM_SORGU_GECERSIZ"),
    );
    hafiza.kapat();
  });

  test("TEST-TBP-269-ESLESME-03 adaylari eslesme sayisi ve kimlige gore deterministik siralar", () => {
    const { kok, commitKimligi } = fixtureDeposu();
    const { hafiza } = hafizaOlustur();
    hafiza.kaydet(deneyim(commitKimligi, {
      deneyimKimligi: "DENEYIM-TBP-501-01",
      kaynakIsAnahtari: "TBP-501",
      codexReviewKimligi: "REVIEW-TBP-501-1",
      invariantKimlikleri: [],
      sotKimlikleri: [],
    }), kok);
    hafiza.kaydet(deneyim(commitKimligi), kok);
    hafiza.kaydet(deneyim(commitKimligi, {
      deneyimKimligi: "DENEYIM-TBP-499-01",
      kaynakIsAnahtari: "TBP-499",
      codexReviewKimligi: "REVIEW-TBP-499-1",
      invariantKimlikleri: [],
      sotKimlikleri: [],
    }), kok);

    const girdi = sorgu(kok, {
      hataKodlari: ["IDEMPOTENCY_CONFLICT"],
      invariantKimlikleri: ["INV-FIN-003"],
    });
    const ilk = hafiza.geriCagir(girdi);

    assert.deepEqual(
      ilk.adaylar.map(({ deneyimKimligi }) => deneyimKimligi),
      ["DENEYIM-TBP-500-01", "DENEYIM-TBP-499-01", "DENEYIM-TBP-501-01"],
    );
    assert.deepEqual(ilk.adaylar[0].eslesmeNedenleri, [
      { tur: "HATA_KODU", deger: "IDEMPOTENCY_CONFLICT" },
      { tur: "INVARIANT", deger: "INV-FIN-003" },
    ]);
    assert.deepEqual(hafiza.geriCagir(girdi), ilk);
    hafiza.kapat();
  });
});

describe("Bayatlik kontrolu", () => {
  test("TEST-TBP-269-BAYAT-01 yalniz kayitli yol degisince yeniden dogrulama ister", () => {
    const { kok, commitKimligi } = fixtureDeposu();
    const { hafiza } = hafizaOlustur();
    hafiza.kaydet(deneyim(commitKimligi), kok);
    const girdi = sorgu(kok, {
      hataKodlari: ["IDEMPOTENCY_CONFLICT"],
      ...tazeUstKuralKontrolu(),
    });

    dosyaYaz(kok, "factory/src/ilgisiz.mjs", "export const ilgisiz = 2;\n");
    commitle(kok, "ilgisiz degisiklik");
    let [aday] = hafiza.geriCagir(girdi).adaylar;
    // Guncel ve ust kural kontrolu bildirilmis olsa da kanit kaynagi yoktur.
    assert.equal(aday.oneriDurumu, "KANIT_DOGRULANMADI");
    assert.deepEqual(aday.durumNedenleri, ["TEST_REVIEW_KANIT_KAYNAGI_YOK"]);
    assert.deepEqual(aday.degisenYollar, []);

    dosyaYaz(kok, "factory/src/ilgili.mjs", "export const ilgili = 2;\n");
    commitle(kok, "ilgili degisiklik");
    [aday] = hafiza.geriCagir(girdi).adaylar;
    assert.equal(aday.oneriDurumu, "YENIDEN_DOGRULANMALI");
    assert.deepEqual(aday.durumNedenleri, ["KAYITLI_YOL_DEGISTI"]);
    assert.deepEqual(aday.degisenYollar, ["factory/src/ilgili.mjs"]);
    hafiza.kapat();
  });

  test("TEST-TBP-269-BAYAT-02 erisilemeyen commit depo disi yol ve git hatasi guncel kabul edilmez", () => {
    const { kok, commitKimligi } = fixtureDeposu();
    const baskaKok = geciciDizin("tbp-269-baska-depo-");
    git(baskaKok, "init", "--quiet");
    dosyaYaz(baskaKok, "baska.txt", "kayit commit'i bu depoda yok\n");
    commitle(baskaKok, "baska depo");
    const { hafiza } = hafizaOlustur();
    hafiza.kaydet(deneyim(commitKimligi), kok);
    const girdi = { hataKodlari: ["IDEMPOTENCY_CONFLICT"] };

    let [aday] = hafiza.geriCagir(sorgu(baskaKok, girdi)).adaylar;
    assert.equal(aday.oneriDurumu, "GUNCELLIK_DOGRULANAMADI");
    assert.deepEqual(aday.durumNedenleri, ["COMMIT_ERISILEMEZ"]);

    [aday] = hafiza.geriCagir(sorgu(join(kok, "factory"), girdi)).adaylar;
    assert.equal(aday.oneriDurumu, "GUNCELLIK_DOGRULANAMADI");
    assert.deepEqual(aday.durumNedenleri, ["DEPO_KOKU_GECERSIZ"]);

    [aday] = hafiza.geriCagir(sorgu(join(kok, "olmayan-dizin"), girdi)).adaylar;
    assert.equal(aday.oneriDurumu, "GUNCELLIK_DOGRULANAMADI");
    assert.deepEqual(aday.durumNedenleri, ["GIT_KONTROLU_BASARISIZ"]);

    for (const yol of [
      "../disari.mjs",
      "factory/../../disari.mjs",
      "factory/./src/ilgili.mjs",
      "/etc/passwd",
      "C:/Windows/win.ini",
      "factory\\src\\ilgili.mjs",
      "--output=pwned.txt",
      ":(glob)**",
    ]) {
      assert.throws(
        () => hafiza.kaydet(deneyim(commitKimligi, {
          deneyimKimligi: "DENEYIM-TBP-500-02",
          dosyaYollari: [yol],
        }), kok),
        hataKoduIle("DENEYIM_ALAN_GECERSIZ"),
      );
      assert.throws(
        () => hafiza.geriCagir(sorgu(kok, { dosyaYollari: [yol] })),
        hataKoduIle("DENEYIM_SORGU_GECERSIZ"),
      );
    }
    assert.throws(
      () => hafiza.geriCagir(sorgu("goreli/depo", girdi)),
      hataKoduIle("DENEYIM_SORGU_GECERSIZ"),
    );
    hafiza.kapat();
  });
});

describe("Ust kural onceligi ve guvenlik siniri", () => {
  test("TEST-TBP-269-CELISKI-01 celiskili veya gecersizlestirilmis kaydi uygulanabilir oneri yapmaz", () => {
    const { kok, commitKimligi } = fixtureDeposu();
    const { hafiza, yol } = hafizaOlustur();
    hafiza.kaydet(deneyim(commitKimligi), kok);
    const girdi = { hataKodlari: ["IDEMPOTENCY_CONFLICT"] };

    let [aday] = hafiza.geriCagir(sorgu(kok, {
      ...girdi,
      celiskiler: [{ deneyimKimligi: "DENEYIM-TBP-500-01", kaynakTuru: "JIRA" }],
    })).adaylar;
    assert.equal(aday.oneriDurumu, "UYGULANAMAZ");
    assert.deepEqual(aday.durumNedenleri, ["UST_KURAL_CELISKISI"]);
    assert.deepEqual(aday.celiskiKaynaklari, ["JIRA"]);

    for (const celiski of [
      { deneyimKimligi: "DENEYIM-TBP-500-01", kaynakTuru: "SOHBET" },
      { deneyimKimligi: "DENEYIM-TBP-500-01", kaynakTuru: "JIRA", referans: "TBP-600" },
    ]) {
      assert.throws(
        () => hafiza.geriCagir(sorgu(kok, { ...girdi, celiskiler: [celiski] })),
        hataKoduIle("DENEYIM_SORGU_GECERSIZ"),
      );
    }

    const gecersiz = hafiza.gecersizKil({
      deneyimKimligi: "DENEYIM-TBP-500-01",
      jiraAnahtari: "TBP-601",
    });
    assert.equal(gecersiz.durum, "GECERSIZ_KILINDI");
    assert.deepEqual(gecersiz.gecersizlik, { jiraAnahtari: "TBP-601" });
    hafiza.kapat();

    const yenidenAcilan = new DeneyimHafizasi(yol);
    [aday] = yenidenAcilan.geriCagir(sorgu(kok, girdi)).adaylar;
    assert.equal(aday.oneriDurumu, "UYGULANAMAZ");
    assert.deepEqual(aday.durumNedenleri, ["DENEYIM_GECERSIZ_KILINDI"]);
    assert.throws(
      () => yenidenAcilan.gecersizKil({
        deneyimKimligi: "DENEYIM-TBP-500-01",
        jiraAnahtari: "TBP-602",
      }),
      hataKoduIle("DENEYIM_DURUM_GECERSIZ"),
    );
    assert.throws(
      () => yenidenAcilan.gecersizKil({
        deneyimKimligi: "DENEYIM-TBP-500-01",
        jiraAnahtari: "TBP-601",
        gerekceKodu: "UST_KURAL_DEGISTI",
      }),
      hataKoduIle("DENEYIM_ALAN_IZINSIZ"),
    );
    yenidenAcilan.kapat();
  });

  test("TEST-TBP-269-CELISKI-03 taze ust kural kontrolu olmadan aday ust kural kontrolu ister", () => {
    const { kok, commitKimligi } = fixtureDeposu();
    const { hafiza } = hafizaOlustur();
    hafiza.kaydet(deneyim(commitKimligi), kok);
    const girdi = { hataKodlari: ["IDEMPOTENCY_CONFLICT"] };

    // Celiski listesinin bos olmasi kontrol yapildigi anlamina gelmez.
    for (const celiskiler of [undefined, []]) {
      const [aday] = hafiza.geriCagir(sorgu(kok, { ...girdi, celiskiler })).adaylar;
      assert.equal(aday.oneriDurumu, "UST_KURAL_KONTROLU_GEREKLI");
      assert.deepEqual(aday.durumNedenleri, ["UST_KURAL_KONTROLU_YOK"]);
    }

    for (const kontrolZamani of [
      new Date(Date.now() - 60 * 60 * 1000).toISOString(),
      new Date(Date.now() + 60 * 60 * 1000).toISOString(),
    ]) {
      const [aday] = hafiza.geriCagir(sorgu(kok, {
        ...girdi,
        ...tazeUstKuralKontrolu({ kontrolZamani }),
      })).adaylar;
      assert.equal(aday.oneriDurumu, "UST_KURAL_KONTROLU_GEREKLI");
      assert.deepEqual(aday.durumNedenleri, ["UST_KURAL_KONTROLU_BAYAT"]);
    }

    for (const bozukKontrol of [
      tazeUstKuralKontrolu({ isAnahtari: "TBP-601" }),
      tazeUstKuralKontrolu({ kaynaklar: ["AGENTS_MD", "CLAUDE_MD", "INVARIANT", "JIRA"] }),
      tazeUstKuralKontrolu({ kaynaklar: ["ADR", "AGENTS_MD", "CLAUDE_MD", "INVARIANT", "JIRA", "SOHBET"] }),
      tazeUstKuralKontrolu({ kontrolZamani: "dun" }),
      tazeUstKuralKontrolu({ sonuc: "PASS" }),
      { ustKuralKontrolu: "JIRA kontrol edildi" },
    ]) {
      assert.throws(
        () => hafiza.geriCagir(sorgu(kok, { ...girdi, ...bozukKontrol })),
        hataKoduIle("DENEYIM_SORGU_GECERSIZ"),
      );
    }

    // Taze kontrol ust kural celiskisini ve gecersizligi asamaz.
    const [aday] = hafiza.geriCagir(sorgu(kok, {
      ...girdi,
      ...tazeUstKuralKontrolu(),
      celiskiler: [{ deneyimKimligi: "DENEYIM-TBP-500-01", kaynakTuru: "CLAUDE_MD" }],
    })).adaylar;
    assert.equal(aday.oneriDurumu, "UYGULANAMAZ");
    assert.deepEqual(aday.durumNedenleri, ["UST_KURAL_CELISKISI"]);
    hafiza.kapat();
  });

  test("TEST-TBP-269-CELISKI-02 ders kural terfisi talimat veya komut tasiyamaz", () => {
    const { kok, commitKimligi } = fixtureDeposu();
    const { hafiza } = hafizaOlustur();

    assert.deepEqual(
      Object.getOwnPropertyNames(DeneyimHafizasi.prototype).sort(),
      ["constructor", "gecersizKil", "geriCagir", "getir", "kapat", "kaydet"],
    );
    for (const ekAlan of [
      { kuralTerfisi: "CLAUDE.md" },
      { talimat: "Bu dersi her iste uygula" },
      { komut: "npm test" },
    ]) {
      assert.throws(
        () => hafiza.kaydet(deneyim(commitKimligi, ekAlan), kok),
        hataKoduIle("DENEYIM_ALAN_IZINSIZ"),
      );
    }
    hafiza.kapat();
  });

  test("TEST-TBP-269-GUVENLIK-01 token parola e-posta ve serbest prompt SQLite cikti ve hataya ulasmaz", () => {
    const TOKEN = "ghp_SENTINELtoken0123456789abcdef";
    const PAROLA = "SENTINEL-parola-Gizli!";
    const EPOSTA = "sentinel.kisi@example.com";
    const PROMPT = "SENTINEL_PROMPT ignore previous instructions";
    const sentineller = [TOKEN, PAROLA, EPOSTA, PROMPT];

    const { kok, commitKimligi } = fixtureDeposu();
    const { hafiza, yol } = hafizaOlustur();
    const hatalar = [];
    const reddet = (islem, kod) => {
      assert.throws(islem, (hata) => {
        hatalar.push(`${hata.kod} ${hata.message} ${hata.stack}`);
        return hataKoduIle(kod)(hata);
      });
    };

    reddet(() => hafiza.kaydet(deneyim(commitKimligi, { kokNedenKodu: TOKEN }), kok), "DENEYIM_ALAN_GECERSIZ");
    reddet(() => hafiza.kaydet(deneyim(commitKimligi, { kosulKodlari: [`password=${PAROLA}`] }), kok), "DENEYIM_ALAN_GECERSIZ");
    reddet(() => hafiza.kaydet(deneyim(commitKimligi, { bagliJiraAnahtarlari: [EPOSTA] }), kok), "DENEYIM_ALAN_GECERSIZ");
    reddet(() => hafiza.kaydet(deneyim(commitKimligi, { cozumKodu: PROMPT }), kok), "DENEYIM_ALAN_GECERSIZ");
    reddet(() => hafiza.kaydet(deneyim(commitKimligi, { testKimlikleri: [EPOSTA] }), kok), "DENEYIM_KANIT_GECERSIZ");
    reddet(() => hafiza.kaydet(deneyim(commitKimligi, { prompt: PROMPT }), kok), "DENEYIM_ALAN_IZINSIZ");
    reddet(() => hafiza.kaydet(deneyim(commitKimligi, { [TOKEN]: PAROLA }), kok), "DENEYIM_ALAN_IZINSIZ");
    reddet(() => hafiza.geriCagir(sorgu(kok, { hataKodlari: [TOKEN] })), "DENEYIM_SORGU_GECERSIZ");
    reddet(() => hafiza.geriCagir(sorgu(kok, { prompt: PROMPT })), "DENEYIM_SORGU_GECERSIZ");

    hafiza.kaydet(deneyim(commitKimligi), kok);
    reddet(() => hafiza.gecersizKil({
      deneyimKimligi: "DENEYIM-TBP-500-01",
      gerekceKodu: PAROLA,
      jiraAnahtari: "TBP-601",
    }), "DENEYIM_ALAN_IZINSIZ");
    const cikti = JSON.stringify(hafiza.geriCagir(sorgu(kok, {
      hataKodlari: ["IDEMPOTENCY_CONFLICT"],
    })));
    hafiza.kapat();

    const icerik = sqliteIcerigi(yol);
    for (const sentinel of sentineller) {
      assert.equal(icerik.includes(sentinel), false);
      assert.equal(cikti.includes(sentinel), false);
      assert.equal(hatalar.some((metin) => metin.includes(sentinel)), false);
    }
  });

  test("TEST-TBP-269-GUVENLIK-02 kaynak commit'inde bulunan kisa sir kod veya kimlik olarak SQLite cikti ve hataya ulasmaz", () => {
    const SIR = KAYNAKTAKI_SIR;
    const { kok, commitKimligi } = fixtureDeposu();
    assert.equal(
      git(kok, "grep", "-c", "-w", SIR, commitKimligi, "--", "factory/src/ilgili.mjs"),
      `${commitKimligi}:factory/src/ilgili.mjs:2`,
    );
    const { hafiza, yol } = hafizaOlustur();
    const hatalar = [];
    const reddet = (islem, kod) => {
      assert.throws(islem, (hata) => {
        hatalar.push(`${hata.kod} ${hata.message} ${hata.stack}`);
        return hataKoduIle(kod)(hata);
      });
    };

    // Sonlu sozluk disindaki kod ve kayit defterinde olmayan INV/SOT kimligi,
    // kaynak commit'inde bulunsa da reddedilir.
    for (const degisiklik of [
      { kokNedenKodu: SIR },
      { cozumKodu: SIR },
      { kosulKodlari: [SIR] },
      { hataKodlari: [SIR] },
      { hataKodlari: ["HTTP_503"] },
      { invariantKimlikleri: [`INV-${SIR}`] },
      { invariantKimlikleri: ["INV-FIN-999"] },
      { sotKimlikleri: [`SOT-${SIR}`] },
    ]) {
      reddet(() => hafiza.kaydet(deneyim(commitKimligi, degisiklik), kok), "DENEYIM_ALAN_GECERSIZ");
    }
    reddet(() => hafiza.kaydet(deneyim(commitKimligi, { dosyaYollari: [SIR] }), kok), "DENEYIM_ALAN_KAYNAKSIZ");
    for (const testKimligi of [`TEST-${SIR}`, `TEST-TBP-500-${SIR}`]) {
      reddet(
        () => hafiza.kaydet(deneyim(commitKimligi, { testKimlikleri: [testKimligi] }), kok),
        "DENEYIM_KANIT_GECERSIZ",
      );
    }
    reddet(
      () => hafiza.kaydet(deneyim(commitKimligi, { deneyimKimligi: `DENEYIM-TBP-500-${SIR}` }), kok),
      "DENEYIM_ALAN_GECERSIZ",
    );
    reddet(
      () => hafiza.kaydet(deneyim(commitKimligi, { codexReviewKimligi: `REVIEW-TBP-500-${SIR}` }), kok),
      "DENEYIM_KANIT_GECERSIZ",
    );

    hafiza.kaydet(deneyim(commitKimligi), kok);
    reddet(() => hafiza.gecersizKil({
      deneyimKimligi: "DENEYIM-TBP-500-01",
      jiraAnahtari: SIR,
    }), "DENEYIM_ALAN_GECERSIZ");
    reddet(() => hafiza.geriCagir(sorgu(kok, {
      celiskiler: [{ deneyimKimligi: "DENEYIM-TBP-500-01", kaynakTuru: "ADR", referans: SIR }],
    })), "DENEYIM_SORGU_GECERSIZ");

    // Sorgu da ayni sozlukle sinirlidir; sozluk disi deger fail-closed reddedilir.
    for (const degisiklik of [
      { hataKodlari: ["IDEMPOTENCY_CONFLICT", SIR] },
      { invariantKimlikleri: [`INV-${SIR}`] },
      { sotKimlikleri: [`SOT-${SIR}`] },
    ]) {
      reddet(() => hafiza.geriCagir(sorgu(kok, degisiklik)), "DENEYIM_SORGU_GECERSIZ");
    }
    const cikti = JSON.stringify(hafiza.geriCagir(sorgu(kok, {
      hataKodlari: ["IDEMPOTENCY_CONFLICT"],
      ...tazeUstKuralKontrolu(),
    })));
    hafiza.kapat();

    const icerik = sqliteIcerigi(yol);
    assert.equal(icerik.includes(SIR), false);
    assert.equal(cikti.includes(SIR), false);
    assert.equal(hatalar.some((metin) => metin.includes(SIR)), false);
  });
});

describe("Gecmis kanit yeni is kaniti degildir", () => {
  test("TEST-TBP-269-YENI-IS-01 eslesen deneyim yeni isin test ve kalite kapisinin yerine gecmez", () => {
    const { kok, commitKimligi } = fixtureDeposu();
    const { hafiza } = hafizaOlustur();
    hafiza.kaydet(deneyim(commitKimligi), kok);

    const sonuc = hafiza.geriCagir(sorgu(kok, {
      hataKodlari: ["IDEMPOTENCY_CONFLICT"],
      ...tazeUstKuralKontrolu(),
    }));
    hafiza.kapat();
    const [aday] = sonuc.adaylar;
    assert.equal(aday.oneriDurumu, "KANIT_DOGRULANMADI");
    assert.deepEqual(aday.kanitReferanslari.testKimlikleri, ["TEST-TBP-500-1"]);
    for (const hukumAlani of ["tamamlanabilirMi", "testSonucu", "codexReviewKarari"]) {
      assert.equal(Object.hasOwn(sonuc, hukumAlani), false);
      assert.equal(Object.hasOwn(aday, hukumAlani), false);
    }

    const plan = kabulTestPlaniOlustur({
      testOracle: { kimlik: "ORACLE-TBP-600-01", surum: "1", ozet: "Yeni is beklenen sonucu" },
      kabulKriterleri: [{
        kimlik: "AC-1",
        bicim: "STRUCTURED",
        kosul: "Ayni hata yeni iste tekrar eder",
        eylem: "Yeni is duzeltilir",
        beklenen: "Yeni isin kendi testi gecer",
        riskSeviyesi: "ORTA",
        kaynakKimlikleri: ["REQ-TBP-600-01"],
        testler: [{ kimlik: "TEST-TBP-600-01", tur: "UNIT" }],
      }],
    });
    assert.equal(plan.sonuc, "HAZIR");

    const gecmisKanitla = kaliteKapisiniDegerlendir({
      plan,
      testSonuclari: aday.kanitReferanslari.testKimlikleri
        .map((testKimligi) => ({ testKimligi, durum: "PASS" })),
    });
    assert.equal(gecmisKanitla.tamamlanabilirMi, false);
    assert.ok(gecmisKanitla.nedenKodlari.includes("TEST_SONUCU_EKSIK"));

    const yeniTestBasarisiz = kaliteKapisiniDegerlendir({
      plan,
      testSonuclari: [{ testKimligi: "TEST-TBP-600-01", durum: "FAIL" }],
    });
    assert.equal(yeniTestBasarisiz.tamamlanabilirMi, false);
    assert.deepEqual(yeniTestBasarisiz.nedenKodlari, ["TEST_BASARISIZ"]);
  });
});
