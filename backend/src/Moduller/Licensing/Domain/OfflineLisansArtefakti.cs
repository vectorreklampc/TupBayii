using System.Globalization;
using System.Text;

namespace TupBayiProje.Moduller.Licensing.Domain;

// ADR-010 / TBP-172: cihaza bagli, imzali offline lisans artefakti. Imzalanan
// tek kanonik bayt dizisi alanlarin sabit siralamasindan uretilir; serbest
// serilestirme veya alan eklemesi imzayi bozar (fail-closed).
public sealed class OfflineLisansArtefakti
{
    public const string Surum = "v1";
    public const string HataKoduBicimGecersiz = "OFFLINE_BICIM_GECERSIZ";
    public static readonly TimeSpan GecerlilikSuresi = TimeSpan.FromDays(7);

    private OfflineLisansArtefakti(
        string anahtarKimligi, Guid lisansId, Guid cihazId, Guid tenantId,
        DateTimeOffset duzenlemeZamani, DateTimeOffset gecerlilikBitisi)
    {
        AnahtarKimligi = anahtarKimligi;
        LisansId = lisansId;
        CihazId = cihazId;
        TenantId = tenantId;
        DuzenlemeZamani = duzenlemeZamani;
        GecerlilikBitisi = gecerlilikBitisi;
    }

    public string AnahtarKimligi { get; }

    public Guid LisansId { get; }

    public Guid CihazId { get; }

    public Guid TenantId { get; }

    public DateTimeOffset DuzenlemeZamani { get; }

    public DateTimeOffset GecerlilikBitisi { get; }

    // Uretim yalniz Aktif lisans + Aktif cihaz icin yapilir; guard cagiran
    // (OfflineLisansUretici) tarafindadir, tip yalnizca degismez veriyi tasir.
    public static OfflineLisansArtefakti Olustur(
        string anahtarKimligi, Guid lisansId, Guid cihazId, Guid tenantId, DateTimeOffset duzenlemeZamani)
    {
        AnahtarKimligiDogrula(anahtarKimligi);
        var duzenleme = Saniye(duzenlemeZamani);
        return new OfflineLisansArtefakti(
            anahtarKimligi, lisansId, cihazId, tenantId, duzenleme, duzenleme + GecerlilikSuresi);
    }

    public byte[] KanonikBayt() => Encoding.ASCII.GetBytes(string.Join(
        '|',
        Surum,
        AnahtarKimligi,
        LisansId.ToString("N"),
        CihazId.ToString("N"),
        TenantId.ToString("N"),
        DuzenlemeZamani.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture),
        GecerlilikBitisi.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)));

    internal static OfflineLisansArtefakti? KanonikBaytiCoz(ReadOnlySpan<byte> bayt)
    {
        foreach (var b in bayt)
        {
            if (b is < 0x20 or > 0x7E)
            {
                return null;
            }
        }

        var parcalar = Encoding.ASCII.GetString(bayt).Split('|');
        if (parcalar.Length != 7 || parcalar[0] != Surum
            || !AnahtarKimligiGecerliMi(parcalar[1])
            || !Guid.TryParseExact(parcalar[2], "N", out var lisansId)
            || !Guid.TryParseExact(parcalar[3], "N", out var cihazId)
            || !Guid.TryParseExact(parcalar[4], "N", out var tenantId)
            || !long.TryParse(parcalar[5], NumberStyles.None, CultureInfo.InvariantCulture, out var duzenleme)
            || !long.TryParse(parcalar[6], NumberStyles.None, CultureInfo.InvariantCulture, out var bitis)
            || duzenleme > DateTimeOffset.MaxValue.ToUnixTimeSeconds() / 2
            || bitis > DateTimeOffset.MaxValue.ToUnixTimeSeconds() / 2
            || bitis - duzenleme != (long)GecerlilikSuresi.TotalSeconds)
        {
            return null;
        }

        var artefakt = new OfflineLisansArtefakti(
            parcalar[1], lisansId, cihazId, tenantId,
            DateTimeOffset.FromUnixTimeSeconds(duzenleme), DateTimeOffset.FromUnixTimeSeconds(bitis));

        // Yeniden uretilen kanonik bicim girdiyle birebir ayni olmali (ornegin bas sifir kabul edilmez).
        return artefakt.KanonikBayt().AsSpan().SequenceEqual(bayt) ? artefakt : null;
    }

    private static DateTimeOffset Saniye(DateTimeOffset zaman) =>
        DateTimeOffset.FromUnixTimeSeconds(zaman.ToUnixTimeSeconds());

    private static void AnahtarKimligiDogrula(string anahtarKimligi)
    {
        if (!AnahtarKimligiGecerliMi(anahtarKimligi))
        {
            throw new ArgumentException(
                $"{HataKoduBicimGecersiz}: anahtar kimligi 1-32 karakterlik [A-Za-z0-9_-] olmalidir.",
                nameof(anahtarKimligi));
        }
    }

    private static bool AnahtarKimligiGecerliMi(string? kid) =>
        !string.IsNullOrEmpty(kid) && kid.Length <= 32
        && kid.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-');
}
