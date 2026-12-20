namespace TupBayiProje.Moduller.Licensing.Domain;

// SOT-LIC-001 / SM-LIC-001: lisans durumu Master DB'de tek otoritedir ve cihaz
// aktivasyonu ile lisans enforcement sorgusunun tek authoritative kaynagidir.
// Abonelik gecislerinin lisans yan etkileri ayni Master DB transaction'inda
// commit edilir (TBP-166 §2.2); ara durum yapısal olarak engellidir.
public sealed class Lisans
{
    public const string HataKoduGecisGecersiz = "LIC_GECIS_GECERSIZ";

    private static readonly Dictionary<LisansDurumu, LisansDurumu[]> GecisGrafigi =
        new Dictionary<LisansDurumu, LisansDurumu[]>
        {
            // TBP-166 §2.2: Beklemede -> Aktif (LIC-T01 abonelik Trial/Aktif),
            // Aktif <-> Askida (T02/T03 abonelik aski/iade), tum canli durumlar ->
            // GeriAlindi (T04 abonelik terminal veya operator revoke). Terminal cikisi yoktur.
            [LisansDurumu.Beklemede] = [LisansDurumu.Aktif, LisansDurumu.GeriAlindi],
            [LisansDurumu.Aktif] = [LisansDurumu.Askida, LisansDurumu.GeriAlindi],
            [LisansDurumu.Askida] = [LisansDurumu.Aktif, LisansDurumu.GeriAlindi],
            [LisansDurumu.GeriAlindi] = [],
        };

    private Lisans(Guid id, Guid abonelikId, Guid tenantId, DateTimeOffset olusturmaZamani)
    {
        Id = id;
        AbonelikId = abonelikId;
        TenantId = tenantId;
        Durum = LisansDurumu.Beklemede;
        OlusturmaZamani = olusturmaZamani;
        GuncellemeZamani = olusturmaZamani;
    }

    public Guid Id { get; private set; }

    public Guid AbonelikId { get; private set; }

    // Bagli aboneligin tenant'i — cihaz eslesmesinin tenant sinirini DB'de
    // composite FK ile zorlamak icin redundant tasirilir (uyumsuzluk imkansizdir:
    // deger abonelik instance'indan gelir).
    public Guid TenantId { get; private set; }

    public LisansDurumu Durum { get; private set; }

    public DateTimeOffset OlusturmaZamani { get; private set; }

    public DateTimeOffset GuncellemeZamani { get; private set; }

    public static Lisans Olustur(Abonelik abonelik, DateTimeOffset simdi)
    {
        ArgumentNullException.ThrowIfNull(abonelik);

        return new Lisans(
            Guid.CreateVersion7(), abonelik.Id, abonelik.TenantId, simdi.ToUniversalTime());
    }

    // LIC-T01: abonelik Trial veya Aktif'e gectiginde lisans aktiflenir.
    public void Aktiflestir(DateTimeOffset simdi) => GecisYap(LisansDurumu.Aktif, simdi);

    // LIC-T02: abonelik askiya alindiginda lisans ayni transaction'da askiya gider.
    public void AskiyaAl(DateTimeOffset simdi) => GecisYap(LisansDurumu.Askida, simdi);

    // LIC-T04: abonelik terminali veya operator revoke — terminal; yeni lisans yeni kayittir.
    public void GeriAl(DateTimeOffset simdi) => GecisYap(LisansDurumu.GeriAlindi, simdi);

    private void GecisYap(LisansDurumu hedef, DateTimeOffset simdi)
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
