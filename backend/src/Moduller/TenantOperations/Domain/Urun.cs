using System.Text.RegularExpressions;

namespace TupBayiProje.Moduller.TenantOperations.Domain;

// SOT-OPS-004: urun katalog kaydi. Yalniz tanim bilgisi tasir; fiyat
// Pricing'in, stok/lokasyon Inventory'nin, tup turu registry'si
// Cylinders'in sahipligindedir. Tup turune yalniz kimligiyle baglanir
// (TBP-270). Diger domainler urunu kimligiyle referanslar.
public sealed partial class Urun
{
    public const int AdAzamiUzunlugu = 120;
    public const int BarkodAzamiUzunlugu = 64;
    public const int OzellikAzamiUzunlugu = 60;
    public const int GorselAnahtariAzamiUzunlugu = 40;

    private Urun(Guid id, Guid isletmeId, string ad, UrunTuru turu)
    {
        Id = id;
        IsletmeId = isletmeId;
        Ad = ad;
        Turu = turu;
    }

    public Guid Id { get; private set; }

    public Guid IsletmeId { get; private set; }

    public string Ad { get; private set; }

    public UrunTuru Turu { get; private set; }

    public UrunBirimi Birim { get; private set; }

    public string? Barkod { get; private set; }

    public string? Ozellik { get; private set; }

    public string? GorselAnahtari { get; private set; }

    public Guid? TupTuruId { get; private set; }

    public DateTimeOffset OlusturmaZamani { get; private set; }

    public DateTimeOffset GuncellemeZamani { get; private set; }

    public DateTimeOffset? PasiflestirmeZamani { get; private set; }

    public static Urun Olustur(Guid isletmeId, string ad, UrunTuru turu, DateTimeOffset simdi)
    {
        if (isletmeId == Guid.Empty)
        {
            throw new ArgumentException("Isletme kimligi bos olamaz.", nameof(isletmeId));
        }

        if (!Enum.IsDefined(turu))
        {
            throw new ArgumentOutOfRangeException(nameof(turu), "Bilinmeyen urun turu.");
        }

        var urun = new Urun(Guid.CreateVersion7(), isletmeId, AdNormallestir(ad), turu);
        urun.OlusturmaZamani = urun.GuncellemeZamani = simdi.ToUniversalTime();
        return urun;
    }

    public void Guncelle(string ad, UrunTuru turu, DateTimeOffset simdi)
    {
        if (!Enum.IsDefined(turu))
        {
            throw new ArgumentOutOfRangeException(nameof(turu), "Bilinmeyen urun turu.");
        }

        KatalogKuraliDogrula(turu, Birim, TupTuruId);
        Ad = AdNormallestir(ad);
        Turu = turu;
        GuncellemeZamani = simdi.ToUniversalTime();
    }

    public void KatalogBilgisiYaz(UrunKatalogBilgisi bilgi, DateTimeOffset simdi)
    {
        ArgumentNullException.ThrowIfNull(bilgi);
        if (!Enum.IsDefined(bilgi.Birim))
        {
            throw new ArgumentOutOfRangeException(nameof(bilgi), "Bilinmeyen urun birimi.");
        }

        if (bilgi.TupTuruId == Guid.Empty)
        {
            throw new ArgumentException("Tup turu kimligi bos olamaz.", nameof(bilgi));
        }

        KatalogKuraliDogrula(Turu, bilgi.Birim, bilgi.TupTuruId);
        // Tum alanlar atamadan once dogrulanir; gecersiz bilgi urunu yarim degistirmez.
        var barkod = MetinNormallestir(bilgi.Barkod, BarkodAzamiUzunlugu, BarkodDeseni(), "Barkod");
        var ozellik = MetinNormallestir(bilgi.Ozellik, OzellikAzamiUzunlugu, null, "Ozellik");
        var gorselAnahtari = MetinNormallestir(
            bilgi.GorselAnahtari, GorselAnahtariAzamiUzunlugu, GorselAnahtariDeseni(), "Gorsel anahtari");

        Birim = bilgi.Birim;
        Barkod = barkod;
        Ozellik = ozellik;
        GorselAnahtari = gorselAnahtari;
        TupTuruId = bilgi.TupTuruId;
        GuncellemeZamani = simdi.ToUniversalTime();
    }

    public void Pasiflestir(DateTimeOffset simdi) => PasiflestirmeZamani ??= simdi.ToUniversalTime();

    // INV-STK: tup defteri tam sayi adetle tutulur; tup baska birimle satilamaz.
    private static void KatalogKuraliDogrula(UrunTuru turu, UrunBirimi birim, Guid? tupTuruId)
    {
        if (turu == UrunTuru.Tup && birim != UrunBirimi.Adet)
        {
            throw new ArgumentException("Tup urunu yalniz adetle satilir.", nameof(birim));
        }

        if (turu != UrunTuru.Tup && tupTuruId is not null)
        {
            throw new ArgumentException("Tup turu bagi yalniz tup urununde olabilir.", nameof(tupTuruId));
        }
    }

    private static string? MetinNormallestir(string? metin, int azamiUzunluk, Regex? desen, string alan)
    {
        if (string.IsNullOrWhiteSpace(metin))
        {
            return null;
        }

        var normal = metin.Trim();
        return normal.Length <= azamiUzunluk && desen?.IsMatch(normal) != false
            ? normal
            : throw new ArgumentException($"{alan} gecersiz.", nameof(metin));
    }

    [GeneratedRegex(@"^[!-~]+\z", RegexOptions.CultureInvariant)]
    private static partial Regex BarkodDeseni();

    // Istemci anahtari gomulu gorselle esler; dosya yolu olarak yorumlanamaz.
    [GeneratedRegex(@"^[a-z0-9]+(-[a-z0-9]+)*\z", RegexOptions.CultureInvariant)]
    private static partial Regex GorselAnahtariDeseni();

    private static string AdNormallestir(string ad)
    {
        ArgumentNullException.ThrowIfNull(ad);

        var normal = ad.Trim();
        if (normal.Length is 0 || normal.Length > AdAzamiUzunlugu)
        {
            throw new ArgumentException(
                $"Urun adi 1-{AdAzamiUzunlugu} karakter olmalidir.", nameof(ad));
        }

        return normal;
    }
}
