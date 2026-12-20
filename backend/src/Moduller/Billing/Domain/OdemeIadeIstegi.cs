namespace TupBayiProje.Moduller.Billing.Domain;

// TBP-168: provider'a giden iade istegi (PAY-T06). SaglayiciDenemeId iade
// edilecek provider tahsilatinin referansidir (DenemeBaslatAsync Kabul
// donusu) — bir niyetin birden fazla denemesi olabileceginden provider
// islemi bu referansla secilir. IadeReferansi iadenin intent/idempotency
// anahtaridir (INV-FIN-004): ayni iadenin transport retry'larinda sabit
// kalir. Sonuc webhook olayi ile gelir; bu kayit yalniz provider cagrisinin
// parametrelerini tasir.
public sealed record OdemeIadeIstegi
{
    public OdemeIadeIstegi(
        Guid odemeNiyetiId,
        string saglayiciDenemeId,
        decimal tutar,
        string paraBirimi,
        string iadeReferansi)
    {
        if (odemeNiyetiId == Guid.Empty)
        {
            throw new ArgumentException("Odeme niyeti kimligi bos olamaz.", nameof(odemeNiyetiId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(saglayiciDenemeId);
        if (tutar <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(tutar), "PAY_TUTAR_GECERSIZ: tutar pozitif olmali.");
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(paraBirimi);
        if (paraBirimi.Length != OdemeNiyeti.ParaBirimiUzunlugu || !paraBirimi.All(char.IsAsciiLetterUpper))
        {
            throw new ArgumentException(
                "PAY_PARA_BIRIMI_GECERSIZ: ISO 4217 buyuk harf 3 karakter beklenir.", nameof(paraBirimi));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(iadeReferansi);
        OdemeNiyetiId = odemeNiyetiId;
        SaglayiciDenemeId = saglayiciDenemeId;
        Tutar = tutar;
        ParaBirimi = paraBirimi;
        IadeReferansi = iadeReferansi;
    }

    public Guid OdemeNiyetiId { get; }

    public string SaglayiciDenemeId { get; }

    public decimal Tutar { get; }

    public string ParaBirimi { get; }

    public string IadeReferansi { get; }
}
