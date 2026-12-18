namespace TupBayiProje.Moduller.Inventory.Domain;

// SOT-INV-001 / INV-STK-003: fiziksel stok lokasyonunun kimlik kaydi.
// Hareket defteri (TBP-109) ve stok projection'i (SOT-INV-003) lokasyonu
// bu kaydin kimligiyle kullanir; baska modul paralel lokasyon kimligi
// uretemez. Bir fiziksel hedefin (depo/arac/musteri) ayni anda tek aktif
// lokasyon kaydi olur — DB'de kismi unique indekslerle zorlanir.
public sealed class StokLokasyon
{
    private StokLokasyon(Guid id, Guid isletmeId, LokasyonTuru turu)
    {
        Id = id;
        IsletmeId = isletmeId;
        Turu = turu;
    }

    public Guid Id { get; private set; }

    public Guid IsletmeId { get; private set; }

    public LokasyonTuru Turu { get; private set; }

    // Turu = Depo iken dolu, diger turlerde null. Hedef tanimi Tenant
    // Operations'in sahipligidir (SOT-OPS-002).
    public Guid? DepoId { get; private set; }

    // Turu = Arac iken dolu. Fiziksel FK yoktur — Fleet modulu henuz
    // kurulmadi; arac kimligi Fleet'in sahipligi olarak ileride baglanir.
    public Guid? AracId { get; private set; }

    // Turu = Musteri iken dolu. Hedef tanimi Customers'in sahipligidir
    // (SOT-CUS-001); bilesik FK ayni isletmeye zorlar.
    public Guid? MusteriId { get; private set; }

    public DateTimeOffset OlusturmaZamani { get; private set; }

    public DateTimeOffset GuncellemeZamani { get; private set; }

    public DateTimeOffset? PasiflestirmeZamani { get; private set; }

    public static StokLokasyon DepoIcinOlustur(
        Guid isletmeId, Guid depoId, DateTimeOffset simdi) =>
        Olustur(isletmeId, LokasyonTuru.Depo, depoId, null, null, simdi);

    public static StokLokasyon AracIcinOlustur(
        Guid isletmeId, Guid aracId, DateTimeOffset simdi) =>
        Olustur(isletmeId, LokasyonTuru.Arac, null, aracId, null, simdi);

    public static StokLokasyon MusteriIcinOlustur(
        Guid isletmeId, Guid musteriId, DateTimeOffset simdi) =>
        Olustur(isletmeId, LokasyonTuru.Musteri, null, null, musteriId, simdi);

    public void Pasiflestir(DateTimeOffset simdi) => PasiflestirmeZamani ??= simdi.ToUniversalTime();

    private static StokLokasyon Olustur(
        Guid isletmeId,
        LokasyonTuru turu,
        Guid? depoId,
        Guid? aracId,
        Guid? musteriId,
        DateTimeOffset simdi)
    {
        if (isletmeId == Guid.Empty)
        {
            throw new ArgumentException("Isletme kimligi bos olamaz.", nameof(isletmeId));
        }

        if (depoId == Guid.Empty || aracId == Guid.Empty || musteriId == Guid.Empty)
        {
            throw new ArgumentException("Lokasyon hedef kimligi bos olamaz.", nameof(isletmeId));
        }

        var lokasyon = new StokLokasyon(Guid.CreateVersion7(), isletmeId, turu)
        {
            DepoId = depoId,
            AracId = aracId,
            MusteriId = musteriId,
        };
        lokasyon.OlusturmaZamani = lokasyon.GuncellemeZamani = simdi.ToUniversalTime();
        return lokasyon;
    }
}
