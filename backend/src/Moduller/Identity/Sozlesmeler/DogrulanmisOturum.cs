namespace TupBayiProje.Moduller.Identity.Sozlesmeler;

// Tenant kimligi yalniz dogrulanmis Identity kaydindan sunucuda turetilir (TBP-249 yorum 11167).
// Constructor internal tutulur ve yalniz Identity.Altyapi'ya aciktir: bu tip istemci tarafindan uretilebilen bir
// tenant authority degildir; request tenant baglamini Tenancy resolver'i Master kaydindan kurar.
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
