namespace TupBayiProje.Moduller.Accounting.Domain;

// SOT-ACC-002 / TBP-143: sube bazli kasa kimligi. Kasa tanimi isletme+sube
// sahipliginde tekildir (aktif ada gore kismi unique); Pasif kasaya yeni
// vardiya acilmaz ve hareket yazilmaz.
public sealed class Kasa
{
    public const int AdAzamiUzunlugu = 100;

    private Kasa(Guid id, Guid isletmeId, Guid subeId, string ad)
    {
        Id = id;
        IsletmeId = isletmeId;
        SubeId = subeId;
        Ad = ad;
        Durum = KasaDurumu.Aktif;
    }

    public Guid Id { get; private set; }

    public Guid IsletmeId { get; private set; }

    public Guid SubeId { get; private set; }

    public string Ad { get; private set; }

    public KasaDurumu Durum { get; private set; }

    public DateTimeOffset OlusturmaZamani { get; private set; }

    public DateTimeOffset GuncellemeZamani { get; private set; }

    public static Kasa Olustur(Guid isletmeId, Guid subeId, string ad, DateTimeOffset simdi)
    {
        if (isletmeId == Guid.Empty || subeId == Guid.Empty)
        {
            throw new ArgumentException(
                "KASA_KIMLIK: isletme ve sube kimligi bos olamaz.", nameof(isletmeId));
        }

        if (string.IsNullOrWhiteSpace(ad) || ad.Trim().Length > AdAzamiUzunlugu)
        {
            throw new ArgumentException(
                $"KASA_AD: kasa adi 1..{AdAzamiUzunlugu} karakter olmalidir.", nameof(ad));
        }

        return new Kasa(Guid.CreateVersion7(), isletmeId, subeId, ad.Trim())
        {
            OlusturmaZamani = simdi,
            GuncellemeZamani = simdi,
        };
    }

    public void Pasiflestir(DateTimeOffset simdi)
    {
        if (Durum == KasaDurumu.Pasif)
        {
            throw new InvalidOperationException("KASA_DURUM: kasa zaten pasif (currentState=Pasif).");
        }

        Durum = KasaDurumu.Pasif;
        GuncellemeZamani = simdi;
    }
}
