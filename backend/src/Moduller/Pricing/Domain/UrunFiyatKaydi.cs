namespace TupBayiProje.Moduller.Pricing.Domain;

// SOT-PRI-001 / TBP-99: isletme geneli urun fiyat kaydi. Fiyat gecmisi
// append-only'dir — aktif fiyat en son kayittir; duzeltme geriye donuk
// update/delete ile degil yeni kayitla yapilir (kayitlar immutable).
public sealed class UrunFiyatKaydi
{
    private UrunFiyatKaydi(Guid id, Guid isletmeId, Guid urunId, decimal tutar)
    {
        Id = id;
        IsletmeId = isletmeId;
        UrunId = urunId;
        Tutar = tutar;
    }

    public Guid Id { get; private set; }

    public Guid IsletmeId { get; private set; }

    public Guid UrunId { get; private set; }

    public decimal Tutar { get; private set; }

    public DateTimeOffset KayitZamani { get; private set; }

    public static UrunFiyatKaydi Olustur(
        Guid isletmeId, Guid urunId, decimal tutar, DateTimeOffset simdi)
    {
        if (isletmeId == Guid.Empty)
        {
            throw new ArgumentException("Isletme kimligi bos olamaz.", nameof(isletmeId));
        }

        if (urunId == Guid.Empty)
        {
            throw new ArgumentException("Urun kimligi bos olamaz.", nameof(urunId));
        }

        var kayit = new UrunFiyatKaydi(
            Guid.CreateVersion7(), isletmeId, urunId, TutarDogrula(tutar));
        kayit.KayitZamani = simdi.ToUniversalTime();
        return kayit;
    }

    internal static decimal TutarDogrula(decimal tutar)
    {
        if (tutar <= 0)
        {
            throw new ArgumentException("Fiyat tutari sifirdan buyuk olmalidir.", nameof(tutar));
        }

        if (decimal.Round(tutar, 4) != tutar)
        {
            throw new ArgumentException("Fiyat tutari en fazla 4 ondalik hane tasiyabilir.", nameof(tutar));
        }

        return tutar;
    }
}
