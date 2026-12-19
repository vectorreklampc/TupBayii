namespace TupBayiProje.Moduller.Sales.Domain;

// SOT-SAL-001 / Satis-POS sozlesmesi 2.1: satis satiri — tup turu
// referansi, adet ve uygulanan birim fiyat + depozito snapshot'i.
// Fiyat ve depozito satis aninda kopyalanir; sonradan Pricing kaydi
// veya emanet sarti degisse satis tutari degismez. Bos iade adedi
// parasal etki uretmez (Figma 7:609); depozito net adet uzerinden
// ucretlendirilir — iade edilen bos zaten depozito tasir
// (DepozitoTutari = (Miktar - BosIadeMiktari) x DepozitoBirimTutari).
// Iade adedinin satis adedini asmasi depozito iadesi demektir; o akis
// defer'da oldugundan bos_iade_miktari <= miktar sinirlanir.
public sealed class SatisKalemi
{
    public const int SiraAzamiDeger = 999;

    public const int DepozitoOndalikAzami = 4;

    internal SatisKalemi(
        Guid satisId,
        Guid isletmeId,
        int sira,
        Guid tupTuruId,
        int miktar,
        int bosIadeMiktari,
        decimal birimFiyat,
        decimal depozitoBirimTutari)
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

        if (bosIadeMiktari > miktar)
        {
            throw new ArgumentOutOfRangeException(
                nameof(bosIadeMiktari),
                "Bos iade miktari satis adedini asamaz — iade/mahsup akisi ayri pakettir.");
        }

        if (birimFiyat < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(birimFiyat), "Birim fiyat negatif olamaz.");
        }

        if (depozitoBirimTutari < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(depozitoBirimTutari), "Depozito birim tutari negatif olamaz.");
        }

        if (decimal.Round(depozitoBirimTutari, DepozitoOndalikAzami) != depozitoBirimTutari)
        {
            throw new ArgumentOutOfRangeException(
                nameof(depozitoBirimTutari),
                $"Depozito birim tutari en fazla {DepozitoOndalikAzami} ondalik hane tasiyabilir.");
        }

        SatisId = satisId;
        IsletmeId = isletmeId;
        Sira = sira;
        TupTuruId = tupTuruId;
        Miktar = miktar;
        BosIadeMiktari = bosIadeMiktari;
        BirimFiyat = birimFiyat;
        DepozitoBirimTutari = depozitoBirimTutari;
        Tutar = miktar * birimFiyat;
        DepozitoTutari = (miktar - bosIadeMiktari) * depozitoBirimTutari;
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

    // Uygulanan depozito birim tutari snapshot'i — emanet kaydina
    // islenen anlasilan sart (SOT-CYL-003); 0 = depozitosuz.
    public decimal DepozitoBirimTutari { get; private set; }

    public decimal Tutar { get; private set; }

    // Net adet (teslim - iade) uzerinden depozito etkisi; degisimde
    // iade edilen bos adedi depozito uretmez.
    public decimal DepozitoTutari { get; private set; }
}
