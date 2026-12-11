namespace TupBayiProje.Moduller.Customers.Domain;

// SOT-CUS-001 / TBP-96: bireysel ve ticari musteri temeli — kimlik, iletisim
// bilgisi ve musteri durumu Customers'in authoritative kaydidir. Telefon
// kanonik bicimi ve duplicate kurali TBP-98'de baglandi (ayni isletmede iki
// aktif musteri ayni telefonu tasiyamaz). Adresler (SOT-CUS-002) ve cari
// bakiye (SOT-ACC-001) bu entity'nin konusu degildir.
public sealed class Musteri
{
    public const int AdAzamiUzunlugu = 200;

    // TBP-98: telefon kanonik biçimi yalniz rakamdir (E.164 ust siniri 15);
    // arama ve duplicate policy bu normalize deger uzerinden calisir.
    public const int TelefonAzamiUzunlugu = 15;
    public const int TelefonAsgariUzunlugu = 10;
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

    // TBP-102: optimistic concurrency — contract PATCH/pasiflestirme'nin
    // beklenen version'u bu alanla karsilastirilir; her durum degisikligi
    // (Guncelle, Pasiflestir) surumu artirir. EF concurrency token'dir.
    public int Versiyon { get; private set; } = 1;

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
        Versiyon += 1;
    }

    // Idempotent: zaten pasifse zaman damgasi korunur (atama'daki kalip).
    public void Pasiflestir(DateTimeOffset simdi)
    {
        if (PasiflestirmeZamani is not null)
        {
            return;
        }

        PasiflestirmeZamani = simdi.ToUniversalTime();
        Versiyon += 1;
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
        if (string.IsNullOrWhiteSpace(telefon))
        {
            return null;
        }

        // Kanonik biçim: bicimlendirme isaretleri atilir, yalniz ASCII
        // rakam kalir — "+90 532 ..." ve "0532..." ayni degerde birlesir;
        // arama ve duplicate karsilastirmasi bu degerle yapilir.
        var normal = new string(telefon.Where(karakter => char.IsAsciiDigit(karakter)).ToArray());
        if (normal.Length is 0)
        {
            throw new ArgumentException(
                "Telefon rakam icermiyor; gecerli bir numara girin.", nameof(telefon));
        }

        if (normal.Length is < TelefonAsgariUzunlugu or > TelefonAzamiUzunlugu)
        {
            throw new ArgumentException(
                $"Telefon {TelefonAsgariUzunlugu}-{TelefonAzamiUzunlugu} rakam olabilir.", nameof(telefon));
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
