namespace TupBayiProje.Moduller.Tenancy.Altyapi;

// TBP-68 / ADR-016: tek turun gorunur sonucu — sonraki host/denetim kaydi bu
// sayaclara yaslanir; basari kaniti olarak tenant is durumunun yerine gecmez.
// BeklenmeyenHata: is basina yukselen beklenmeyen istisna sayisi; o is Calisiyor'da
// kalir ve kira dolunca kurtarma fazinda tekrar islenir.
public sealed record TenantMigrationTurSonucu(
    int KirasiDolmusKurtarilan,
    int YenidenKuyrulanan,
    int BasarisizYapilan,
    int Islenen,
    int BeklenmeyenHata);
