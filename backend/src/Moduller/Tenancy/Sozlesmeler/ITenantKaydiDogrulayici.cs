namespace TupBayiProje.Moduller.Tenancy.Sozlesmeler;

// SOT-TEN-001: diger moduller tenant varligini yalniz bu contract ile Tenancy'ye sorar; Tenancy tablosu okunmaz.
// Bos kimlik ve bulunmayan kayit false doner; cagiran fail-closed reddeder.
public interface ITenantKaydiDogrulayici
{
    Task<bool> TenantKaydiVarMiAsync(Guid tenantId, CancellationToken cancellationToken = default);
}
