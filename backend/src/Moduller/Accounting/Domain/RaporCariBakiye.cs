namespace TupBayiProje.Moduller.Accounting.Domain;

// TBP-149 / SOT-ACC-002: (isletme, musteri) bazinda cari rapor
// projection'i — cari_hareket append-only defterinden turetilir;
// authoritative degildir, rebuild ile yeniden uretilebilir.
public sealed class RaporCariBakiye
{
    private RaporCariBakiye()
    {
    }

    public Guid IsletmeId { get; private set; }

    public Guid MusteriId { get; private set; }

    public decimal BorcToplam { get; private set; }

    public decimal AlacakToplam { get; private set; }

    public int SatirSayisi { get; private set; }

    public DateTimeOffset SonKayitZamani { get; private set; }

    // Okunurluk icin turetilmis alan: pozitif musteri borclu.
    public decimal NetBakiye => BorcToplam - AlacakToplam;
}
