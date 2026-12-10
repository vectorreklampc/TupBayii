using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace TupBayiProje.Moduller.Identity.Domain;

// SOT-IDN-001 (TBP-249 yorum 11167): sunucuda yalniz guclu, tuzlu parola ozeti tutulur.
// Bicim: pbkdf2-sha512$<yineleme>$<tuz base64>$<ozet base64>. Bozuk veya zayif ozet fail-closed reddedilir.
public static class ParolaOzetleyici
{
    public const string Onek = "pbkdf2-sha512$";
    public const int AsgariParolaUzunlugu = 12;
    public const int AzamiParolaUzunlugu = 256;

    // OWASP Password Storage Cheat Sheet PBKDF2-HMAC-SHA512 asgarisi.
    private const int Yineleme = 210_000;
    private const int AzamiYineleme = 10_000_000;
    private const int TuzUzunlugu = 16;
    private const int OzetUzunlugu = 64;

    public static string Ozetle(string parola)
    {
        ArgumentNullException.ThrowIfNull(parola);

        if (parola.Length is < AsgariParolaUzunlugu or > AzamiParolaUzunlugu)
        {
            throw new ArgumentException(
                $"Parola {AsgariParolaUzunlugu}-{AzamiParolaUzunlugu} karakter olmalidir.", nameof(parola));
        }

        var tuz = RandomNumberGenerator.GetBytes(TuzUzunlugu);
        var ozet = Turet(parola, tuz, Yineleme);

        return string.Create(
            CultureInfo.InvariantCulture,
            $"{Onek}{Yineleme}${Convert.ToBase64String(tuz)}${Convert.ToBase64String(ozet)}");
    }

    public static bool Dogrula(string parola, string ozet)
    {
        if (parola is null || parola.Length > AzamiParolaUzunlugu || ozet is null
            || !ozet.StartsWith(Onek, StringComparison.Ordinal))
        {
            return false;
        }

        var parcalar = ozet[Onek.Length..].Split('$');
        if (parcalar.Length != 3
            || !int.TryParse(parcalar[0], NumberStyles.None, CultureInfo.InvariantCulture, out var yineleme)
            || yineleme is < Yineleme or > AzamiYineleme)
        {
            return false;
        }

        var tuz = new byte[TuzUzunlugu];
        var beklenen = new byte[OzetUzunlugu];
        if (!Convert.TryFromBase64String(parcalar[1], tuz, out var tuzUzunlugu) || tuzUzunlugu != TuzUzunlugu
            || !Convert.TryFromBase64String(parcalar[2], beklenen, out var ozetUzunlugu) || ozetUzunlugu != OzetUzunlugu)
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(Turet(parola, tuz, yineleme), beklenen);
    }

    private static byte[] Turet(string parola, byte[] tuz, int yineleme) =>
        Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(parola), tuz, yineleme, HashAlgorithmName.SHA512, OzetUzunlugu);
}
