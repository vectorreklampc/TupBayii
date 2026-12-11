namespace TupBayiProje.Moduller.Accounting.Domain;

// TBP-101 / SOT-ACC-001: aging dilimleri — kapali kume; dilim sinirlari
// cari raporlamanin kanonik parcalanmasidir, baska modulde kopyalanmaz.
public enum VadeAsimDilimi
{
    VadesiGelmemis = 0,
    Gecikme1Ve30 = 1,
    Gecikme31Ve60 = 2,
    Gecikme61Ve90 = 3,
    Gecikme90Uzeri = 4,
}

public static class VadeAsimi
{
    // Gecikme gunu = bugun - vadeTarihi; vadesi gelmemis veya gunu bugun
    // olan kayit ilk dilimdedir. vade_tarihi olmayan kayit aging'e girmez
    // (cagiran filtreler).
    public static VadeAsimDilimi Dilim(DateOnly vadeTarihi, DateOnly bugun)
    {
        var gecikmeGunu = bugun.DayNumber - vadeTarihi.DayNumber;
        return gecikmeGunu switch
        {
            <= 0 => VadeAsimDilimi.VadesiGelmemis,
            <= 30 => VadeAsimDilimi.Gecikme1Ve30,
            <= 60 => VadeAsimDilimi.Gecikme31Ve60,
            <= 90 => VadeAsimDilimi.Gecikme61Ve90,
            _ => VadeAsimDilimi.Gecikme90Uzeri,
        };
    }
}
