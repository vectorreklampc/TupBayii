namespace TupBayiProje.Moduller.Sales.Domain;

// SOT-SAL-001 / Satis-POS sozlesmesi 2.1: satis satiri — tup turu
// referansi, adet ve uygulanan birim fiyat + depozito snapshot'i.
// Fiyat ve depozito satis aninda kopyalanir; sonradan Pricing kaydi
// veya emanet sarti degisse satis tutari degismez. Bos iade adedi
// parasal etki uretmez (Figma 7:609); depozito net adet uzerinden
// ucretlendirilir — iade edilen bos zaten depozito tasir
// (DepozitoTutari = (Miktar - BosIadeMiktari) x DepozitoBirimTutari).
// Iade adedinin satis adedini asmasi depozito iadesi demektir; o akis
// defer'da oldugundan bos_iade_miktari <= miktar sinirlanir.
public sealed class SatisKalemi
{
    public const int SiraAzamiDeger = 999;

    public const int DepozitoOndalikAzami = 4;

    internal SatisKalemi(
        Guid satisId,
        Guid isletmeId,
        int sira,
        Guid tupTuruId,
        int miktar,
        int bosIadeMiktari,
        decimal birimFiyat,
        decimal depozitoBirimTutari,
        Guid? iadeTupTuruId,
        decimal? listeBirimFiyati = null)
    {
        if (sira < 1 || sira > SiraAzamiDeger)
        {
            throw new ArgumentOutOfRangeException(
                nameof(sira), $"Sira 1-{SiraAzamiDeger} olmalidir.");
        }

        if (tupTuruId == Guid.Empty)
        {
            throw new ArgumentException("Tup turu kimligi bos olamaz.", nameof(tupTuruId));
        }

        if (miktar < 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(miktar), "Satis adedi en az 1 olmalidir.");
        }

        if (bosIadeMiktari < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(bosIadeMiktari), "Bos iade miktari negatif olamaz.");
        }

        if (bosIadeMiktari > miktar)
        {
            throw new ArgumentOutOfRangeException(
                nameof(bosIadeMiktari),
                "Bos iade miktari satis adedini asamaz — iade/mahsup akisi ayri pakettir.");
        }

        if (iadeTupTuruId == Guid.Empty)
        {
            throw new ArgumentException(
                "Iade tup turu kimligi bos olamaz.", nameof(iadeTupTuruId));
        }

        if (iadeTupTuruId is not null && bosIadeMiktari == 0)
        {
            throw new ArgumentException(
                "Iade tup turu ancak bos iade adedi olan kaleme verilir.", nameof(iadeTupTuruId));
        }

        if (birimFiyat < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(birimFiyat), "Birim fiyat negatif olamaz.");
        }

        if (listeBirimFiyati < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(listeBirimFiyati), "Liste birim fiyati negatif olamaz.");
        }

        if (depozitoBirimTutari < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(depozitoBirimTutari), "Depozito birim tutari negatif olamaz.");
        }

        if (decimal.Round(depozitoBirimTutari, DepozitoOndalikAzami) != depozitoBirimTutari)
        {
            throw new ArgumentOutOfRangeException(
                nameof(depozitoBirimTutari),
                $"Depozito birim tutari en fazla {DepozitoOndalikAzami} ondalik hane tasiyabilir.");
        }

        SatisId = satisId;
        IsletmeId = isletmeId;
        Sira = sira;
        TupTuruId = tupTuruId;
        Miktar = miktar;
        BosIadeMiktari = bosIadeMiktari;
        BirimFiyat = birimFiyat;
        ListeBirimFiyati = listeBirimFiyati;
        DepozitoBirimTutari = depozitoBirimTutari;
        IadeTupTuruId = iadeTupTuruId;
        Tutar = miktar * birimFiyat;
        DepozitoTutari = (miktar - bosIadeMiktari) * depozitoBirimTutari;
    }

    public Guid SatisId { get; private set; }

    public Guid IsletmeId { get; private set; }

    // Satis icindeki deterministik satir numarasi; stok hareket anahtari
    // 'satis:{satisId}:{sira}' kalibiyla bundan uretilir.
    public int Sira { get; private set; }

    public Guid TupTuruId { get; private set; }

    public int Miktar { get; private set; }

    public int BosIadeMiktari { get; private set; }

    // Uygulanan fiyat snapshot'i — SOT-SAL-001'in kopyalama kurali.
    public decimal BirimFiyat { get; private set; }

    // Referans liste fiyati snapshot'i — cagiranin Pricing'den cozdugu
    // guncel fiyat (lokasyon cozumleme precedenti); null = referans
    // verilmedi, override tespit edilemez. Uygulanan fiyattan farkli
    // olmasi fiyat override'idir (sozlesme 4 yetki kurali).
    public decimal? ListeBirimFiyati { get; private set; }

    // Liste fiyati verilmis ve uygulanan fiyattan farkliysa override
    // vardir; yetki kurali (fiyat_degisikligi_yonetici_onayi_zorunlu)
    // servis tarafindan tenant ayariyla degerlendirilir.
    public bool FiyatOverrideMi =>
        ListeBirimFiyati is not null && ListeBirimFiyati != BirimFiyat;

    // Uygulanan depozito birim tutari snapshot'i — emanet kaydina
    // islenen anlasilan sart (SOT-CYL-003); 0 = depozitosuz.
    public decimal DepozitoBirimTutari { get; private set; }

    public decimal Tutar { get; private set; }

    // Net adet (teslim - iade) uzerinden depozito etkisi; degisimde
    // iade edilen bos adedi depozito uretmez.
    public decimal DepozitoTutari { get; private set; }

    // Capraz-tur iade icin iade edilen bos tupun turu; null ise iade
    // satir tup turundedir (ayni tur degisimi).
    public Guid? IadeTupTuruId { get; private set; }

    // MusteridenBosAlim hareketinin tasidigi etkin iade turu.
    public Guid EtkinIadeTupTuruId => IadeTupTuruId ?? TupTuruId;

    // Degisim degerlendirme kararinin snapshot'i — sozlesme 2.5:
    // iade markasi + kapasite + izin sonucu satis aninda satira
    // yazilir; politika sonradan degisse karar belgelenmis kalir.
    public string? IadeMarka { get; private set; }

    public decimal? IadeKapasiteKg { get; private set; }

    public DegisimIzinSonucu? DegisimSonucu { get; private set; }

    // SOT-CYL-002 evaluation kararini satira yazar — yalniz Taslak'ta
    // (ust aggregate DurumZorla'yi zorlar). ImplicitIzin yalniz ayni-tur
    // iadesine, KabulIzin yalniz capraz-tur iadeye yazilabilir; ret karari
    // hic yazilmaz, satis tamamlanamaz. Istemci ayni turu acikca yazmis
    // olabilir: sozlesmede tur vermemekle ayni anlamdadir ve
    // ck_skalem_degisim ImplicitIzin'de iade turunun bos olmasini ister.
    public void DegisimKarariYaz(
        string iadeMarka, decimal iadeKapasiteKg, DegisimIzinSonucu sonucu)
    {
        if (BosIadeMiktari == 0)
        {
            throw new InvalidOperationException(
                "SATIS_DEGISIM: degisim karari bos iade adedi olan kaleme yazilir.");
        }

        var ayniTur = EtkinIadeTupTuruId == TupTuruId;
        if (sonucu == DegisimIzinSonucu.ImplicitIzin != ayniTur)
        {
            throw new ArgumentException(
                "ImplicitIzin ayni-tur iadeye, KabulIzin capraz-tur iadeye yazilir.",
                nameof(sonucu));
        }

        var normal = (iadeMarka ?? string.Empty).Trim();
        if (normal.Length is 0 || normal.Length > 60)
        {
            throw new ArgumentException("Iade markasi 1-60 karakter olmalidir.", nameof(iadeMarka));
        }

        if (iadeKapasiteKg <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(iadeKapasiteKg), "Iade kapasitesi pozitif olmalidir.");
        }

        if (ayniTur)
        {
            IadeTupTuruId = null;
        }

        IadeMarka = normal;
        IadeKapasiteKg = iadeKapasiteKg;
        DegisimSonucu = sonucu;
    }
}
