namespace TupBayiProje.Moduller.Accounting.Domain;

// TBP-149 / SOT-ACC-002: (kasa, is_gunu) bazinda rapor projection'i.
// kasa_hareket ve gun_sonu trigger'lariyla ayni tx'te beslenir;
// ledger'dan turetilir, authoritative degildir ve rebuild
// fonksiyonuyla yeniden uretilebilir. Salt-okunurdur — dogrudan
// yazim DB guard'i ile reddedilir.
public sealed class RaporKasaGun
{
    private RaporKasaGun()
    {
    }

    public Guid IsletmeId { get; private set; }

    public Guid KasaId { get; private set; }

    public DateOnly IsGunu { get; private set; }

    // Beklenen filtresiyle ayni kural (§2.6): Nakit-etkili ve
    // SayimFarki olmayan Giris/Cikis satirlari.
    public decimal NakitGiris { get; private set; }

    public decimal NakitCikis { get; private set; }

    // Yone gore net (gun sonu kirilimiyla ayni kural): ters satir
    // orijinalini geri alir; kapali gun duzeltmesinin dustugu gunde
    // deger negatif olabilir.
    public decimal KartToplam { get; private set; }

    public decimal BankaToplam { get; private set; }

    // Isaretli: Giris +tutar, Cikis -tutar.
    public decimal SayimFarki { get; private set; }

    public int SatirSayisi { get; private set; }

    // gun_sonu snapshot'i — sayim yapilmadikca NULL kalir.
    public string? GunDurum { get; private set; }

    public decimal? SayilanTutar { get; private set; }

    public decimal? BeklenenTutar { get; private set; }

    public decimal? Fark { get; private set; }

    public DateTimeOffset GuncellemeZamani { get; private set; }
}
