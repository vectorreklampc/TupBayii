namespace TupBayiProje.Moduller.Sync.Domain;

// Sozlesme §3 yetenek matrisinin server aynasi — istemci (tup_sync
// KomutTipiKumesi) ile birebir ayni kapali kume; matris disi tip
// KOMUT_TIPI_BILINMIYOR ile sessizce islenmeden reddedilir.
public static class KomutTipiKumesi
{
    public const string SatisTaslakOlustur = "satis-taslak-olustur";
    public const string SatisKalemEkle = "satis-kalem-ekle";
    public const string SatisKalemCikar = "satis-kalem-cikar";
    public const string SatisTamamla = "satis-tamamla";
    public const string GorevYolaCik = "gorev-yola-cik";
    public const string TeslimatBasarisizBildir = "teslimat-basarisiz-bildir";
    public const string TeslimEt = "teslim-et";

    public static readonly IReadOnlySet<string> Acik = new HashSet<string>(StringComparer.Ordinal)
    {
        SatisTaslakOlustur,
        SatisKalemEkle,
        SatisKalemCikar,
        SatisTamamla,
        GorevYolaCik,
        TeslimatBasarisizBildir,
        TeslimEt,
    };

    public static bool AcikMi(string komutTipi) => Acik.Contains(komutTipi);
}
