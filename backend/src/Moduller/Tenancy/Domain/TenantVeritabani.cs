namespace TupBayiProje.Moduller.Tenancy.Domain;

// SOT-TEN-001: bir tenant'in fiziksel veritabani kaydi. Her tenant'in en fazla bir kaydi olur.
// TBP-60: baglanti metadata'si ve secret referansi; parola veya connection string tutulmaz.
// Metadata alanlari ya hep bos ya hep doludur; degismezler Master DB kisitlarinda zorlanir.
public sealed class TenantVeritabani
{
    public const string HataKoduBaglantiGecersiz = "TENANT_BAGLANTI_GECERSIZ";

    private static readonly System.Text.RegularExpressions.Regex AdDeseni = new(
        "^[a-z_][a-z0-9_]*$",
        System.Text.RegularExpressions.RegexOptions.Compiled | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private TenantVeritabani(Guid id, Guid tenantId)
    {
        Id = id;
        TenantId = tenantId;
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public string? Sunucu { get; private set; }

    public int? Port { get; private set; }

    public string? VeritabaniAdi { get; private set; }

    public string? KullaniciAdi { get; private set; }

    public string? SecretReferansi { get; private set; }

    public static TenantVeritabani Olustur(Guid tenantId)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("Tenant kimligi bos olamaz.", nameof(tenantId));
        }

        return new(Guid.CreateVersion7(), tenantId);
    }

    // TBP-69: baglanti metadata'sini tek parca yazar — Master DB
    // ck_tenant_veritabani_* kisitlariyla ayni dogrulamalari domain'de uygular,
    // secret_referansi tenant_id'den turetilir (istemciden deger alinmaz).
    public void BaglantiYaz(string sunucu, int port, string veritabaniAdi, string kullaniciAdi)
    {
        if (string.IsNullOrWhiteSpace(sunucu) || sunucu.Any(char.IsControl))
        {
            throw new ArgumentException($"{HataKoduBaglantiGecersiz}: sunucu bos veya kontrol karakteri iceremez.", nameof(sunucu));
        }

        if (port is < 1 or > 65535)
        {
            throw new ArgumentOutOfRangeException(nameof(port), $"{HataKoduBaglantiGecersiz}: port 1-65535 araliginda olmalidir.");
        }

        if (string.IsNullOrEmpty(veritabaniAdi) || !AdDeseni.IsMatch(veritabaniAdi))
        {
            throw new ArgumentException($"{HataKoduBaglantiGecersiz}: veritabani adi '^[a-z_][a-z0-9_]*$' desenine uymalidir.", nameof(veritabaniAdi));
        }

        if (string.IsNullOrEmpty(kullaniciAdi) || !AdDeseni.IsMatch(kullaniciAdi))
        {
            throw new ArgumentException($"{HataKoduBaglantiGecersiz}: kullanici adi '^[a-z_][a-z0-9_]*$' desenine uymalidir.", nameof(kullaniciAdi));
        }

        Sunucu = sunucu;
        Port = port;
        VeritabaniAdi = veritabaniAdi;
        KullaniciAdi = kullaniciAdi;
        SecretReferansi = $"tenants/{TenantId}/db";
    }
}
