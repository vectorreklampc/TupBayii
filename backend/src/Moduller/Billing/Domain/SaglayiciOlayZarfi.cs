namespace TupBayiProje.Moduller.Billing.Domain;

// TBP-168 / §5: ham provider webhook zarfi. Imza dogrulamasi ham govde
// uzerinden yapilir; vendor'a ozel imza/zaman basliklarinin secimi tamamen
// adapter'a aittir — giris katmani tum basliklari oldugu gibi iletir ve
// provider'in hangi basliklari kullandigini bilmez. Zarf secret veya tam
// odeme verisini log/audit'e tasimaz — adapter parse eder.
public sealed record SaglayiciOlayZarfi
{
    public SaglayiciOlayZarfi(ReadOnlyMemory<byte> hamGovde, IReadOnlyDictionary<string, string> basliklar)
    {
        ArgumentNullException.ThrowIfNull(basliklar);
        // RFC 9110: baslik adlari case-insensitive — adapter kabul edilen
        // yazimlara bagli kalmaz. Ayni adin farkli yazimlarla tekrari (header
        // smuggling) Dictionary ctor'unun ArgumentException'i ile reddedilir.
        Basliklar = new Dictionary<string, string>(basliklar, StringComparer.OrdinalIgnoreCase).AsReadOnly();
        HamGovde = hamGovde;
    }

    public ReadOnlyMemory<byte> HamGovde { get; }

    public IReadOnlyDictionary<string, string> Basliklar { get; }
}
