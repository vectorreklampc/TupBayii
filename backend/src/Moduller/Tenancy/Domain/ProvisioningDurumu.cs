namespace TupBayiProje.Moduller.Tenancy.Domain;

// SOT-PRV-001: provisioning is durumu. Serbest metin degil kapali enum'dur;
// gecis grafigi TenantProvisioningIsi uzerinden zorlanir.
public enum ProvisioningDurumu
{
    Kuyrukta = 0,
    Calisiyor = 1,
    Hatali = 2,
    Tamamlandi = 3,
    Basarisiz = 4,
    IptalEdildi = 5,
}
