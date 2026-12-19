namespace TupBayiProje.Moduller.Fleet.Domain;

// TBP-132 / SOT-FLT-001: arac kimligi + kapasite profili. Fiziksel arac
// kaydinin sahibi Fleet'tir; Inventory stok_lokasyon turu='Arac' satiri
// bu kimlige mantiksal referans tasir (StokLokasyon yorumu: fiziksel FK
// Fleet kurulunca baglanir — bu ticket'ta teslimat_gorev uzerinden
// (isletme_id, arac_id) bilesik FK'si kuruldu).
// Aktiflik urun/tup_turu emsaliyle pasiflestirme_zamani uzerinden; gorevde
// olma durumu kendi alaninda tutulmaz — gorev gercegi Orders sahipligi
// (SOT-ORD-002, ux_gorev_arac_aktif kisiti).
public sealed class Arac
{
    public const int PlakaAzamiUzunlugu = 16;

    public const decimal KapasiteAzamiKg = 99999.99m;

    private Arac(Guid id, Guid isletmeId, string plaka, decimal kapasiteKg)
    {
        Id = id;
        IsletmeId = isletmeId;
        Plaka = plaka;
        KapasiteKg = kapasiteKg;
    }

    public Guid Id { get; private set; }

    public Guid IsletmeId { get; private set; }

    public string Plaka { get; private set; }

    // Brut tasima kapasitesi (kg) — uygunluk sorgusunda gerekli yuku
    // karsilayip karsilamadiginin tek olcutu.
    public decimal KapasiteKg { get; private set; }

    public DateTimeOffset OlusturmaZamani { get; private set; }

    public DateTimeOffset GuncellemeZamani { get; private set; }

    public DateTimeOffset? PasiflestirmeZamani { get; private set; }

    public bool AktifMi => PasiflestirmeZamani is null;

    public static Arac Olustur(
        Guid isletmeId, string plaka, decimal kapasiteKg, DateTimeOffset simdi)
    {
        if (isletmeId == Guid.Empty)
        {
            throw new ArgumentException("Isletme kimligi bos olamaz.", nameof(isletmeId));
        }

        var normalize = (plaka ?? string.Empty).Trim().ToUpperInvariant();
        if (normalize.Length is 0 || normalize.Length > PlakaAzamiUzunlugu)
        {
            throw new ArgumentException(
                $"Plaka 1-{PlakaAzamiUzunlugu} karakter olmalidir.", nameof(plaka));
        }

        if (kapasiteKg <= 0 || kapasiteKg > KapasiteAzamiKg)
        {
            throw new ArgumentOutOfRangeException(
                nameof(kapasiteKg), $"Kapasite 0-{KapasiteAzamiKg} kg araliginda olmalidir.");
        }

        var arac = new Arac(Guid.CreateVersion7(), isletmeId, normalize, kapasiteKg)
        {
            OlusturmaZamani = simdi.ToUniversalTime(),
            GuncellemeZamani = simdi.ToUniversalTime(),
        };
        return arac;
    }

    public void Guncelle(string plaka, decimal kapasiteKg, DateTimeOffset simdi)
    {
        var guncel = Olustur(IsletmeId, plaka, kapasiteKg, simdi);
        Plaka = guncel.Plaka;
        KapasiteKg = guncel.KapasiteKg;
        GuncellemeZamani = simdi.ToUniversalTime();
    }

    // Atama kaldirma geri alinmaz; tekrar cagri ilk zamani korur.
    public void Pasiflestir(DateTimeOffset simdi) =>
        PasiflestirmeZamani ??= simdi.ToUniversalTime();
}
