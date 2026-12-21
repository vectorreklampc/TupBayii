using System.Buffers.Text;
using System.Security.Cryptography;

namespace TupBayiProje.Moduller.Licensing.Domain;

public enum OfflineLisansDogrulamaSonucu
{
    Gecerli,
    BicimGecersiz,
    AnahtarBilinmiyor,
    ImzaGecersiz,
    CihazUyumsuz,
    SaatGeriAlindi,
    SureDoldu,
}

// ADR-010 / TBP-172: fail-closed referans dogrulayici. Siralama kasitlidir:
// bicim -> kid -> imza -> baglam -> saat -> sure. Imza dogrulanmadan icerik
// hakkinda karar verilmez. Public key SubjectPublicKeyInfo (DER) olarak gelir.
// SonGorulen: cagiran bunu kalici saklar. Imzasi dogrulanmis her kontrolde (SureDoldu
// dahil) ilerler; boylece sure dolduktan sonra saati geri alip artefakti yeniden
// gecerli kilmak mumkun olmaz. Imzasiz/bozuk girdi saati ilerletemez.
public readonly record struct OfflineLisansKarari(OfflineLisansDogrulamaSonucu Sonuc, DateTimeOffset? SonGorulen);

public static class OfflineLisansDogrulayici
{
    public const string NistP256Oid = "1.2.840.10045.3.1.7";
    private const int ImzaUzunlugu = 64;

    // Monoton saat toleransi (TBP-172 Human Gate karari): NTP duzeltmesi ve kucuk kayma.
    public static readonly TimeSpan SaatToleransi = TimeSpan.FromMinutes(5);

    public const char Ayirac = '.';

    public static string Birlestir(OfflineLisansArtefakti artefakt, byte[] imza)
    {
        ArgumentNullException.ThrowIfNull(artefakt);
        ArgumentNullException.ThrowIfNull(imza);
        return $"{Base64Url.EncodeToString(artefakt.KanonikBayt())}{Ayirac}{Base64Url.EncodeToString(imza)}";
    }

    // sonGorulen: cihazin daha once gordugu en ileri dogrulanmis zaman (kalici, istemci tarafi).
    public static OfflineLisansKarari Dogrula(
        string? token,
        IReadOnlyDictionary<string, byte[]> herkeseAcikAnahtarlar,
        Guid cihazId,
        Guid tenantId,
        DateTimeOffset simdi,
        DateTimeOffset? sonGorulen)
    {
        ArgumentNullException.ThrowIfNull(herkeseAcikAnahtarlar);

        if (!TokenAyir(token, out var kanonik, out var imza))
        {
            return new(OfflineLisansDogrulamaSonucu.BicimGecersiz, sonGorulen);
        }

        var artefakt = OfflineLisansArtefakti.KanonikBaytiCoz(kanonik);
        if (artefakt is null)
        {
            return new(OfflineLisansDogrulamaSonucu.BicimGecersiz, sonGorulen);
        }

        if (!herkeseAcikAnahtarlar.TryGetValue(artefakt.AnahtarKimligi, out var anahtar))
        {
            return new(OfflineLisansDogrulamaSonucu.AnahtarBilinmiyor, sonGorulen);
        }

        if (!ImzaGecerliMi(kanonik, imza, anahtar))
        {
            return new(OfflineLisansDogrulamaSonucu.ImzaGecersiz, sonGorulen);
        }

        if (artefakt.CihazId != cihazId || artefakt.TenantId != tenantId)
        {
            return new(OfflineLisansDogrulamaSonucu.CihazUyumsuz, sonGorulen);
        }

        var an = simdi.ToUniversalTime();
        if (an < artefakt.DuzenlemeZamani - SaatToleransi
            || (sonGorulen is { } son && an < son - SaatToleransi))
        {
            return new(OfflineLisansDogrulamaSonucu.SaatGeriAlindi, sonGorulen);
        }

        var ilerleyen = sonGorulen is { } onceki && onceki > an ? onceki : an;
        // Sure karari ilerleyen zamanla verilir: tolerans icindeki geri kayma suresi dolmus artefakti canlandirmaz.
        return new(
            ilerleyen >= artefakt.GecerlilikBitisi
                ? OfflineLisansDogrulamaSonucu.SureDoldu
                : OfflineLisansDogrulamaSonucu.Gecerli,
            ilerleyen);
    }

    private static bool TokenAyir(string? token, out byte[] kanonik, out byte[] imza)
    {
        kanonik = [];
        imza = [];
        if (string.IsNullOrEmpty(token) || token.Length > 1024)
        {
            return false;
        }

        var parcalar = token.Split(Ayirac);
        if (parcalar.Length != 2
            || !Base64Url.IsValid(parcalar[0]) || !Base64Url.IsValid(parcalar[1]))
        {
            return false;
        }

        kanonik = Base64Url.DecodeFromChars(parcalar[0]);
        imza = Base64Url.DecodeFromChars(parcalar[1]);
        return true;
    }

    private static bool ImzaGecerliMi(byte[] kanonik, byte[] imza, byte[] anahtarSpki)
    {
        if (imza.Length != ImzaUzunlugu)
        {
            return false;
        }

        try
        {
            using var ecdsa = ECDsa.Create();
            ecdsa.ImportSubjectPublicKeyInfo(anahtarSpki, out _);
            if (ecdsa.ExportParameters(false).Curve.Oid.Value != NistP256Oid)
            {
                return false;
            }

            return ecdsa.VerifyData(
                kanonik, imza, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        }
        catch (CryptographicException)
        {
            return false;
        }
    }
}
