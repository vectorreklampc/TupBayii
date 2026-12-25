namespace TupBayiProje.Moduller.Delivery.Domain;

// TBP-184 / SOT-REP-001: rapor_teslimat_gun uyum calismasinin kaydi. Her
// calisma — fark bulsa da bulmasa da — append-only rapor_teslimat_uyum'a
// iz birakir; onarim yalniz rebuild fonksiyonuyladir.
public sealed class RaporUyum
{
    private RaporUyum(
        Guid id,
        Guid isletmeId,
        bool driftVar,
        int kalemSayisi,
        bool onarildi,
        string detay,
        DateTimeOffset calismaZamani)
    {
        Id = id;
        IsletmeId = isletmeId;
        DriftVar = driftVar;
        KalemSayisi = kalemSayisi;
        Onarildi = onarildi;
        Detay = detay;
        CalismaZamani = calismaZamani;
    }

    public Guid Id { get; private set; }

    public Guid IsletmeId { get; private set; }

    public bool DriftVar { get; private set; }

    public int KalemSayisi { get; private set; }

    public bool Onarildi { get; private set; }

    public string Detay { get; private set; }

    public DateTimeOffset CalismaZamani { get; private set; }

    public static RaporUyum Olustur(
        Guid isletmeId, int kalemSayisi, bool onarildi, string detay, DateTimeOffset simdi)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(kalemSayisi);
        var driftVar = kalemSayisi > 0;
        if (onarildi && !driftVar)
        {
            throw new ArgumentException("Onarim ancak drift varken yapilir.", nameof(onarildi));
        }

        var metin = (detay ?? string.Empty).Trim();
        if (metin.Length is 0 or > 4000)
        {
            throw new ArgumentException("Detay 1-4000 karakter olmalidir.", nameof(detay));
        }

        return new RaporUyum(
            Guid.CreateVersion7(simdi.UtcDateTime),
            isletmeId,
            driftVar,
            kalemSayisi,
            onarildi,
            metin,
            simdi.ToUniversalTime());
    }
}
