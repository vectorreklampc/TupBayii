namespace TupBayiProje.Moduller.Cylinders.Domain;

// SOT-CYL-002 / TBP-112: cross-brand tup degisim politikasinin kabul
// listesi — isletme hangi markalarin bos tupunu takas olarak kabul
// ediyor. Tek kayit = isletme + marka; marka TupTuru.marka uzerinden
// eslesir.
//
// Policy evaluation semantigi (contract implementasyonu bu paketin
// disinda; Sales sonraki pakette Sozlesmeler uzerinden tuketecek):
//   1. iade tup turu == satis tup turu ise degisim her zaman gecerli
//      (ayni tur degisimi kabul listesine girmez).
//   2. Farkli turlerde ancak iade tup turunun markasi isletmenin aktif
//      kabul listesindeyse ve iade/satis kapasiteleri esitse izin
//      verilir — fiziksel degisim kapasite esitligi gerektirir.
//      Marka eslestirmesi buyuk/kucuk harf duyarsizdir; aktif kabul
//      tekilligi de (isletme, lower(marka)) uzerinden zorlanir.
public sealed class TupDegisimKabul
{
    public const int MarkaAzamiUzunlugu = TupTuru.MarkaAzamiUzunlugu;

    private TupDegisimKabul(Guid id, Guid isletmeId, string marka)
    {
        Id = id;
        IsletmeId = isletmeId;
        Marka = marka;
    }

    public Guid Id { get; private set; }

    public Guid IsletmeId { get; private set; }

    // Kabul edilen iade markasi; TupTuru.Marka ile ayni sinir ve
    // normalizasyon kuralini tasir.
    public string Marka { get; private set; }

    public DateTimeOffset OlusturmaZamani { get; private set; }

    public DateTimeOffset? PasiflestirmeZamani { get; private set; }

    public bool Aktif => PasiflestirmeZamani is null;

    public static TupDegisimKabul Olustur(Guid isletmeId, string marka, DateTimeOffset simdi)
    {
        if (isletmeId == Guid.Empty)
        {
            throw new ArgumentException("Isletme kimligi bos olamaz.", nameof(isletmeId));
        }

        ArgumentNullException.ThrowIfNull(marka);
        var normalMarka = marka.Trim();
        if (normalMarka.Length is 0 || normalMarka.Length > MarkaAzamiUzunlugu)
        {
            throw new ArgumentException(
                $"Marka 1-{MarkaAzamiUzunlugu} karakter olmalidir.", nameof(marka));
        }

        var kabul = new TupDegisimKabul(Guid.CreateVersion7(), isletmeId, normalMarka);
        kabul.OlusturmaZamani = simdi.ToUniversalTime();
        return kabul;
    }

    public void Pasiflestir(DateTimeOffset simdi) =>
        PasiflestirmeZamani ??= simdi.ToUniversalTime();
}
