namespace TupBayiProje.Moduller.Reporting.Altyapi;

// TBP-184: rapor is gunu tenant yerel gunudur; tek dilim pilot varsayimi
// geregi Europe/Istanbul (Kasa-GunSonu sozlesmesi 2.6). Projection
// trigger'lariyla ayni dilim kullanilir, yoksa dashboard ile raporlar
// gece yarisindan sonraki uc saatte ayrisir.
public static class IsGunu
{
    private static readonly TimeZoneInfo Istanbul = DilimiGetir();

    public static DateOnly Turet(DateTimeOffset an) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(an, Istanbul).DateTime);

    // [ilkGun, sonGun] kapali gun araligini [Ilk, Son) UTC anlarina cevirir.
    // Takvimin iki ucundaki gunun siniri temsil edilemez; Min/MaxValue'yu
    // Npgsql sonsuz sinir olarak yazar.
    public static (DateTimeOffset Ilk, DateTimeOffset Son) Aralik(DateOnly ilkGun, DateOnly sonGun) =>
        (ilkGun == DateOnly.MinValue ? DateTimeOffset.MinValue : Baslangic(ilkGun),
         sonGun == DateOnly.MaxValue ? DateTimeOffset.MaxValue : Baslangic(sonGun.AddDays(1)));

    private static DateTimeOffset Baslangic(DateOnly gun)
    {
        var yerel = gun.ToDateTime(TimeOnly.MinValue);
        return new DateTimeOffset(yerel - Istanbul.GetUtcOffset(yerel), TimeSpan.Zero);
    }

    private static TimeZoneInfo DilimiGetir()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Turkey Standard Time");
        }
    }
}
