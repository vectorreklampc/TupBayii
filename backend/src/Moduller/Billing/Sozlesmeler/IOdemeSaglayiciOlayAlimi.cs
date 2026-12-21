namespace TupBayiProje.Moduller.Billing.Sozlesmeler;

// TBP-169 / sozlesme §5: provider webhook inbox'inin module contract'i.
// Implementasyon Billing.Altyapi'dadir: ham govde + basliklar adapter'in
// imza dogrulamasina verilir; dogrulanmis olay providerOlayId dedup +
// append-only odeme_saglayici_olayi kaydiyla tek transaction'da state'e
// uygulanir veya karantinaya alinir. Baslik secimi adapter'a aittir —
// contract ham malzemeyi oldugu gibi tasir (Sozlesmeler -> yalniz Ortak
// kurali geregi Domain tipi tasiyamaz).
public interface IOdemeSaglayiciOlayAlimi
{
    Task<OdemeOlayAlimSonucu> OlayAlAsync(
        ReadOnlyMemory<byte> hamGovde,
        IReadOnlyDictionary<string, string> basliklar,
        CancellationToken iptal = default);
}
