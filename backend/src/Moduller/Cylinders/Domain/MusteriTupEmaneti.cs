namespace TupBayiProje.Moduller.Cylinders.Domain;

// SOT-CYL-003: musteri-tup iliskisi ve depozito sorumlulugunun domain
// kaydi — hangi tup turu hangi musteriye emanet edildi ve adet basina
// anlasilan depozito tutari. Sinir kurali: fiziksel miktar bu kayitta
// tutulmaz; musteri lokasyonundaki dolu/bos adedi Inventory movement
// ledger'indan turetilir (paralel bakiye yok). Depozito yukumlulugu
// tuketen taraf birim tutar x ledger adedi olarak hesaplar.
public sealed class MusteriTupEmaneti
{
    public const int DepozitoOndalikAzami = 4;

    private MusteriTupEmaneti(
        Guid id,
        Guid isletmeId,
        Guid musteriId,
        Guid tupTuruId,
        decimal depozitoBirimTutari)
    {
        Id = id;
        IsletmeId = isletmeId;
        MusteriId = musteriId;
        TupTuruId = tupTuruId;
        DepozitoBirimTutari = depozitoBirimTutari;
    }

    public Guid Id { get; private set; }

    public Guid IsletmeId { get; private set; }

    public Guid MusteriId { get; private set; }

    public Guid TupTuruId { get; private set; }

    // Adet basina anlasilan depozito; 0 = depozitosuz emanet.
    public decimal DepozitoBirimTutari { get; private set; }

    public EmanetDurumu Durum { get; private set; }

    public DateTimeOffset OlusturmaZamani { get; private set; }

    public DateTimeOffset? KapanisZamani { get; private set; }

    public static MusteriTupEmaneti Olustur(
        Guid isletmeId,
        Guid musteriId,
        Guid tupTuruId,
        decimal depozitoBirimTutari,
        DateTimeOffset simdi)
    {
        if (isletmeId == Guid.Empty)
        {
            throw new ArgumentException("Isletme kimligi bos olamaz.", nameof(isletmeId));
        }

        if (musteriId == Guid.Empty)
        {
            throw new ArgumentException("Musteri kimligi bos olamaz.", nameof(musteriId));
        }

        if (tupTuruId == Guid.Empty)
        {
            throw new ArgumentException("Tup turu kimligi bos olamaz.", nameof(tupTuruId));
        }

        var emanet = new MusteriTupEmaneti(
            Guid.CreateVersion7(),
            isletmeId,
            musteriId,
            tupTuruId,
            DepozitoDogrula(depozitoBirimTutari));
        emanet.Durum = EmanetDurumu.Aktif;
        emanet.OlusturmaZamani = simdi.ToUniversalTime();
        return emanet;
    }

    // Devam eden emanetin depozito sarti guncellenir; Kapali kayit
    // degisime kapalidir.
    public void DepozitoGuncelle(decimal yeniTutar)
    {
        AktifZorla();
        DepozitoBirimTutari = DepozitoDogrula(yeniTutar);
    }

    public void Kapat(DateTimeOffset simdi)
    {
        AktifZorla();
        KapanisZamani = simdi.ToUniversalTime();
        Durum = EmanetDurumu.Kapali;
    }

    private void AktifZorla()
    {
        if (Durum != EmanetDurumu.Aktif)
        {
            throw new InvalidOperationException(
                $"EMANET_DURUM: islem Aktif emanet gerektirir, {Durum} durumunda.");
        }
    }

    private static decimal DepozitoDogrula(decimal tutar)
    {
        if (tutar < 0)
        {
            throw new ArgumentException(
                "Depozito birim tutari negatif olamaz.", nameof(tutar));
        }

        if (decimal.Round(tutar, DepozitoOndalikAzami) != tutar)
        {
            throw new ArgumentException(
                $"Depozito birim tutari en fazla {DepozitoOndalikAzami} ondalik hane tasiyabilir.",
                nameof(tutar));
        }

        return tutar;
    }
}
