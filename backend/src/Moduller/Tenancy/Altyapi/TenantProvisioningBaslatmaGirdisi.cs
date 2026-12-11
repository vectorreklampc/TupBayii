namespace TupBayiProje.Moduller.Tenancy.Altyapi;

// TBP-69: provisioning baslatma girdisi. Control-plane hedef sunucu ve adlari verir;
// secret_referansi istemciden alinmaz — tenant_id'den turetilir (DB kisidiyla ayni).
public sealed record TenantProvisioningBaslatmaGirdisi(
    string Sunucu,
    int Port,
    string VeritabaniAdi,
    string KullaniciAdi);
