namespace TupBayiProje.Moduller.TenantOperations.Domain;

// SOT-OPS-001 / TBP-90: isletmeye ait tek kayitlik operasyon ayarlari.
// Politika kumesi Figma 'Ayarlar / Isletme ve Operasyon' ekraninin kapali
// listesidir; varsayilanlar kisitli (izinler kapali, onaylar zorunlu).
// Farkli marka degisim eslesme tablosu SOT-CYL-002'nin konusudur — burada
// yalniz politika bazli yonetimin acik olup olmadigi tutulur.
public sealed class IsletmeOperasyonAyarlari
{
    private IsletmeOperasyonAyarlari(
        Guid id, Guid isletmeId, bool negatifStokIzinli, bool fiyatDegisikligiYoneticiOnayiZorunlu,
        bool krediLimitAsimiYoneticiOnayiZorunlu, bool sayimFarkiGerekceZorunlu,
        bool farkliMarkaDegisimiIzinli, bool gunSonuFarkOnayiZorunlu)
    {
        Id = id;
        IsletmeId = isletmeId;
        NegatifStokIzinli = negatifStokIzinli;
        FiyatDegisikligiYoneticiOnayiZorunlu = fiyatDegisikligiYoneticiOnayiZorunlu;
        KrediLimitAsimiYoneticiOnayiZorunlu = krediLimitAsimiYoneticiOnayiZorunlu;
        SayimFarkiGerekceZorunlu = sayimFarkiGerekceZorunlu;
        FarkliMarkaDegisimiIzinli = farkliMarkaDegisimiIzinli;
        GunSonuFarkOnayiZorunlu = gunSonuFarkOnayiZorunlu;
    }

    public Guid Id { get; private set; }

    public Guid IsletmeId { get; private set; }

    public bool NegatifStokIzinli { get; private set; }

    public bool FiyatDegisikligiYoneticiOnayiZorunlu { get; private set; }

    public bool KrediLimitAsimiYoneticiOnayiZorunlu { get; private set; }

    public bool SayimFarkiGerekceZorunlu { get; private set; }

    // true: farkli marka tup degisimi eslesme politikasiyla yonetilir (SOT-CYL-002);
    // false: degisim kapali.
    public bool FarkliMarkaDegisimiIzinli { get; private set; }

    public bool GunSonuFarkOnayiZorunlu { get; private set; }

    public DateTimeOffset OlusturmaZamani { get; private set; }

    public DateTimeOffset GuncellemeZamani { get; private set; }

    public static IsletmeOperasyonAyarlari Olustur(Guid isletmeId, DateTimeOffset simdi)
    {
        if (isletmeId == Guid.Empty)
        {
            throw new ArgumentException("Isletme kimligi bos olamaz.", nameof(isletmeId));
        }

        // Kisitli varsayilanlar: izinler kapali, onay/gerekce kurallari acik.
        var ayarlar = new IsletmeOperasyonAyarlari(
            Guid.CreateVersion7(), isletmeId,
            negatifStokIzinli: false,
            fiyatDegisikligiYoneticiOnayiZorunlu: true,
            krediLimitAsimiYoneticiOnayiZorunlu: true,
            sayimFarkiGerekceZorunlu: true,
            farkliMarkaDegisimiIzinli: false,
            gunSonuFarkOnayiZorunlu: true);
        ayarlar.OlusturmaZamani = ayarlar.GuncellemeZamani = simdi.ToUniversalTime();
        return ayarlar;
    }

    public void Guncelle(
        bool negatifStokIzinli, bool fiyatDegisikligiYoneticiOnayiZorunlu,
        bool krediLimitAsimiYoneticiOnayiZorunlu, bool sayimFarkiGerekceZorunlu,
        bool farkliMarkaDegisimiIzinli, bool gunSonuFarkOnayiZorunlu,
        DateTimeOffset simdi)
    {
        NegatifStokIzinli = negatifStokIzinli;
        FiyatDegisikligiYoneticiOnayiZorunlu = fiyatDegisikligiYoneticiOnayiZorunlu;
        KrediLimitAsimiYoneticiOnayiZorunlu = krediLimitAsimiYoneticiOnayiZorunlu;
        SayimFarkiGerekceZorunlu = sayimFarkiGerekceZorunlu;
        FarkliMarkaDegisimiIzinli = farkliMarkaDegisimiIzinli;
        GunSonuFarkOnayiZorunlu = gunSonuFarkOnayiZorunlu;
        GuncellemeZamani = simdi.ToUniversalTime();
    }
}
