using System.Text.RegularExpressions;

namespace TupBayiProje.Moduller.Tenancy.Domain;

// Kanonik EF migration kimligi bicimi (yyyyMMddHHmmss_Ad). TenantMigrationSurumu'nun
// forward-only ordinal karsilastirmasi ve TenantMigrationIsi'nin hedef surumu ayni
// bicimi paylasir; sabit genislikli zaman damgasi on eki ordinal siralamayi monotonlukla
// esdeger kilar.
internal static class SurumKimligiDogrulayici
{
    internal const int MaxUzunluk = 128;

    private static readonly Regex Kalip = new(@"^\d{14}_[A-Za-z][A-Za-z0-9_]*$", RegexOptions.Compiled);

    internal static void Dogrula(string surumId, string hataKodu, string parametreAdi)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(surumId, parametreAdi);
        if (surumId.Length > MaxUzunluk || !Kalip.IsMatch(surumId))
        {
            throw new ArgumentException(
                $"{hataKodu}: surum kimligi yyyyMMddHHmmss_Ad biciminde ve {MaxUzunluk} karakteri asmamali olmalidir.",
                parametreAdi);
        }
    }
}
