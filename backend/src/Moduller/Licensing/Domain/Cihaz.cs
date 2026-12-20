namespace TupBayiProje.Moduller.Licensing.Domain;

// SOT-DEV-001 / SM-DEV-001: cihaz aktivasyon/limit/revoke state'i Master DB'de
// tek otoritedir. GeriAlindi terminaldir — revoke edilmis cihaz yeniden
// aktive edilemez; yeni kayit yeni Cihaz satiridir (TBP-166 §2.3).
public sealed class Cihaz
{
    public const string HataKoduGecisGecersiz = "DEV_GECIS_GECERSIZ";
    public const int MaksimumAdUzunlugu = 128;

    private static readonly Dictionary<CihazDurumu, CihazDurumu[]> GecisGrafigi =
        new Dictionary<CihazDurumu, CihazDurumu[]>
        {
            // TBP-166 §2.3: Kayitli -> Aktif (DEV-T01 ilk aktivasyon; limit ve lisans
            // guard'i servis katmaninda dogrulanir), Aktif <-> Askida (T02/T03),
            // tum durumlar -> GeriAlindi (T04 revoke). Terminal cikisi yoktur.
            [CihazDurumu.Kayitli] = [CihazDurumu.Aktif, CihazDurumu.GeriAlindi],
            [CihazDurumu.Aktif] = [CihazDurumu.Askida, CihazDurumu.GeriAlindi],
            [CihazDurumu.Askida] = [CihazDurumu.Aktif, CihazDurumu.GeriAlindi],
            [CihazDurumu.GeriAlindi] = [],
        };

    private Cihaz(Guid id, Guid tenantId, Guid lisansId, string ad, DateTimeOffset olusturmaZamani)
    {
        Id = id;
        TenantId = tenantId;
        LisansId = lisansId;
        Ad = ad;
        Durum = CihazDurumu.Kayitli;
        OlusturmaZamani = olusturmaZamani;
        GuncellemeZamani = olusturmaZamani;
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public Guid LisansId { get; private set; }

    public string Ad { get; private set; }

    public CihazDurumu Durum { get; private set; }

    public DateTimeOffset? AktivasyonZamani { get; private set; }

    public DateTimeOffset? GeriAlmaZamani { get; private set; }

    public DateTimeOffset OlusturmaZamani { get; private set; }

    public DateTimeOffset GuncellemeZamani { get; private set; }

    public static Cihaz Kaydet(Lisans lisans, string ad, DateTimeOffset simdi)
    {
        ArgumentNullException.ThrowIfNull(lisans);
        ArgumentException.ThrowIfNullOrWhiteSpace(ad);
        if (ad.Length > MaksimumAdUzunlugu)
        {
            throw new ArgumentException(
                $"DEV_AD_GECERSIZ: cihaz adi {MaksimumAdUzunlugu} karakteri asamaz.", nameof(ad));
        }

        // Tenant sahipligi lisanstan miras alinir — baska tenant'in lisansina
        // cihaz baglanmasi API seviyesinde imkansiz, DB'de composite FK ile zorlanir.
        return new Cihaz(
            Guid.CreateVersion7(), lisans.TenantId, lisans.Id, ad, simdi.ToUniversalTime());
    }

    // DEV-T01/T03: aktivasyon. Lisans Aktif ve limit guard'u cagiran katmanda
    // dogrulanir (CIHAZ_LIMIT_ASIMI); makine yalniz durum gecisini korur.
    public void Aktiflestir(DateTimeOffset simdi)
    {
        GecisYap(CihazDurumu.Aktif, simdi);
        AktivasyonZamani = simdi.ToUniversalTime();
    }

    // DEV-T02: operator askisi veya lisans askisi.
    public void AskiyaAl(DateTimeOffset simdi) => GecisYap(CihazDurumu.Askida, simdi);

    // DEV-T04: revoke — terminal; geri alinamaz.
    public void GeriAl(DateTimeOffset simdi)
    {
        GecisYap(CihazDurumu.GeriAlindi, simdi);
        GeriAlmaZamani = simdi.ToUniversalTime();
    }

    private void GecisYap(CihazDurumu hedef, DateTimeOffset simdi)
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
