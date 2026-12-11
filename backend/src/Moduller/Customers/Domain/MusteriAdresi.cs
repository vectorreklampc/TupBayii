namespace TupBayiProje.Moduller.Customers.Domain;

// SOT-CUS-002 / TBP-97: musteriye ait coklu adres ve teslimat notu.
// Orders/Delivery bu kaydi yalniz salt-okunur snapshot/query ile kullanir
// (sozlesme 3); burada diger modullere ait alan yoktur. Birincil tekligi
// DB'de kismi unique indeksle zorlanir.
public sealed class MusteriAdresi
{
    public const int BaslikAzamiUzunlugu = 50;
    public const int MahalleAzamiUzunlugu = 120;
    public const int AdresSatiriAzamiUzunlugu = 300;
    public const int IlceAzamiUzunlugu = 80;
    public const int IlAzamiUzunlugu = 80;
    public const int TeslimatNotuAzamiUzunlugu = 500;

    private MusteriAdresi(
        Guid id, Guid isletmeId, Guid musteriId, string baslik, string? mahalle,
        string adresSatiri, string? ilce, string? il, string? teslimatNotu, bool birincilMi)
    {
        Id = id;
        IsletmeId = isletmeId;
        MusteriId = musteriId;
        Baslik = baslik;
        Mahalle = mahalle;
        AdresSatiri = adresSatiri;
        Ilce = ilce;
        Il = il;
        TeslimatNotu = teslimatNotu;
        BirincilMi = birincilMi;
    }

    public Guid Id { get; private set; }

    public Guid IsletmeId { get; private set; }

    public Guid MusteriId { get; private set; }

    // "Ev", "Is" gibi goruntulenen etiket.
    public string Baslik { get; private set; }

    public string? Mahalle { get; private set; }

    // Cadde/sokak, bina no, daire birlesigi (Figma "10 Musteriler" kalibi).
    public string AdresSatiri { get; private set; }

    public string? Ilce { get; private set; }

    public string? Il { get; private set; }

    public string? TeslimatNotu { get; private set; }

    public bool BirincilMi { get; private set; }

    public DateTimeOffset OlusturmaZamani { get; private set; }

    public DateTimeOffset GuncellemeZamani { get; private set; }

    public DateTimeOffset? PasiflestirmeZamani { get; private set; }

    public bool AktifMi => PasiflestirmeZamani is null;

    public static MusteriAdresi Olustur(
        Guid isletmeId,
        Guid musteriId,
        string baslik,
        string? mahalle,
        string adresSatiri,
        string? ilce,
        string? il,
        string? teslimatNotu,
        bool birincilMi,
        DateTimeOffset simdi)
    {
        if (isletmeId == Guid.Empty)
        {
            throw new ArgumentException("Isletme kimligi bos olamaz.", nameof(isletmeId));
        }

        if (musteriId == Guid.Empty)
        {
            throw new ArgumentException("Musteri kimligi bos olamaz.", nameof(musteriId));
        }

        var adres = new MusteriAdresi(
            Guid.CreateVersion7(), isletmeId, musteriId,
            ZorunluAlan(baslik, BaslikAzamiUzunlugu, nameof(baslik)),
            SerbestAlan(mahalle, MahalleAzamiUzunlugu, nameof(mahalle)),
            ZorunluAlan(adresSatiri, AdresSatiriAzamiUzunlugu, nameof(adresSatiri)),
            SerbestAlan(ilce, IlceAzamiUzunlugu, nameof(ilce)),
            SerbestAlan(il, IlAzamiUzunlugu, nameof(il)),
            SerbestAlan(teslimatNotu, TeslimatNotuAzamiUzunlugu, nameof(teslimatNotu)),
            birincilMi);
        adres.OlusturmaZamani = adres.GuncellemeZamani = simdi.ToUniversalTime();
        return adres;
    }

    public void Guncelle(
        string baslik,
        string? mahalle,
        string adresSatiri,
        string? ilce,
        string? il,
        string? teslimatNotu,
        bool birincilMi,
        DateTimeOffset simdi)
    {
        Baslik = ZorunluAlan(baslik, BaslikAzamiUzunlugu, nameof(baslik));
        Mahalle = SerbestAlan(mahalle, MahalleAzamiUzunlugu, nameof(mahalle));
        AdresSatiri = ZorunluAlan(adresSatiri, AdresSatiriAzamiUzunlugu, nameof(adresSatiri));
        Ilce = SerbestAlan(ilce, IlceAzamiUzunlugu, nameof(ilce));
        Il = SerbestAlan(il, IlAzamiUzunlugu, nameof(il));
        TeslimatNotu = SerbestAlan(teslimatNotu, TeslimatNotuAzamiUzunlugu, nameof(teslimatNotu));
        BirincilMi = birincilMi;
        GuncellemeZamani = simdi.ToUniversalTime();
    }

    // Idempotent: zaten pasifse zaman damgasi korunur.
    public void Pasiflestir(DateTimeOffset simdi)
    {
        if (PasiflestirmeZamani is not null)
        {
            return;
        }

        PasiflestirmeZamani = simdi.ToUniversalTime();
    }

    private static string ZorunluAlan(string? deger, int azami, string alanAdi)
    {
        var normal = deger?.Trim();
        if (string.IsNullOrEmpty(normal))
        {
            throw new ArgumentException($"{alanAdi} bos olamaz.", alanAdi);
        }

        if (normal.Length > azami)
        {
            throw new ArgumentException($"{alanAdi} en fazla {azami} karakter olabilir.", alanAdi);
        }

        return normal;
    }

    private static string? SerbestAlan(string? deger, int azami, string alanAdi)
    {
        var normal = deger?.Trim();
        if (string.IsNullOrEmpty(normal))
        {
            return null;
        }

        if (normal.Length > azami)
        {
            throw new ArgumentException($"{alanAdi} en fazla {azami} karakter olabilir.", alanAdi);
        }

        return normal;
    }
}
