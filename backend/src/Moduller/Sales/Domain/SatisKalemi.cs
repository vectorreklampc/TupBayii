namespace TupBayiProje.Moduller.Sales.Domain;

// SOT-SAL-001 / Satis-POS sozlesmesi 2.1: satis satiri — tup turu
// referansi, adet ve uygulanan birim fiyat snapshot'i. Fiyat satis
// aninda kopyalanir; sonradan Pricing kaydi degisse satis tutari
// degismez. Bos iade adedi parasal etki uretmez (Figma 7:609); stok
// etkisi MusteridenBosAlim hareketiyle ayni transaction'da yazilir.
public sealed class SatisKalemi
{
    public const int SiraAzamiDeger = 999;

    internal SatisKalemi(
        Guid satisId,
        Guid isletmeId,
        int sira,
        Guid tupTuruId,
        int miktar,
        int bosIadeMiktari,
        decimal birimFiyat)
    {
        if (sira < 1 || sira > SiraAzamiDeger)
        {
            throw new ArgumentOutOfRangeException(
                nameof(sira), $"Sira 1-{SiraAzamiDeger} olmalidir.");
        }

        if (tupTuruId == Guid.Empty)
        {
            throw new ArgumentException("Tup turu kimligi bos olamaz.", nameof(tupTuruId));
        }

        if (miktar < 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(miktar), "Satis adedi en az 1 olmalidir.");
        }

        if (bosIadeMiktari < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(bosIadeMiktari), "Bos iade miktari negatif olamaz.");
        }

        if (birimFiyat < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(birimFiyat), "Birim fiyat negatif olamaz.");
        }

        SatisId = satisId;
        IsletmeId = isletmeId;
        Sira = sira;
        TupTuruId = tupTuruId;
        Miktar = miktar;
        BosIadeMiktari = bosIadeMiktari;
        BirimFiyat = birimFiyat;
        Tutar = miktar * birimFiyat;
    }

    public Guid SatisId { get; private set; }

    public Guid IsletmeId { get; private set; }

    // Satis icindeki deterministik satir numarasi; stok hareket anahtari
    // 'satis:{satisId}:{sira}' kalibiyla bundan uretilir.
    public int Sira { get; private set; }

    public Guid TupTuruId { get; private set; }

    public int Miktar { get; private set; }

    public int BosIadeMiktari { get; private set; }

    // Uygulanan fiyat snapshot'i — SOT-SAL-001'in kopyalama kurali.
    public decimal BirimFiyat { get; private set; }

    public decimal Tutar { get; private set; }
}
