namespace TupBayiProje.Moduller.Sales.Domain;

// TBP-181 / SOT-REP-001: (isletme, is_gunu) bazinda gunluk satis rapor
// projection'i. satis UPDATE trigger'iyla ayni tx'te beslenir;
// ledger'dan turetilir, authoritative degildir ve
// rapor_satis_gun_rebuild ile yeniden uretilebilir. Salt-okunurdur —
// dogrudan yazim DB guard'i ile reddedilir.
// Kova semantigi: brut tamamlananlar tamamlanma_zamani gununde
// (reversal satirlari haric — idempotency_key 'satis-ters:%' kalibi);
// iptal/ters duzeltmeleri kendi gecis gununde ayri kolonlarda izlenir,
// brut netlestirilmez.
public sealed class RaporSatisGun
{
    private RaporSatisGun()
    {
    }

    public Guid IsletmeId { get; private set; }

    public DateOnly IsGunu { get; private set; }

    public int TamamlananAdet { get; private set; }

    public decimal TamamlananTutar { get; private set; }

    // satis_odeme odeme_turu kirilimi — parcali odemeler ture gore
    // bolunur; toplamlari tamamlanan_tutar'a esittir.
    public decimal NakitTutar { get; private set; }

    public decimal KartTutar { get; private set; }

    public decimal BankaTutar { get; private set; }

    public decimal CariTutar { get; private set; }

    public int IptalAdet { get; private set; }

    public decimal IptalTutar { get; private set; }

    public int TersAdet { get; private set; }

    public decimal TersTutar { get; private set; }

    // katki veren kaynak satirlarin son gecis zamani — kaynakVersiyon
    // damgasinin kaynagi.
    public DateTimeOffset GuncellemeZamani { get; private set; }
}
