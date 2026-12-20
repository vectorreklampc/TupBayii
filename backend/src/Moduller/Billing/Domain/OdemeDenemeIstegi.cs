namespace TupBayiProje.Moduller.Billing.Domain;

// TBP-168: provider'a giden deneme istegi. IdempotencyKey deneme-kapsamlidir:
// ayni OdemeDenemesi'nin transport retry'larinda sabit kalir; PAY-T04 ile
// acilan her yeni deneme yeni anahtar tasir — provider eski denemenin
// sonucunu tekrarlamaz. Port veya retry katmani anahtar uretmez; anahtar
// intent'ten gelir (INV-FIN-004).
public sealed record OdemeDenemeIstegi
{
    public OdemeDenemeIstegi(
        Guid odemeNiyetiId,
        Guid odemeDenemesiId,
        decimal tutar,
        string paraBirimi,
        string idempotencyKey)
    {
        if (odemeNiyetiId == Guid.Empty)
        {
            throw new ArgumentException("Odeme niyeti kimligi bos olamaz.", nameof(odemeNiyetiId));
        }

        if (odemeDenemesiId == Guid.Empty)
        {
            throw new ArgumentException("Odeme denemesi kimligi bos olamaz.", nameof(odemeDenemesiId));
        }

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

        ArgumentException.ThrowIfNullOrWhiteSpace(idempotencyKey);
        OdemeNiyetiId = odemeNiyetiId;
        OdemeDenemesiId = odemeDenemesiId;
        Tutar = tutar;
        ParaBirimi = paraBirimi;
        IdempotencyKey = idempotencyKey;
    }

    public Guid OdemeNiyetiId { get; }

    public Guid OdemeDenemesiId { get; }

    public decimal Tutar { get; }

    public string ParaBirimi { get; }

    public string IdempotencyKey { get; }
}
