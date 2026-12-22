namespace TupBayiProje.Moduller.Sales.Domain;

// TBP-181 / SOT-REP-001: satis gunluk rapor projection'inin
// reconciliation calisma kaydi (Accounting rapor_uyum kalibi). Her
// calisma — drift bulsa da bulmasa da — append-only rapor_satis_uyum'a iz
// birakir; drift sessizce duzeltilemez, onarim yalnizca rebuild
// fonksiyonuyladir.
public sealed class RaporUyum
{
    public const string KaynakSatisGun = "satis_gun";

    private RaporUyum(
        Guid id,
        Guid isletmeId,
        string kaynak,
        bool driftVar,
        int kalemSayisi,
        bool onarildi,
        string detay,
        DateTimeOffset calismaZamani)
    {
        Id = id;
        IsletmeId = isletmeId;
        Kaynak = kaynak;
        DriftVar = driftVar;
        KalemSayisi = kalemSayisi;
        Onarildi = onarildi;
        Detay = detay;
        CalismaZamani = calismaZamani;
    }

    public Guid Id { get; private set; }

    public Guid IsletmeId { get; private set; }

    // Hangi projection uyumlastirildi: yalniz satis_gun.
    public string Kaynak { get; private set; }

    public bool DriftVar { get; private set; }

    public int KalemSayisi { get; private set; }

    public bool Onarildi { get; private set; }

    public string Detay { get; private set; }

    public DateTimeOffset CalismaZamani { get; private set; }

    public static RaporUyum Olustur(
        Guid isletmeId,
        string kaynak,
        bool driftVar,
        int kalemSayisi,
        bool onarildi,
        string detay,
        DateTimeOffset simdi)
    {
        if (kaynak is not KaynakSatisGun)
        {
            throw new ArgumentException("Uyum kaynagi tanimli kumeden olmalidir.", nameof(kaynak));
        }

        if (kalemSayisi < 0 || driftVar != (kalemSayisi > 0))
        {
            throw new ArgumentException(
                "Kalem sayisi drift isaretiyle tutarli olmalidir.", nameof(kalemSayisi));
        }

        if (onarildi && !driftVar)
        {
            throw new ArgumentException(
                "Onarim ancak drift varken yapilir.", nameof(onarildi));
        }

        var metin = (detay ?? string.Empty).Trim();
        if (metin.Length is 0 or > 4000)
        {
            throw new ArgumentException("Detay 1-4000 karakter olmalidir.", nameof(detay));
        }

        return new RaporUyum(
            Guid.CreateVersion7(simdi.UtcDateTime),
            isletmeId,
            kaynak,
            driftVar,
            kalemSayisi,
            onarildi,
            metin,
            simdi.ToUniversalTime());
    }
}
