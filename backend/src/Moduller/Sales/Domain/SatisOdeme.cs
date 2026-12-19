namespace TupBayiProje.Moduller.Sales.Domain;

// SOT-SAL-001 / Satis-POS sozlesmesi 2.4: odeme satiri — parcali odeme
// kompozisyonunun tek parcasi. Tamamlanma onkosulu
// sum(odeme.tutar) = genel_toplam (Kalan=0).
public sealed class SatisOdeme
{
    internal SatisOdeme(
        Guid satisId,
        Guid isletmeId,
        int sira,
        OdemeTuru turu,
        decimal tutar)
    {
        if (sira < 1 || sira > SatisKalemi.SiraAzamiDeger)
        {
            throw new ArgumentOutOfRangeException(
                nameof(sira), $"Sira 1-{SatisKalemi.SiraAzamiDeger} olmalidir.");
        }

        if (!Enum.IsDefined(turu))
        {
            throw new ArgumentOutOfRangeException(nameof(turu), "Bilinmeyen odeme turu.");
        }

        if (tutar <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(tutar), "Odeme tutari pozitif olmalidir.");
        }

        SatisId = satisId;
        IsletmeId = isletmeId;
        Sira = sira;
        Turu = turu;
        Tutar = tutar;
    }

    public Guid SatisId { get; private set; }

    public Guid IsletmeId { get; private set; }

    public int Sira { get; private set; }

    public OdemeTuru Turu { get; private set; }

    public decimal Tutar { get; private set; }
}
