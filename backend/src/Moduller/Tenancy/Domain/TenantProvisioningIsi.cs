namespace TupBayiProje.Moduller.Tenancy.Domain;

// SOT-PRV-001 / SM-TEN-001: tenant provisioning is durumu Master DB'de tek otoritedir.
// State yalniz tanimli transition metodlariyla degisir; public setter yoktur, joker gecis yoktur.
// Gecersiz gecis state veya yan etki birakmadan PRV_GECIS_GECERSIZ uretir (fail-closed).
public sealed class TenantProvisioningIsi
{
    public const string HataKoduGecisGecersiz = "PRV_GECIS_GECERSIZ";
    public const string HataKoduHataKoduBos = "PRV_HATA_KODU_GECERSIZ";

    // son_hata_kodu kolon siniri (varchar(128)); sinir gecilince DB reddi yerine
    // gecis oncesi domain reddi gerekir — aksi halde bellekte gecmis, kalici olmamis durum kalir.
    public const int MaxHataKoduUzunlugu = 128;

    private static readonly Dictionary<ProvisioningDurumu, ProvisioningDurumu[]> GecisGrafigi =
        new Dictionary<ProvisioningDurumu, ProvisioningDurumu[]>
        {
            // ADR-016: is kuyruga alinir, worker uzerine alir, retry yalniz Hatali uzerinden
            // sinirli olarak tekrar kuyruga doner; terminal durumlarin cikisi yoktur.
            [ProvisioningDurumu.Kuyrukta] = [ProvisioningDurumu.Calisiyor, ProvisioningDurumu.IptalEdildi],
            [ProvisioningDurumu.Calisiyor] = [ProvisioningDurumu.Tamamlandi, ProvisioningDurumu.Hatali, ProvisioningDurumu.Basarisiz],
            [ProvisioningDurumu.Hatali] = [ProvisioningDurumu.Kuyrukta, ProvisioningDurumu.Basarisiz],
            [ProvisioningDurumu.Tamamlandi] = [],
            [ProvisioningDurumu.Basarisiz] = [],
            [ProvisioningDurumu.IptalEdildi] = [],
        };

    private TenantProvisioningIsi(Guid id, Guid tenantId, DateTimeOffset olusturmaZamani)
    {
        Id = id;
        TenantId = tenantId;
        Durum = ProvisioningDurumu.Kuyrukta;
        DenemeSayisi = 0;
        OlusturmaZamani = olusturmaZamani;
        GuncellemeZamani = olusturmaZamani;
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public ProvisioningDurumu Durum { get; private set; }

    public int DenemeSayisi { get; private set; }

    public string? SonHataKodu { get; private set; }

    public DateTimeOffset OlusturmaZamani { get; private set; }

    public DateTimeOffset GuncellemeZamani { get; private set; }

    public static TenantProvisioningIsi KuyrugaAl(Guid tenantId, DateTimeOffset simdi)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("Tenant kimligi bos olamaz.", nameof(tenantId));
        }

        return new TenantProvisioningIsi(Guid.CreateVersion7(), tenantId, simdi.ToUniversalTime());
    }

    // Worker isi uzerine alir; kuyruk disindaki durumlardan calistirmaya gecilemez.
    public void CalistirmayaAl(DateTimeOffset simdi) => GecisYap(ProvisioningDurumu.Calisiyor, simdi);

    // Basariyla biten is tek yonde terminale gider.
    public void Tamamla(DateTimeOffset simdi) => GecisYap(ProvisioningDurumu.Tamamlandi, simdi);

    // Transient hata: deneme sayisi artar, hata kodu gorunur kalir; retry karari cagiran katmanindadir.
    public void HataIleDusur(string hataKodu, DateTimeOffset simdi)
    {
        HataKoduDogrula(hataKodu);

        GecisYap(ProvisioningDurumu.Hatali, simdi);
        DenemeSayisi++;
        SonHataKodu = hataKodu;
    }

    // Sinirli retry: yalniz Hatali durumu tekrar kuyruga donebilir; Calisiyor'dan dogrudan kuyruga alinmaz.
    public void TekrarKuyrugaAl(DateTimeOffset simdi) => GecisYap(ProvisioningDurumu.Kuyrukta, simdi);

    // Kurtarilamaz hata veya retry limiti dolunca insan mudahalesi gerektiren terminal durum.
    public void BasarisizYap(string hataKodu, DateTimeOffset simdi)
    {
        HataKoduDogrula(hataKodu);

        GecisYap(ProvisioningDurumu.Basarisiz, simdi);
        SonHataKodu = hataKodu;
    }

    // Baslamamis is iptal edilebilir; baslayan is iptal edilemez (Basarisiz yolu izlenir).
    public void IptalEt(DateTimeOffset simdi) => GecisYap(ProvisioningDurumu.IptalEdildi, simdi);

    private static void HataKoduDogrula(string hataKodu)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(hataKodu);
        if (hataKodu.Length > MaxHataKoduUzunlugu)
        {
            throw new ArgumentException(
                $"{HataKoduHataKoduBos}: hata kodu {MaxHataKoduUzunlugu} karakteri asamaz.", nameof(hataKodu));
        }
    }

    private void GecisYap(ProvisioningDurumu hedef, DateTimeOffset simdi)
    {
        if (!GecisGrafigi.TryGetValue(Durum, out var hedefler) || !hedefler.Contains(hedef))
        {
            throw new InvalidOperationException($"{HataKoduGecisGecersiz}: {Durum} durumundan {hedef} durumuna gecis tanimli degil.");
        }

        Durum = hedef;
        GuncellemeZamani = simdi.ToUniversalTime();
    }
}
