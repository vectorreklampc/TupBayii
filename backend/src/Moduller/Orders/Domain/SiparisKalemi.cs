namespace TupBayiProje.Moduller.Orders.Domain;

// TBP-131: siparis kalem satiri — urun + tup turu + miktar + olusturma
// anindaki fiyat snapshot'i (birim_fiyat + kaynak turu + kaynak id).
// Satirlar yalniz siparisin olusturuldugu transaction'da yazilir;
// sonradan degistirilemez/silinemez (veri katmani trg_skalem_kilit).
public sealed class SiparisKalemi
{
    private SiparisKalemi()
    {
    }

    internal SiparisKalemi(
        Guid siparisId,
        int sira,
        Guid isletmeId,
        Guid urunId,
        Guid tupTuruId,
        int miktar,
        decimal birimFiyat,
        SiparisFiyatKaynakTuru fiyatKaynakTuru,
        Guid fiyatKaynakId)
    {
        if (miktar <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(miktar), "Kalem miktari pozitif olmalidir.");
        }

        if (birimFiyat <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(birimFiyat), "Birim fiyat pozitif olmalidir.");
        }

        SiparisId = siparisId;
        Sira = sira;
        IsletmeId = isletmeId;
        UrunId = urunId;
        TupTuruId = tupTuruId;
        Miktar = miktar;
        BirimFiyat = birimFiyat;
        FiyatKaynakTuru = fiyatKaynakTuru;
        FiyatKaynakId = fiyatKaynakId;
        Tutar = miktar * birimFiyat;
    }

    public Guid SiparisId { get; private set; }

    public int Sira { get; private set; }

    public Guid IsletmeId { get; private set; }

    // Siparis edilen katalog urunu (Tenant Operations) — snapshot ref
    public Guid UrunId { get; private set; }

    // Teslimat/planlama icin fiziksel tup turu (Cylinders) — snapshot ref
    public Guid TupTuruId { get; private set; }

    public int Miktar { get; private set; }

    // Olusturma aninda Pricing'den cozulen birim fiyat — client beyani
    // degil authoritative snapshot
    public decimal BirimFiyat { get; private set; }

    public SiparisFiyatKaynakTuru FiyatKaynakTuru { get; private set; }

    // Hangi fiyat kaydindan cozuldugu — audit referansi (FK'siz)
    public Guid FiyatKaynakId { get; private set; }

    public decimal Tutar { get; private set; }
}
