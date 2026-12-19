namespace TupBayiProje.Moduller.Inventory.Domain;

// SOT-INV-003 / ADR-005: reconciliation calismasinin gorunur kaydi.
// Projection drift'i sessizce duzeltilemez; her uyum calismasi — drift
// bulsa da bulmasa da — bu tabloya iz birakir. Append-only'dir: kayit
// ne silinebilir ne degistirilebilir.
public sealed class StokUyum
{
    private StokUyum(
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

    // Ledger'dan hesaplanan net bakiye ile projection arasinda fark
    // bulundu mu.
    public bool DriftVar { get; private set; }

    // Farkli bakiye anahtari (lokasyon, tup turu, durum) sayisi.
    public int KalemSayisi { get; private set; }

    // Bu calismada projection ledger'dan rebuild edildiyse dogru —
    // duzeltme yalnizca rebuild ile yapilir (SOT-INV-003).
    public bool Onarildi { get; private set; }

    // Drift kalemlerinin okunur ozeti ("lok:tur:durum defter/projection").
    public string Detay { get; private set; }

    public DateTimeOffset CalismaZamani { get; private set; }

    public static StokUyum Olustur(
        Guid isletmeId,
        bool driftVar,
        int kalemSayisi,
        bool onarildi,
        string detay,
        DateTimeOffset simdi)
    {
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

        return new StokUyum(
            Guid.CreateVersion7(),
            isletmeId,
            driftVar,
            kalemSayisi,
            onarildi,
            detay,
            simdi.ToUniversalTime());
    }
}
