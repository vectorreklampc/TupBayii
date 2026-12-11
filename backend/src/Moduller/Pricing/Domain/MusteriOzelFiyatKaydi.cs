namespace TupBayiProje.Moduller.Pricing.Domain;

// SOT-PRI-001 / TBP-99: musteriye ozel urun fiyat kaydi. UrunFiyatKaydi
// ile ayni append-only gecmisi izler; fiyat cozumleme sirasi (musteri
// ozel -> aktif liste) Pricing'in kurali ve cozumleme contract'inin
// konusudur — bu kayit yalniz authoritative veridir.
public sealed class MusteriOzelFiyatKaydi
{
    private MusteriOzelFiyatKaydi(Guid id, Guid isletmeId, Guid musteriId, Guid urunId, decimal tutar)
    {
        Id = id;
        IsletmeId = isletmeId;
        MusteriId = musteriId;
        UrunId = urunId;
        Tutar = tutar;
    }

    public Guid Id { get; private set; }

    public Guid IsletmeId { get; private set; }

    // Customers'in musteri kimligine referans; fiziksel FK yalniz DDL'de
    // (modul sinirini asmamak icin EF iliskisi kurulmaz).
    public Guid MusteriId { get; private set; }

    public Guid UrunId { get; private set; }

    public decimal Tutar { get; private set; }

    public DateTimeOffset KayitZamani { get; private set; }

    public static MusteriOzelFiyatKaydi Olustur(
        Guid isletmeId, Guid musteriId, Guid urunId, decimal tutar, DateTimeOffset simdi)
    {
        if (isletmeId == Guid.Empty)
        {
            throw new ArgumentException("Isletme kimligi bos olamaz.", nameof(isletmeId));
        }

        if (musteriId == Guid.Empty)
        {
            throw new ArgumentException("Musteri kimligi bos olamaz.", nameof(musteriId));
        }

        if (urunId == Guid.Empty)
        {
            throw new ArgumentException("Urun kimligi bos olamaz.", nameof(urunId));
        }

        var kayit = new MusteriOzelFiyatKaydi(
            Guid.CreateVersion7(), isletmeId, musteriId, urunId, UrunFiyatKaydi.TutarDogrula(tutar));
        kayit.KayitZamani = simdi.ToUniversalTime();
        return kayit;
    }
}
