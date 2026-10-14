namespace TupBayiProje.Moduller.Tenancy.Domain;

// SOT-TEN-001: bir tenant'in fiziksel veritabani kaydi. Her tenant'in en fazla bir kaydi olur.
// TBP-60: baglanti metadata'si ve secret referansi; parola veya connection string tutulmaz.
// Metadata alanlari ya hep bos ya hep doludur; degismezler Master DB kisitlarinda zorlanir.
public sealed class TenantVeritabani
{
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
}
