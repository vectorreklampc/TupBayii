namespace TupBayiProje.Moduller.Tenancy.Sozlesmeler;

// Tenant kimligi yalniz dogrulanmis Identity kaydindan sunucuda turetilir (TBP-249 yorum 11167).
// Constructor internal tutulur: bu tip, istemci tarafindan uretilebilen bir tenant authority degildir.
public sealed record DogrulanmisOturum
{
    internal DogrulanmisOturum(Guid oturumId, Guid kullaniciId, Guid tenantId, DateTimeOffset sonaErmeZamani)
    {
        OturumId = oturumId;
        KullaniciId = kullaniciId;
        TenantId = tenantId;
        SonaErmeZamani = sonaErmeZamani;
    }

    public Guid OturumId { get; }
    public Guid KullaniciId { get; }
    public Guid TenantId { get; }
    public DateTimeOffset SonaErmeZamani { get; }
}
