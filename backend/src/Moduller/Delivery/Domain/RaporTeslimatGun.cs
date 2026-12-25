namespace TupBayiProje.Moduller.Delivery.Domain;

// TBP-184 / SOT-REP-001: (isletme, is_gunu) bazinda gunluk teslimat
// projection'i. teslimat ve teslimat_denemesi trigger'lariyla ayni tx'te
// beslenir; authoritative degildir, rapor_teslimat_gun_rebuild ile
// yeniden uretilir. Dogrudan yazim DB guard'i ile reddedilir.
// Is gunu kapanis_zamani'nin Europe/Istanbul gunudur: teslimat sayilari
// teslimatin, bos toplami ve nedenler denemenin kapanis gununden gelir.
public sealed class RaporTeslimatGun
{
    private RaporTeslimatGun()
    {
    }

    public Guid IsletmeId { get; private set; }

    public DateOnly IsGunu { get; private set; }

    public int TeslimEdilenAdet { get; private set; }

    public int BasarisizAdet { get; private set; }

    public int AlinanBosToplam { get; private set; }

    public int MusteriYokAdet { get; private set; }

    public int AdresHataliAdet { get; private set; }

    public int OdemeReddiAdet { get; private set; }

    public int DigerAdet { get; private set; }

    // Katki veren son kapanis zamani — kaynakVersiyon damgasinin kaynagi.
    public DateTimeOffset GuncellemeZamani { get; private set; }
}
