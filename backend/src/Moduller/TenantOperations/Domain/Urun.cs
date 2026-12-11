namespace TupBayiProje.Moduller.TenantOperations.Domain;

// SOT-OPS-004: urun katalog kaydi. Yalniz temel bilgileri tasir (ad, tur);
// fiyat Pricing'in, stok/lokasyon Inventory'nin, tup turu registry'si
// Cylinders'in sahipligindedir — bu sinif o kayitlara referans tasimaz.
// Diger domainler urunu kimligiyle referanslar.
public sealed class Urun
{
    public const int AdAzamiUzunlugu = 120;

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

        Ad = AdNormallestir(ad);
        Turu = turu;
        GuncellemeZamani = simdi.ToUniversalTime();
    }

    public void Pasiflestir(DateTimeOffset simdi) => PasiflestirmeZamani ??= simdi.ToUniversalTime();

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
