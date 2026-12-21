namespace TupBayiProje.Moduller.Licensing.Domain;

// SOT-LIC-001 / SM-SUB-001: abonelik durumu Master DB'de tek otoritedir.
// State yalniz tanimli transition metodlariyla degisir; public setter yoktur, joker gecis yoktur.
// Gecersiz gecis state veya yan etki birakmadan SUB_GECIS_GECERSIZ uretir (fail-closed).
// Plan parametreleri (trial/donem/grace sureleri, cihaz limiti) abonelik yaratilirken
// snapshot olarak tasirinir — degerler politika kararidir (TBP-166 §8), makine sabittir.
public sealed class Abonelik
{
    public const string HataKoduGecisGecersiz = "SUB_GECIS_GECERSIZ";

    public const string HataKoduDonemBitisYok = "SUB_DONEM_BITIS_YOK";

    private static readonly Dictionary<AbonelikDurumu, AbonelikDurumu[]> GecisGrafigi =
        new Dictionary<AbonelikDurumu, AbonelikDurumu[]>
        {
            // TBP-166 §2.1 + TBP-171 SUB-T10: Trial -> Aktif (SUB-T01 odeme), SuresiDoldu
            // (SUB-T02 worker), Askida (SUB-T06 operator), Iptal (SUB-T09). Aktif -> Aktif
            // (SUB-T10 erken yenileme), Grace (SUB-T03 worker), Askida (SUB-T06), Iptal
            // (SUB-T09). Grace -> Aktif (SUB-T04 odeme), Askida (SUB-T05 worker veya T06),
            // Iptal (SUB-T09). Askida -> Aktif (SUB-T07 operator veya odeme), Iptal
            // (SUB-T08). Terminallerin cikisi yoktur.
            [AbonelikDurumu.Trial] = [AbonelikDurumu.Aktif, AbonelikDurumu.SuresiDoldu, AbonelikDurumu.Askida, AbonelikDurumu.Iptal],
            [AbonelikDurumu.Aktif] = [AbonelikDurumu.Aktif, AbonelikDurumu.Grace, AbonelikDurumu.Askida, AbonelikDurumu.Iptal],
            [AbonelikDurumu.Grace] = [AbonelikDurumu.Aktif, AbonelikDurumu.Askida, AbonelikDurumu.Iptal],
            [AbonelikDurumu.Askida] = [AbonelikDurumu.Aktif, AbonelikDurumu.Iptal],
            [AbonelikDurumu.Iptal] = [],
            [AbonelikDurumu.SuresiDoldu] = [],
        };

    private Abonelik(
        Guid id,
        Guid tenantId,
        int trialSuresiGun,
        int donemSuresiGun,
        int graceSuresiGun,
        int cihazLimiti,
        DateTimeOffset olusturmaZamani)
    {
        Id = id;
        TenantId = tenantId;
        Durum = AbonelikDurumu.Trial;
        TrialSuresiGun = trialSuresiGun;
        DonemSuresiGun = donemSuresiGun;
        GraceSuresiGun = graceSuresiGun;
        CihazLimiti = cihazLimiti;
        TrialBitisZamani = olusturmaZamani.AddDays(trialSuresiGun);
        OlusturmaZamani = olusturmaZamani;
        GuncellemeZamani = olusturmaZamani;
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public AbonelikDurumu Durum { get; private set; }

    public int TrialSuresiGun { get; private set; }

    public int DonemSuresiGun { get; private set; }

    public int GraceSuresiGun { get; private set; }

    public int CihazLimiti { get; private set; }

    public DateTimeOffset TrialBitisZamani { get; private set; }

    public DateTimeOffset? DonemBitisZamani { get; private set; }

    public DateTimeOffset? GraceBitisZamani { get; private set; }

    // En son aboneligi aktife tasiyan Billing niyeti — izlenebilirlik;
    // cross-module referans, FK yok.
    public Guid? SonOdemeNiyetiId { get; private set; }

    public DateTimeOffset OlusturmaZamani { get; private set; }

    public DateTimeOffset GuncellemeZamani { get; private set; }

    public static Abonelik Baslat(
        Guid tenantId,
        int trialSuresiGun,
        int donemSuresiGun,
        int graceSuresiGun,
        int cihazLimiti,
        DateTimeOffset simdi)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("Tenant kimligi bos olamaz.", nameof(tenantId));
        }

        if (trialSuresiGun < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(trialSuresiGun), "SUB_PLAN_GECERSIZ: trial suresi negatif olamaz.");
        }

        if (donemSuresiGun <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(donemSuresiGun), "SUB_PLAN_GECERSIZ: donem suresi pozitif olmali.");
        }

        if (graceSuresiGun < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(graceSuresiGun), "SUB_PLAN_GECERSIZ: grace suresi negatif olamaz.");
        }

        if (cihazLimiti <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(cihazLimiti), "SUB_PLAN_GECERSIZ: cihaz limiti pozitif olmali.");
        }

        var zaman = simdi.ToUniversalTime();
        return new Abonelik(
            Guid.CreateVersion7(), tenantId, trialSuresiGun, donemSuresiGun, graceSuresiGun, cihazLimiti, zaman);
    }

    // SUB-T01/T04/T07 odeme kolu: dogrulanmis odeme aboneligi aktife tasir ve yeni donemi baslar.
    // Kanit referansi zorunludur — Billing'in Basarili niyetinin id'si kaydedilir;
    // cross-module baglanti plain Guid'dir, kanit dogrulamasi Billing sinirinda yapilir (INV-PAY-001).
    // Operator askisi kaldirma kolu SUB-T07'nin command kismi AskidanIade'dir.
    // Aktif durumdaki odeme bildirimi bu kolun degil SUB-T10 OdemeIleYenile'nin
    // isidir — dedup ve monotonik bitis korumalari orada yasar; Aktif'ten cagri
    // reddedilir (grafikteki Aktif->Aktif self-loop yalniz yenileme kolunundur).
    public void OdemeIleAktiflestir(Guid odemeNiyetiId, DateTimeOffset yeniDonemBitis, DateTimeOffset simdi)
    {
        if (odemeNiyetiId == Guid.Empty)
        {
            throw new ArgumentException("Odeme niyeti kimligi bos olamaz.", nameof(odemeNiyetiId));
        }

        if (Durum == AbonelikDurumu.Aktif)
        {
            throw new InvalidOperationException(
                $"{HataKoduGecisGecersiz}: Aktif abonelikte odeme bildirimi yenileme koluna aittir (SUB-T10).");
        }

        GecisYap(AbonelikDurumu.Aktif, simdi);
        DonemBitisZamani = yeniDonemBitis.ToUniversalTime();
        GraceBitisZamani = null;
        SonOdemeNiyetiId = odemeNiyetiId;
    }

    // SUB-T10: abonelik aktifken sonraki donemin odemesi — kesinti olmadan
    // yeniler; bitis mevcut donemBitis'ten uzar, odeme gununden degil. Yeni
    // bitis event'te tasinir (hesap intent yaratiminda yapilir).
    // Idempotency (INV-PAY-002): ayni niyet id'sinin tekrari veya mevcut
    // bitisten buyuk olmayan bitis tasiyan bildirim eski/tekrar sayilir —
    // hicbir alan degismez (sessiz geri alma yok). Yalniz Aktif'ten cagrilir;
    // Trial/Grace/Askida odeme kolu OdemeIleAktiflestir'dir.
    public void OdemeIleYenile(Guid odemeNiyetiId, DateTimeOffset yeniDonemBitis, DateTimeOffset simdi)
    {
        if (odemeNiyetiId == Guid.Empty)
        {
            throw new ArgumentException("Odeme niyeti kimligi bos olamaz.", nameof(odemeNiyetiId));
        }

        if (Durum != AbonelikDurumu.Aktif)
        {
            throw new InvalidOperationException(
                $"{HataKoduGecisGecersiz}: {Durum} durumundan yenileme gecisi tanimli degil.");
        }

        if (DonemBitisZamani is null)
        {
            // Aktif abonelikte bitis her zaman doludur — bos olmasi veri
            // butunlugu ihlalidir; sessiz iyilestirme yerine fail-closed.
            // Dedup no-op'undan once gelir: bozuk kayitta tekrar bildirim
            // bile sessiz no-op'a donusmemeli, ihlal gorunur kalmali.
            throw new InvalidOperationException(
                $"{HataKoduDonemBitisYok}: aktif abonelikte donem bitisi eksik.");
        }

        if (odemeNiyetiId == SonOdemeNiyetiId)
        {
            return;
        }

        var bitis = yeniDonemBitis.ToUniversalTime();
        if (bitis <= DonemBitisZamani)
        {
            return;
        }

        GecisYap(AbonelikDurumu.Aktif, simdi);
        DonemBitisZamani = bitis;
        SonOdemeNiyetiId = odemeNiyetiId;
    }

    // SUB-T02: trial suresi odeme olmadan doldu.
    public void SuresiDoldur(DateTimeOffset simdi) => GecisYap(AbonelikDurumu.SuresiDoldu, simdi);

    // SUB-T03: donem bitti, yenileme odemesi dogrulanmadi — grace penceresi acilir.
    public void GraceBaslat(DateTimeOffset simdi)
    {
        var zaman = simdi.ToUniversalTime();
        GecisYap(AbonelikDurumu.Grace, zaman);
        GraceBitisZamani = zaman.AddDays(GraceSuresiGun);
    }

    // SUB-T05 (worker) ve SUB-T06 (operator): askiya alma.
    public void AskiyaAl(DateTimeOffset simdi) => GecisYap(AbonelikDurumu.Askida, simdi);

    // SUB-T07 operator kolu: aski nedeni kaldirildi. Yalniz Askida'dan gider —
    // Aktif hedeflerinin diger kolu odemedir (OdemeIleAktiflestir); operator iadesi
    // Trial veya Grace'den odemeyi atlayarak aktiflesemez.
    public void AskidanIade(DateTimeOffset simdi)
    {
        if (Durum != AbonelikDurumu.Askida)
        {
            throw new InvalidOperationException(
                $"{HataKoduGecisGecersiz}: {Durum} durumundan operator iade gecisi tanimli degil.");
        }

        Durum = AbonelikDurumu.Aktif;
        GuncellemeZamani = simdi.ToUniversalTime();
    }

    // SUB-T08/T09: iptal terminaldir; iade karari Billing'in isidir.
    public void IptalEt(DateTimeOffset simdi) => GecisYap(AbonelikDurumu.Iptal, simdi);

    private void GecisYap(AbonelikDurumu hedef, DateTimeOffset simdi)
    {
        if (!GecisGrafigi.TryGetValue(Durum, out var hedefler) || !hedefler.Contains(hedef))
        {
            throw new InvalidOperationException(
                $"{HataKoduGecisGecersiz}: {Durum} durumundan {hedef} durumuna gecis tanimli degil.");
        }

        Durum = hedef;
        GuncellemeZamani = simdi.ToUniversalTime();
    }
}
