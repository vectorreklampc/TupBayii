namespace TupBayiProje.Moduller.Delivery.Domain;

// TBP-137 / sozlesme 2.3: basarisiz teslimat denemesinin neden kodu
// kapali kumedir — serbest metin state degildir, Basarisiz duruma
// gecis neden kodu olmadan mumkun degildir. Sozlesme ornegi
// (MUSTERI_YOK, ADRES_HATALI, ODEME_REDDI, DIGER) bu dosyada kanonik
// kume olarak sabitlenir; ck_deneme_neden kisitiyla DB katmaninda da
// zorlanir.
public static class BasarisizlikNedeni
{
    public const string MusteriYok = "MUSTERI_YOK";

    public const string AdresHatali = "ADRES_HATALI";

    public const string OdemeReddi = "ODEME_REDDI";

    public const string Diger = "DIGER";

    public static readonly IReadOnlySet<string> Kume =
        new HashSet<string>(StringComparer.Ordinal)
        {
            MusteriYok, AdresHatali, OdemeReddi, Diger,
        };

    public static bool GecerliMi(string? nedenKodu) =>
        nedenKodu is not null && Kume.Contains(nedenKodu);
}
