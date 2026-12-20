namespace TupBayiProje.Moduller.Billing.Domain;

// SOT-BIL-001: odeme denemesi kaydi. Ayrı state machine degildir (TBP-166 §2.4) —
// niyet makinesinin PAY-T01/T04 yan etkisi olarak yaratilir; provider sonucu
// SonucZamani/SonucKodu ile tek kez kapanir, sonradan uzerine yazilmaz.
public sealed class OdemeDenemesi
{
    public const int MaksimumSonucKoduUzunlugu = 128;
    public const int MaksimumSaglayiciReferansUzunlugu = 256;

    private OdemeDenemesi(Guid id, Guid odemeNiyetiId, DateTimeOffset baslangicZamani)
    {
        Id = id;
        OdemeNiyetiId = odemeNiyetiId;
        BaslangicZamani = baslangicZamani;
    }

    public Guid Id { get; private set; }

    public Guid OdemeNiyetiId { get; private set; }

    // Provider'in deneme referansi — biliniyorsa eslesmede kullanilir.
    public string? SaglayiciDenemeId { get; private set; }

    public DateTimeOffset BaslangicZamani { get; private set; }

    public DateTimeOffset? SonucZamani { get; private set; }

    public string? SonucKodu { get; private set; }

    public bool SonuclandiMi => SonucZamani.HasValue;

    public static OdemeDenemesi Baslat(Guid odemeNiyetiId, string? saglayiciDenemeId, DateTimeOffset simdi)
    {
        if (odemeNiyetiId == Guid.Empty)
        {
            throw new ArgumentException("Odeme niyeti kimligi bos olamaz.", nameof(odemeNiyetiId));
        }

        if (saglayiciDenemeId is { Length: > MaksimumSaglayiciReferansUzunlugu })
        {
            throw new ArgumentException(
                $"PAY_REFERANS_GECERSIZ: saglayici referansi {MaksimumSaglayiciReferansUzunlugu} karakteri asamaz.",
                nameof(saglayiciDenemeId));
        }

        return new OdemeDenemesi(Guid.CreateVersion7(), odemeNiyetiId, simdi.ToUniversalTime())
        {
            SaglayiciDenemeId = saglayiciDenemeId,
        };
    }

    // Sonuc tek kez kapanir; ikinci sonuc yazimi kor tekrar degil uyusmazliktir.
    public void Sonuclandir(string sonucKodu, DateTimeOffset simdi)
    {
        if (SonuclandiMi)
        {
            throw new InvalidOperationException("PAY_DENEME_KAPALI: deneme sonucu zaten yazilmis.");
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(sonucKodu);
        if (sonucKodu.Length > MaksimumSonucKoduUzunlugu)
        {
            throw new ArgumentException(
                $"PAY_SONUC_GECERSIZ: sonuc kodu {MaksimumSonucKoduUzunlugu} karakteri asamaz.", nameof(sonucKodu));
        }

        SonucKodu = sonucKodu;
        SonucZamani = simdi.ToUniversalTime();
    }
}
