namespace TupBayiProje.Moduller.Cylinders.Domain;

// SOT-CYL-001: tup turu katalog kaydi — fiziksel silindir tipinin tenant
// tanımı (marka + kapasite + ad). Inventory ledger'i ve Sales tup
// referanslarini bu kaydin kimligiyle kullanir; takas politikasi
// (SOT-CYL-002) marka/kapasite eslestirmesini bu kayitlar uzerinden yapar.
// Satis kalemi (urun) sahipligi Tenant Operations'tadir; bu kayit urune
// degil fiziksel ture isaret eder.
public sealed class TupTuru
{
    public const int AdAzamiUzunlugu = 80;

    public const int MarkaAzamiUzunlugu = 60;

    // numeric(6,2) sinirinin domain karsiligi: kapasite bu aralikta ve en
    // fazla iki ondalik basamakli olmalidir — DB'nin sessiz yuvarlamasina
    // izin verilmez.
    public const decimal KapasiteAzamiKg = 9999.99m;

    private TupTuru(Guid id, Guid isletmeId, string ad, string marka, decimal kapasiteKg)
    {
        Id = id;
        IsletmeId = isletmeId;
        Ad = ad;
        Marka = marka;
        KapasiteKg = kapasiteKg;
    }

    public Guid Id { get; private set; }

    public Guid IsletmeId { get; private set; }

    public string Ad { get; private set; }

    public string Marka { get; private set; }

    public decimal KapasiteKg { get; private set; }

    public DateTimeOffset OlusturmaZamani { get; private set; }

    public DateTimeOffset GuncellemeZamani { get; private set; }

    public DateTimeOffset? PasiflestirmeZamani { get; private set; }

    public static TupTuru Olustur(
        Guid isletmeId, string ad, string marka, decimal kapasiteKg, DateTimeOffset simdi)
    {
        if (isletmeId == Guid.Empty)
        {
            throw new ArgumentException("Isletme kimligi bos olamaz.", nameof(isletmeId));
        }

        var tupTuru = new TupTuru(
            Guid.CreateVersion7(),
            isletmeId,
            MetinNormallestir(ad, AdAzamiUzunlugu, nameof(ad)),
            MetinNormallestir(marka, MarkaAzamiUzunlugu, nameof(marka)),
            KapasiteDogrula(kapasiteKg));
        tupTuru.OlusturmaZamani = tupTuru.GuncellemeZamani = simdi.ToUniversalTime();
        return tupTuru;
    }

    public void Guncelle(string ad, string marka, decimal kapasiteKg, DateTimeOffset simdi)
    {
        // Once tum degerler dogrulanir; hata durumunda entity'nin mevcut
        // durumu degismez (kismi mutasyon yok).
        var yeniAd = MetinNormallestir(ad, AdAzamiUzunlugu, nameof(ad));
        var yeniMarka = MetinNormallestir(marka, MarkaAzamiUzunlugu, nameof(marka));
        var yeniKapasite = KapasiteDogrula(kapasiteKg);

        Ad = yeniAd;
        Marka = yeniMarka;
        KapasiteKg = yeniKapasite;
        GuncellemeZamani = simdi.ToUniversalTime();
    }

    public void Pasiflestir(DateTimeOffset simdi) => PasiflestirmeZamani ??= simdi.ToUniversalTime();

    private static string MetinNormallestir(string deger, int azami, string parametre)
    {
        ArgumentNullException.ThrowIfNull(deger);

        var normal = deger.Trim();
        if (normal.Length is 0 || normal.Length > azami)
        {
            throw new ArgumentException($"Deger 1-{azami} karakter olmalidir.", parametre);
        }

        return normal;
    }

    private static decimal KapasiteDogrula(decimal kapasiteKg)
    {
        if (kapasiteKg <= 0m || kapasiteKg > KapasiteAzamiKg)
        {
            throw new ArgumentOutOfRangeException(
                nameof(kapasiteKg), $"Kapasite 0 ile {KapasiteAzamiKg} arasinda olmalidir.");
        }

        if (decimal.Round(kapasiteKg, 2) != kapasiteKg)
        {
            throw new ArgumentOutOfRangeException(
                nameof(kapasiteKg), "Kapasite en fazla iki ondalik basamakli olmalidir.");
        }

        return kapasiteKg;
    }
}
