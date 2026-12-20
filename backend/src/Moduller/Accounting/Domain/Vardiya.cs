namespace TupBayiProje.Moduller.Accounting.Domain;

// SOT-ACC-002 / TBP-143 (sozlesme §2.1): kasa uzerinde acilis-kapanis
// oturumu. Bir kasada ayni anda tek Acik vardiya (DB unique partial index).
// Tek yonlu gecis: Acik -> Kapali; kapanis aninda defter-turetimli beklenen
// tutar write-once snapshot'lanir.
public sealed class Vardiya
{
    public const int IdempotencyAnahtariAzamiUzunlugu = 64;

    private Vardiya(
        Guid id, Guid isletmeId, Guid kasaId, decimal acilisDevirTutari,
        Guid acanKullaniciId, string idempotencyAnahtari)
    {
        Id = id;
        IsletmeId = isletmeId;
        KasaId = kasaId;
        AcilisDevirTutari = acilisDevirTutari;
        AcanKullaniciId = acanKullaniciId;
        IdempotencyAnahtari = idempotencyAnahtari;
        Durum = VardiyaDurumu.Acik;
    }

    public Guid Id { get; private set; }

    public Guid IsletmeId { get; private set; }

    public Guid KasaId { get; private set; }

    public DateTimeOffset AcilisZamani { get; private set; }

    public decimal AcilisDevirTutari { get; private set; }

    public Guid AcanKullaniciId { get; private set; }

    public DateTimeOffset? KapanisZamani { get; private set; }

    public Guid? KapatanKullaniciId { get; private set; }

    // Kapanis aninda kasa_hareket defterinden turetilen beklenen tutar —
    // write-once; trigger ile Kapali sonrasi degismez.
    public decimal? KapanisBeklenenTutari { get; private set; }

    public VardiyaDurumu Durum { get; private set; }

    // INV-FIN-004: kasa-acis intent anahtari (tenant icinde tekil).
    public string IdempotencyAnahtari { get; private set; }

    public static Vardiya AcisOlustur(
        Guid isletmeId,
        Guid kasaId,
        decimal acilisDevirTutari,
        Guid acanKullaniciId,
        string idempotencyAnahtari,
        DateTimeOffset simdi)
    {
        if (acilisDevirTutari < 0)
        {
            throw new ArgumentException(
                "DEVIR_GECERSIZ: acilis devir tutari negatif olamaz.", nameof(acilisDevirTutari));
        }

        if (string.IsNullOrWhiteSpace(idempotencyAnahtari) ||
            idempotencyAnahtari.Length > IdempotencyAnahtariAzamiUzunlugu)
        {
            throw new ArgumentException(
                $"IDEMPOTENCY_KEY: anahtar 1..{IdempotencyAnahtariAzamiUzunlugu} karakter olmalidir.",
                nameof(idempotencyAnahtari));
        }

        return new Vardiya(
            Guid.CreateVersion7(), isletmeId, kasaId, acilisDevirTutari, acanKullaniciId,
            idempotencyAnahtari)
        {
            AcilisZamani = simdi,
        };
    }

    public void Kapat(decimal kapanisBeklenenTutari, Guid kapatanKullaniciId, DateTimeOffset simdi)
    {
        if (Durum == VardiyaDurumu.Kapali)
        {
            throw new InvalidOperationException(
                "VARDIYA_DURUM: vardiya zaten kapali (currentState=Kapali).");
        }

        // Beklenen tutar defter gercegi — cikislar girisi astiginda negatif
        // snapshot legaldir; fark gun sonu mutabakatina sinyal olur.
        Durum = VardiyaDurumu.Kapali;
        KapanisZamani = simdi;
        KapatanKullaniciId = kapatanKullaniciId;
        KapanisBeklenenTutari = kapanisBeklenenTutari;
    }
}
