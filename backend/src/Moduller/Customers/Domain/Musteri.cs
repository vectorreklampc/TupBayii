namespace TupBayiProje.Moduller.Customers.Domain;

// SOT-CUS-001 / TBP-96: bireysel ve ticari musteri temeli — kimlik, iletisim
// bilgisi ve musteri durumu Customers'in authoritative kaydidir. Adresler
// (SOT-CUS-002), telefonla arama/duplicate policy (TBP-98) ve cari bakiye
// (SOT-ACC-001) bu entity'nin konusu degildir.
public sealed class Musteri
{
    public const int AdAzamiUzunlugu = 200;
    public const int TelefonAzamiUzunlugu = 32;
    public const int VergiNumarasiAzamiUzunlugu = 32;

    private Musteri(
        Guid id, Guid isletmeId, MusteriTuru turu, string ad, string? telefon, string? vergiNumarasi)
    {
        Id = id;
        IsletmeId = isletmeId;
        Turu = turu;
        Ad = ad;
        Telefon = telefon;
        VergiNumarasi = vergiNumarasi;
    }

    public Guid Id { get; private set; }

    public Guid IsletmeId { get; private set; }

    public MusteriTuru Turu { get; private set; }

    public string Ad { get; private set; }

    public string? Telefon { get; private set; }

    // Ticari musteride anlamli; bireyselde null kalabilir.
    public string? VergiNumarasi { get; private set; }

    public DateTimeOffset OlusturmaZamani { get; private set; }

    public DateTimeOffset GuncellemeZamani { get; private set; }

    public DateTimeOffset? PasiflestirmeZamani { get; private set; }

    public bool AktifMi => PasiflestirmeZamani is null;

    public static Musteri Olustur(
        Guid isletmeId,
        MusteriTuru turu,
        string ad,
        string? telefon,
        string? vergiNumarasi,
        DateTimeOffset simdi)
    {
        if (isletmeId == Guid.Empty)
        {
            throw new ArgumentException("Isletme kimligi bos olamaz.", nameof(isletmeId));
        }

        TuruDogrula(turu);
        var musteri = new Musteri(
            Guid.CreateVersion7(), isletmeId, turu,
            AdDogrula(ad), TelefonNormallestir(telefon), VergiNormallestir(vergiNumarasi));
        musteri.OlusturmaZamani = musteri.GuncellemeZamani = simdi.ToUniversalTime();
        return musteri;
    }

    public void Guncelle(
        MusteriTuru turu, string ad, string? telefon, string? vergiNumarasi, DateTimeOffset simdi)
    {
        TuruDogrula(turu);
        Turu = turu;
        Ad = AdDogrula(ad);
        Telefon = TelefonNormallestir(telefon);
        VergiNumarasi = VergiNormallestir(vergiNumarasi);
        GuncellemeZamani = simdi.ToUniversalTime();
    }

    // Idempotent: zaten pasifse zaman damgasi korunur (atama'daki kalip).
    public void Pasiflestir(DateTimeOffset simdi)
    {
        if (PasiflestirmeZamani is not null)
        {
            return;
        }

        PasiflestirmeZamani = simdi.ToUniversalTime();
    }

    private static void TuruDogrula(MusteriTuru turu)
    {
        if (!Enum.IsDefined(turu))
        {
            throw new ArgumentOutOfRangeException(nameof(turu), turu, "Bilinmeyen musteri turu.");
        }
    }

    private static string AdDogrula(string ad)
    {
        var normal = ad?.Trim();
        if (string.IsNullOrEmpty(normal))
        {
            throw new ArgumentException("Musteri adi bos olamaz.", nameof(ad));
        }

        if (normal.Length > AdAzamiUzunlugu)
        {
            throw new ArgumentException(
                $"Musteri adi en fazla {AdAzamiUzunlugu} karakter olabilir.", nameof(ad));
        }

        return normal;
    }

    private static string? TelefonNormallestir(string? telefon)
    {
        var normal = telefon?.Trim();
        if (string.IsNullOrEmpty(normal))
        {
            return null;
        }

        if (normal.Length > TelefonAzamiUzunlugu)
        {
            throw new ArgumentException(
                $"Telefon en fazla {TelefonAzamiUzunlugu} karakter olabilir.", nameof(telefon));
        }

        return normal;
    }

    private static string? VergiNormallestir(string? vergiNumarasi)
    {
        var normal = vergiNumarasi?.Trim();
        if (string.IsNullOrEmpty(normal))
        {
            return null;
        }

        if (normal.Length > VergiNumarasiAzamiUzunlugu)
        {
            throw new ArgumentException(
                $"Vergi numarasi en fazla {VergiNumarasiAzamiUzunlugu} karakter olabilir.", nameof(vergiNumarasi));
        }

        return normal;
    }
}
