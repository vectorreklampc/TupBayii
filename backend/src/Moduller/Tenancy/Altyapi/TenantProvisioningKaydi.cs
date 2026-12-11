using TupBayiProje.Moduller.Tenancy.Domain;

namespace TupBayiProje.Moduller.Tenancy.Altyapi;

// TBP-69 / SOT-PRV-001: provisioning isinin okuma modeli. Varlik durumunu tasir;
// authoritative kaynak degil, Master DB satirinin goruntusudur.
public sealed record TenantProvisioningKaydi(
    Guid IsId,
    Guid TenantId,
    ProvisioningDurumu Durum,
    int DenemeSayisi,
    string? SonHataKodu,
    DateTimeOffset OlusturmaZamani,
    DateTimeOffset GuncellemeZamani);
