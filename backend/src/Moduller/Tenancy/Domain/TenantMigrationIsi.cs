namespace TupBayiProje.Moduller.Tenancy.Domain;

// TBP-67 / SOT-PRV-001 / ADR-016: tek tenant'in tek hedef surume migration isi.
// Provisioning ile ayni durum makinesini kullanir (Kuyrukta->Calisiyor->sonuc);
// tenant basina ayni anda en fazla bir canli is vardir (kismi unique kisiti DB'de
// zorlar) ve (tenant_id, hedef_surum_id) cifti tektir — ayni hedefe ikinci kuyruk
// kaydi sessiz cakisma yerine atomic unique red alir.
public sealed class TenantMigrationIsi
{
    public const string HataKoduGecisGecersiz = "MIG_IS_GECIS_GECERSIZ";
    public const string HataKoduHataKoduGecersiz = "MIG_IS_HATA_KODU_GECERSIZ";
    public const string HataKoduHedefSurumGecersiz = "MIG_IS_HEDEF_SURUM_GECERSIZ";

    // son_hata_kodu kolon siniri (varchar(128)); sinir gecilince DB reddi yerine
    // gecis oncesi domain reddi gerekir.
    public const int MaxHataKoduUzunlugu = 128;

    private static readonly Dictionary<ProvisioningDurumu, ProvisioningDurumu[]> GecisGrafigi =
        new Dictionary<ProvisioningDurumu, ProvisioningDurumu[]>
        {
            // Provisioning ile ayni yasam dongusu: queue claim'i, retry yalniz Hatali
            // uzerinden sinirli tekrar kuyruga doner; terminal durumlarin cikisi yoktur.
            [ProvisioningDurumu.Kuyrukta] = [ProvisioningDurumu.Calisiyor, ProvisioningDurumu.IptalEdildi],
            [ProvisioningDurumu.Calisiyor] = [ProvisioningDurumu.Tamamlandi, ProvisioningDurumu.Hatali, ProvisioningDurumu.Basarisiz],
            [ProvisioningDurumu.Hatali] = [ProvisioningDurumu.Kuyrukta, ProvisioningDurumu.Basarisiz],
            [ProvisioningDurumu.Tamamlandi] = [],
            [ProvisioningDurumu.Basarisiz] = [],
            [ProvisioningDurumu.IptalEdildi] = [],
        };

    private TenantMigrationIsi(Guid id, Guid tenantId, string hedefSurumId, DateTimeOffset olusturmaZamani)
    {
        Id = id;
        TenantId = tenantId;
        HedefSurumId = hedefSurumId;
        Durum = ProvisioningDurumu.Kuyrukta;
        DenemeSayisi = 0;
        OlusturmaZamani = olusturmaZamani;
        GuncellemeZamani = olusturmaZamani;
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public string HedefSurumId { get; private set; }

    public ProvisioningDurumu Durum { get; private set; }

    public int DenemeSayisi { get; private set; }

    public string? SonHataKodu { get; private set; }

    public DateTimeOffset OlusturmaZamani { get; private set; }

    public DateTimeOffset GuncellemeZamani { get; private set; }

    public static TenantMigrationIsi KuyrugaAl(Guid tenantId, string hedefSurumId, DateTimeOffset simdi)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("Tenant kimligi bos olamaz.", nameof(tenantId));
        }

        SurumKimligiDogrulayici.Dogrula(hedefSurumId, HataKoduHedefSurumGecersiz, nameof(hedefSurumId));
        return new TenantMigrationIsi(Guid.CreateVersion7(), tenantId, hedefSurumId, simdi.ToUniversalTime());
    }

    public void CalistirmayaAl(DateTimeOffset simdi) => GecisYap(ProvisioningDurumu.Calisiyor, simdi);

    public void Tamamla(DateTimeOffset simdi) => GecisYap(ProvisioningDurumu.Tamamlandi, simdi);

    // Transient hata: deneme sayaci artar, kayitli hata kodu tasir, Hatali'den
    // TekrarKuyrugaAl ile sinirli retry'ye doner.
    public void HataIleDusur(string hataKodu, DateTimeOffset simdi)
    {
        HataKoduDogrula(hataKodu);
        GecisYap(ProvisioningDurumu.Hatali, simdi, hataKodu);
        DenemeSayisi++;
    }

    // Hatali durumundaki isi kuyruga geri alir (bounded retry karari cagirana aittir).
    public void TekrarKuyrugaAl(DateTimeOffset simdi) => GecisYap(ProvisioningDurumu.Kuyrukta, simdi);

    // Kalici hata: retry ile duzelmeyecek sinif (or. hedef surumun geride kaldigi).
    public void BasarisizYap(string hataKodu, DateTimeOffset simdi)
    {
        HataKoduDogrula(hataKodu);
        GecisYap(ProvisioningDurumu.Basarisiz, simdi, hataKodu);
    }

    public void IptalEt(DateTimeOffset simdi) => GecisYap(ProvisioningDurumu.IptalEdildi, simdi);

    private void GecisYap(ProvisioningDurumu hedef, DateTimeOffset simdi, string? hataKodu = null)
    {
        if (!GecisGrafigi[Durum].Contains(hedef))
        {
            // Fail-closed: gecersiz gecis mevcut state'i ve sayaclari degistirmez.
            throw new InvalidOperationException(
                $"{HataKoduGecisGecersiz}: {Durum} durumundan {hedef} durumuna gecilemez.");
        }

        Durum = hedef;
        SonHataKodu = hataKodu;
        GuncellemeZamani = simdi.ToUniversalTime();
    }

    private static void HataKoduDogrula(string hataKodu)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(hataKodu);
        if (hataKodu.Length > MaxHataKoduUzunlugu)
        {
            throw new ArgumentException(
                $"{HataKoduHataKoduGecersiz}: hata kodu {MaxHataKoduUzunlugu} karakteri asamaz.", nameof(hataKodu));
        }
    }
}
