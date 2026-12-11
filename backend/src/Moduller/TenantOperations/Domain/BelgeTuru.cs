namespace TupBayiProje.Moduller.TenantOperations.Domain;

// TBP-91 / SOT sozlesmesi 2 madde: insan okunabilir belge numaralandirmasinin
// kapali tur sozlugu. Ekran prefix'leri Figma'dan teyit edildi
// (ORD-2026-00124, SAT-2026-000184, TAH-2026-000042, IA-202400012,
// DUZ-202400006); ASCII standardi geregi DUZ kullanilir.
public enum BelgeTuru
{
    // Satis belgesi (Sales aggregate'inin gorunen numarasi)
    Satis = 1,

    // Siparis belgesi
    Siparis = 2,

    // Tahsilat makbuzu
    Tahsilat = 3,

    // Iade belgesi
    Iade = 4,

    // Duzeltme belgesi
    Duzeltme = 5,
}

public static class BelgeTuruUzantilari
{
    // Numara metnine yazilan kisa prefix; DB'de de bu deger tutulur.
    public static string Onek(this BelgeTuru tur) => tur switch
    {
        BelgeTuru.Satis => "SAT",
        BelgeTuru.Siparis => "ORD",
        BelgeTuru.Tahsilat => "TAH",
        BelgeTuru.Iade => "IA",
        BelgeTuru.Duzeltme => "DUZ",
        _ => throw new ArgumentOutOfRangeException(nameof(tur), tur, "Bilinmeyen belge turu."),
    };

    public static BelgeTuru OnektenTure(this string onek) => onek switch
    {
        "SAT" => BelgeTuru.Satis,
        "ORD" => BelgeTuru.Siparis,
        "TAH" => BelgeTuru.Tahsilat,
        "IA" => BelgeTuru.Iade,
        "DUZ" => BelgeTuru.Duzeltme,
        _ => throw new ArgumentOutOfRangeException(nameof(onek), onek, "Bilinmeyen belge turu oneki."),
    };
}
