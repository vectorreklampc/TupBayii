using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Tenancy.Altyapi;

// TBP-62: fiziksel tenant DB parolasinin dogrulanmis baglam uzerinden okunma siniridir.
// Kompozisyon kokunden denetimli okuma yolu (TenantSecretOkumaYolu) veya dogrudan saglayici
// baglanir; resolver secret'in nasil yetkilendirildigini bilmez. Raw tenant/ref kabul etmez.
public interface ITenantVeritabaniParolaOkuyucu
{
    Task<TenantVeritabaniParolasi> OkuAsync(
        DogrulanmisTenantBaglami tenantBaglami,
        CancellationToken cancellationToken = default);
}
