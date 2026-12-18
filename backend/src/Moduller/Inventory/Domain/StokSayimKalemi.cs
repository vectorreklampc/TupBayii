namespace TupBayiProje.Moduller.Inventory.Domain;

// SOT-INV-004: sayim tutanaginin (tup turu, stok durumu) basina satiri.
// Fark = sayilan - sistem snapshot'i; uygulamada fark>0 hedefe,
// fark<0 kaynaktan SayimFarkDuzeltme hareketi uretir. Duzeltme
// izlenebilirligi hareket anahtari uzerinden kurulur
// (sayim:{sayimId}:{tupTuruId}:{durum}) — ayrı link kolonu tutulmaz.
public sealed class StokSayimKalemi
{
    internal StokSayimKalemi(
        Guid sayimId,
        Guid isletmeId,
        Guid tupTuruId,
        StokDurumu stokDurumu,
        int sayilanMiktar,
        int sistemMiktari)
    {
        if (tupTuruId == Guid.Empty)
        {
            throw new ArgumentException("Tup turu kimligi bos olamaz.", nameof(tupTuruId));
        }

        if (!Enum.IsDefined(stokDurumu))
        {
            throw new ArgumentOutOfRangeException(nameof(stokDurumu), "Bilinmeyen stok durumu.");
        }

        if (sayilanMiktar < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(sayilanMiktar), "Sayilan miktar negatif olamaz.");
        }

        if (sistemMiktari < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(sistemMiktari), "Sistem miktari negatif olamaz.");
        }

        SayimId = sayimId;
        IsletmeId = isletmeId;
        TupTuruId = tupTuruId;
        StokDurumu = stokDurumu;
        SayilanMiktar = sayilanMiktar;
        SistemMiktari = sistemMiktari;
        Fark = sayilanMiktar - sistemMiktari;
    }

    public Guid SayimId { get; private set; }

    public Guid IsletmeId { get; private set; }

    public Guid TupTuruId { get; private set; }

    public StokDurumu StokDurumu { get; private set; }

    public int SayilanMiktar { get; private set; }

    public int SistemMiktari { get; private set; }

    public int Fark { get; private set; }
}
