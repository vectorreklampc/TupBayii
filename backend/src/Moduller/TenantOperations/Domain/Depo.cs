namespace TupBayiProje.Moduller.TenantOperations.Domain;

// SOT-OPS-002: depo tanimi ve depo turu. Isletmeye aittir; SubeDepo turunde bir
// subeye baglidir. Pasiflestirme idempotent ve geri alinamaz.
public sealed class Depo
{
    public const int AdAzamiUzunlugu = 120;

    private Depo(Guid id, Guid isletmeId, Guid? subeId, string ad, DepoTuru turu)
    {
        Id = id;
        IsletmeId = isletmeId;
        SubeId = subeId;
        Ad = ad;
        Turu = turu;
    }

    public Guid Id { get; private set; }

    public Guid IsletmeId { get; private set; }

    // SubeDepo turunde zorunlu, diger turlerde null. Domain kurali ctor'da zorlanir.
    public Guid? SubeId { get; private set; }

    public string Ad { get; private set; }

    public DepoTuru Turu { get; private set; }

    public DateTimeOffset OlusturmaZamani { get; private set; }

    public DateTimeOffset GuncellemeZamani { get; private set; }

    public DateTimeOffset? PasiflestirmeZamani { get; private set; }

    public static Depo Olustur(Guid isletmeId, Guid? subeId, string ad, DepoTuru turu, DateTimeOffset simdi)
    {
        if (isletmeId == Guid.Empty)
        {
            throw new ArgumentException("Isletme kimligi bos olamaz.", nameof(isletmeId));
        }

        TuruSubeUygunlugunuDogrula(turu, subeId);

        var depo = new Depo(Guid.CreateVersion7(), isletmeId, subeId, AdNormallestir(ad), turu);
        depo.OlusturmaZamani = depo.GuncellemeZamani = simdi.ToUniversalTime();
        return depo;
    }

    public void Guncelle(string ad, DepoTuru turu, Guid? subeId, DateTimeOffset simdi)
    {
        TuruSubeUygunlugunuDogrula(turu, subeId);

        Ad = AdNormallestir(ad);
        Turu = turu;
        SubeId = subeId;
        GuncellemeZamani = simdi.ToUniversalTime();
    }

    public void Pasiflestir(DateTimeOffset simdi) => PasiflestirmeZamani ??= simdi.ToUniversalTime();

    // SubeDepo bir subeye baglidir; diger turler sube referansi tasimaz.
    private static void TuruSubeUygunlugunuDogrula(DepoTuru turu, Guid? subeId)
    {
        switch (turu)
        {
            case DepoTuru.SubeDepo:
                if (!subeId.HasValue || subeId.Value == Guid.Empty)
                {
                    throw new ArgumentException("SubeDepo turu sube referansi gerektirir.", nameof(subeId));
                }
                break;
            case DepoTuru.AnaDepo:
            case DepoTuru.AracDepo:
                if (subeId.HasValue)
                {
                    throw new ArgumentException(
                        "AnaDepo ve AracDepo turleri sube referansi tasiyamaz.", nameof(subeId));
                }
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(turu), "Bilinmeyen depo turu.");
        }
    }

    private static string AdNormallestir(string ad)
    {
        ArgumentNullException.ThrowIfNull(ad);

        var normal = ad.Trim();
        if (normal.Length is 0 || normal.Length > AdAzamiUzunlugu)
        {
            throw new ArgumentException(
                $"Depo adi 1-{AdAzamiUzunlugu} karakter olmalidir.", nameof(ad));
        }

        return normal;
    }
}
