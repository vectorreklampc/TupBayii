namespace TupBayiProje.Moduller.Tenancy.Altyapi;

// TBP-68 / ADR-016: kuyruk turu parametreleri. Kesin degerler 100+ tenant PoC
// olcumuyle belirlenecek (Tenant-Veritabani-Onbellek-Parametreleri ile ayni gerekce);
// buradaki varsayilanlar ara degerlerdir, nihai iddia tasimaz.
public sealed class TenantMigrationToplayiciSecenekleri
{
    public TenantMigrationToplayiciSecenekleri(
        int topluBoyutu,
        TimeSpan isArasiBekleme,
        int maxDeneme,
        TimeSpan kiraSuresi)
    {
        if (topluBoyutu <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(topluBoyutu), "Toplu boyutu sifirdan buyuk olmalidir.");
        }

        if (isArasiBekleme < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(isArasiBekleme), "Is arasi bekleme negatif olamaz.");
        }

        if (maxDeneme <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxDeneme), "Max deneme sifirdan buyuk olmalidir.");
        }

        if (kiraSuresi <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(kiraSuresi), "Kira suresi sifirdan buyuk olmalidir.");
        }

        TopluBoyutu = topluBoyutu;
        IsArasiBekleme = isArasiBekleme;
        MaxDeneme = maxDeneme;
        KiraSuresi = kiraSuresi;
    }

    public int TopluBoyutu { get; }

    public TimeSpan IsArasiBekleme { get; }

    public int MaxDeneme { get; }

    public TimeSpan KiraSuresi { get; }
}
