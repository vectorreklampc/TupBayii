namespace TupBayiProje.Moduller.Accounting.Domain;

// TBP-149 / SOT-ACC-002: kasa-gun ve cari bakiye projection'larinin
// reconciliation calisma kaydi (stok_uyum kalibi). Her calisma — drift
// bulsa da bulmasa da — append-only rapor_uyum'a iz birakir; drift
// sessizce duzeltilemez, onarim yalnizca rebuild fonksiyonuyladir.
public sealed class RaporUyum
{
    public const string KaynakKasaGun = "kasa_gun";

    public const string KaynakCariBakiye = "cari_bakiye";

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

    // Hangi projection uyumlastirildi: kasa_gun veya cari_bakiye.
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
        if (kaynak is not (KaynakKasaGun or KaynakCariBakiye))
        {
            throw new ArgumentException("Uyum kaynagi tanimli kumeden olmalidir.", nameof(kaynak));
        }

        if (kalemSayisi < 0)
        {
            throw new ArgumentException("Kalem sayisi negatif olamaz.", nameof(kalemSayisi));
        }

        if (driftVar != (kalemSayisi > 0))
        {
            throw new ArgumentException("Drift bayragi kalem sayisiyla tutarli olmalidir.", nameof(driftVar));
        }

        if (onarildi && !driftVar)
        {
            throw new ArgumentException("Drift yokken onarim kaydi anlamsizdir.", nameof(onarildi));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(detay);
        if (detay.Length > 4000)
        {
            throw new ArgumentException("Detay 4000 karakteri asamaz.", nameof(detay));
        }

        return new RaporUyum(
            Guid.CreateVersion7(),
            isletmeId,
            kaynak,
            driftVar,
            kalemSayisi,
            onarildi,
            detay,
            simdi.ToUniversalTime());
    }
}
